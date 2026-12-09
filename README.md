# FileStorage

Store, read, link and delete files in Azure Blob Storage.

| Package | Contents | Targets |
|---|---|---|
| `FileStorage.Abstractions` | `IFileStorageRepository`, file formats/generator, mime detection, in-memory repository, Web API multipart providers | `netstandard2.0`, `net10.0`, `net11.0` |
| `FileStorage.Azure` | `AzureFileStorageRepository` on `Azure.Storage.Blobs` 12 | `netstandard2.0`, `net10.0`, `net11.0` |

.NET Framework 4.6.2+ uses the `netstandard2.0` build.

## Usage

### Without a DI container (.NET Framework, Castle Windsor, ...)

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

### With Microsoft.Extensions.DependencyInjection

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

## Behaviour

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
- The library never blocks on tasks and uses `ConfigureAwait(false)`, so calling it from an ASP.NET (.NET Framework) request does not deadlock.

## Migrating from 0.1.x

- All operations are async: `Upload` → `UploadAsync`, `Delete` → `DeleteAsync`, `Download` → `DownloadAsync`, `GetFileUri` → `GetFileUriAsync`. Uploads and deletes now wait and throw on failure.
- `AzureStorageSettings` and its fluent methods are replaced by `AzureStorageOptions`. The mime type is always detected.
- `DownloadAsync` returns `null` for a missing file instead of throwing `StorageException`.
- `FileStorage.WebApi` is merged into `FileStorage.Abstractions` (namespace `FileStorage`).
- `WindowsAzure.Storage` is replaced by `Azure.Storage.Blobs`.

## Development

Tests run against Azurite:

```bash
docker run -d --rm --name filestorage-azurite -p 10000:10000 mcr.microsoft.com/azure-storage/azurite azurite-blob --blobHost 0.0.0.0 --skipApiVersionCheck --loose
dotnet test --solution src/FileStorage.sln
```

Set `FILESTORAGE_AZURITE` to use a different connection string. The `net48` test run needs Windows.
