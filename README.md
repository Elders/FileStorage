# FileStorage

Store, read, link and delete files in Azure Blob Storage, Amazon S3 or a local folder, and upload or download them from ASP.NET.

| Package | Contents |
|---|---|
| `FileStorage.Abstractions` | `IFileStorageRepository`, file formats/generator, mime detection, in-memory repository |
| `FileStorage.Azure` | `AzureFileStorageRepository` on `Azure.Storage.Blobs` 12 |
| `FileStorage.AmazonS3` | `AmazonS3FileStorageRepository` on `AWSSDK.S3` 4, for Amazon S3 and S3-compatible services, with CloudFront links |
| `FileStorage.FileSystem` | `FileSystemFileStorageRepository` on a local or network folder |
| `FileStorage.WebApi` | ASP.NET Core upload and download helpers (minimal APIs, controllers) and ASP.NET Web API multipart providers |

Every package targets `netstandard2.0`, `net10.0` and `net11.0`. .NET Framework 4.6.2+ uses the `netstandard2.0` build. The ASP.NET Core helpers are in the `net10.0` and `net11.0` builds only.

## Usage

### Azure without a DI container (.NET Framework, Castle Windsor, ...)

```csharp
var options = new AzureStorageOptions
{
    ConnectionString = "<connection string>",
    Container = "music",
    UrlTtlInSeconds = 3600,
    CdnUrl = "https://example.azureedge.net",   // optional
    MaxRetries = 2,
    RetryDelay = TimeSpan.FromSeconds(1),
    RetryMode = RetryMode.Fixed,
    OperationTimeout = TimeSpan.FromSeconds(60),
};

var repository = new AzureFileStorageRepository(options, new FileGenerator());
await repository.EnsureContainerExistsAsync();   // optional, at startup
```

The constructor validates the options and makes no network calls.

### Azure with Microsoft.Extensions.DependencyInjection

```csharp
services.AddAzureStorage();             // binds the "AzureStorage" configuration section
```

```json
{
  "AzureStorage": {
    "ConnectionString": "UseDevelopmentStorage=true",
    "Container": "music",
    "UrlTtlInSeconds": 3600
  }
}
```

`IFileStorageRepository` and `AzureFileStorageRepository` resolve to the same singleton. Invalid options throw `OptionsValidationException` on first resolve.

### Amazon S3

```csharp
var options = new AmazonS3StorageOptions
{
    BucketName = "music",
    Region = "eu-west-1",
    AccessKey = "<access key>",      // optional, both or neither; otherwise the AWS default credential chain
    SecretKey = "<secret key>",
    UrlTtlInSeconds = 3600,          // 0: plain object URL, > 0: pre-signed URL
    OperationTimeout = TimeSpan.FromSeconds(60),
};

var repository = new AmazonS3FileStorageRepository(options, new FileGenerator());
await repository.EnsureBucketExistsAsync();   // optional, at startup
```

With DI: `services.AddAmazonS3Storage();` binds the `AmazonS3Storage` section.

- S3-compatible services (MinIO, Ceph, ...): set `ServiceUrl`, and usually `ForcePathStyle = true`. `Region` is then optional.
- CloudFront: set `CdnUrl` to the distribution URL. With `UrlTtlInSeconds > 0`, also set `CloudFrontKeyPairId` and `CloudFrontPrivateKey` (PEM text); links are then signed CloudFront URLs.
- Storage errors surface as AWS SDK exceptions such as `AmazonS3Exception`. A missing bucket is an error, not a missing file.
- Metadata keys are sent lower-case, as S3 stores them. Keys other than letters, digits, `_` and `-` are skipped; non-ASCII characters in values become `?`.
- `GetStream` uploads in 8 MB parts and completes on `Dispose`; smaller files are stored with one request on `Dispose`. The AWS SDK has no synchronous API, so `Write` and `Dispose` wait for the upload on a thread-pool thread.

### File system

```csharp
var options = new FileSystemStorageOptions
{
    RootPath = @"D:\files",
    BaseUrl = "https://files.example.com",   // optional
};

var repository = new FileSystemFileStorageRepository(options, new FileGenerator());
```

With DI: `services.AddFileSystemStorage();` binds the `FileSystemStorage` section.

- Files are stored as `<RootPath>/<format>/<name>`; `/` and `\` in names create folders. Names containing `..`, empty segments or characters the OS does not allow are rejected with `ArgumentException`.
- Writes go to a temporary file that replaces the target when complete, so readers never see half-written files.
- `GetFileUriAsync` returns the absolute file path, or `BaseUrl` + `/<format>/<name>` when `BaseUrl` is set.
- Metadata is not stored. Whether names are case-sensitive depends on the file system.

### ASP.NET Core

`FileStorage.WebApi` uses the `IFileStorageRepository` and `IFileGenerator` registered in DI.

```csharp
using FileStorage.AspNetCore;

app.MapFileUpload("/files")                  // POST multipart/form-data, returns the stored files
   .RequireAuthorization();
app.MapFileDownload("/files/{**fileName}");  // GET, ?format=<format>, 404 when missing
app.MapFileDownload("/links/{**fileName}", redirect: true);   // redirects to the storage link
```

In your own handlers and controllers:

```csharp
// Streams every file of the request into storage without buffering it.
app.MapPost("/upload", async (HttpRequest request, IFileStorageRepository repository, CancellationToken ct) =>
{
    var result = await request.SaveFilesAsync(repository, cancellationToken: ct);
    return Results.Ok(result.Files);    // result.Form holds the other form fields
});

// Form binding with IFormFile (buffered by ASP.NET Core).
app.MapPost("/avatar", async (IFormFile file, IFileStorageRepository repository) => Results.Ok(await file.SaveAsync(repository)));

// Controller action
[HttpGet("files/{**fileName}")]
public Task<IResult> Get(string fileName) => FileStorageResults.DownloadAsync(repository, fileName);
```

- Stored names are new GUIDs; set `FileUploadOptions.FileNameFactory` to choose them. The client file name is kept in the `SourceName` metadata and in `StoredFile.SourceName`.
- `FileUploadOptions.GenerateFormats = true` reads each file into memory and stores every format registered in the `IFileGenerator`.
- If the request fails part-way through a file, the partly stored file is deleted.
- `MapFileUpload` does not add antiforgery validation; protect it with authorization, or with antiforgery when browsers post to it with cookies. Kestrel limits request bodies to 30 MB by default (`KestrelServerOptions.Limits.MaxRequestBodySize`).

### ASP.NET Web API (.NET Framework)

`CustomMultipartStreamProvider` buffers each file and stores every registered format; `GinormousFilesMultipartStreamProvider` streams the original only.

```csharp
var provider = new GinormousFilesMultipartStreamProvider(repository, generator);
await Request.Content.ReadAsMultipartAsync(provider);
```

## Behaviour

Every repository follows the contract below; the sections above note where Amazon S3 and the file system differ. The details describe Azure.

Files are stored as `<format>/<name>`, for example `original/competition-files/<guid>.pdf`.

| Method | Behaviour |
|---|---|
| `UploadAsync` | Completes when the blob is stored; replaces an existing blob. Content type is detected from the bytes. Non-ASCII characters in metadata become `?`; metadata keys that are not valid identifiers are skipped. |
| `DownloadAsync` | Returns `null` when the blob does not exist. Reads from storage, never from the CDN. |
| `FileExistsAsync` | `true` when the blob exists. |
| `DeleteAsync` | Deletes the name in every format registered in the `IFileGenerator`. Succeeds when nothing exists. |
| `GetFileUriAsync` | Blob URL, with a read-only SAS when `UrlTtlInSeconds > 0`. With `CdnUrl`, the host is replaced by the CDN. No network call. |
| `GetStream` | Write-only stream that uploads in 4 MB blocks and commits on `Dispose`. |

### Failures and time limits

- Storage errors surface as `Azure.RequestFailedException`, or as an `AggregateException` of them once the SDK has exhausted its retries.
- A missing container is an error, not a missing file.
- `MaxRetries`, `RetryDelay` and `RetryMode` configure the SDK retry policy; unset values keep the SDK defaults.
- `OperationTimeout` caps one call including retries and throws `TimeoutException`. Cancelling your own token throws `OperationCanceledException`.
- The library uses `ConfigureAwait(false)` and, apart from the Amazon S3 stream, never blocks on tasks, so calling it from an ASP.NET (.NET Framework) request does not deadlock.

## Migrating from 2.0

- The Web API multipart providers moved from `FileStorage.Abstractions` to the `FileStorage.WebApi` package. The namespace is still `FileStorage`, so adding the package reference is enough.
- `InMemoryFileStorageRepository` now supports `GetStream` and concurrent use.

## Migrating from 0.1.x

- All operations are async: `Upload` → `UploadAsync`, `Delete` → `DeleteAsync`, `Download` → `DownloadAsync`, `GetFileUri` → `GetFileUriAsync`. Uploads and deletes now wait and throw on failure.
- `AzureStorageSettings` and its fluent methods are replaced by `AzureStorageOptions`. The mime type is always detected.
- `DownloadAsync` returns `null` for a missing file instead of throwing `StorageException`.
- `FileStorage.WebApi` providers moved to the namespace `FileStorage`.
- `WindowsAzure.Storage` is replaced by `Azure.Storage.Blobs`.

## Development

Tests run against Azurite and the moto S3 emulator:

```bash
docker run -d --rm --name filestorage-azurite -p 10000:10000 mcr.microsoft.com/azure-storage/azurite azurite-blob --blobHost 0.0.0.0 --skipApiVersionCheck --loose
docker run -d --rm --name filestorage-moto -p 5000:5000 motoserver/moto
dotnet test --solution src/FileStorage.sln
```

Without Docker, `pip install "moto[server]"` and `python -m moto.server -p 5000` start the S3 emulator.

Set `FILESTORAGE_AZURITE` to use a different Azure connection string and `FILESTORAGE_S3` a different S3 endpoint. The `net48` test run needs Windows.
