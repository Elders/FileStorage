using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Threading.Tasks;
using FileStorage.AspNetCore;
using FileStorage.FileFormats;
using FileStorage.InMemoryFileStorage;
using FileStorage.Tests.Helpers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;
using static FileStorage.Tests.Helpers.TestToken;

namespace FileStorage.Tests.AspNetCore
{
    public class AspNetCoreTests
    {
        static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.4 test");

        sealed class App : IAsyncDisposable
        {
            readonly WebApplication app;

            public App(WebApplication app, IFileStorageRepository repository)
            {
                this.app = app;
                Repository = repository;
                Client = app.GetTestClient();
            }

            public IFileStorageRepository Repository { get; }

            public HttpClient Client { get; }

            public ValueTask DisposeAsync() => app.DisposeAsync();
        }

        static async Task<App> StartAsync(Action<WebApplication> map, IFileGenerator generator = null)
        {
            generator = generator ?? new FileGenerator();
            var repository = new InMemoryFileStorageRepository(new InMemoryFileStorageSettings().UseFileGenerator(generator));

            var builder = WebApplication.CreateSlimBuilder();
            builder.WebHost.UseTestServer();
            builder.Logging.ClearProviders();
            builder.Services.AddSingleton<IFileStorageRepository>(repository);
            builder.Services.AddSingleton(generator);

            var app = builder.Build();
            map(app);
            await app.StartAsync(Ct);
            return new App(app, repository);
        }

        static MultipartFormDataContent Form(params (string Field, string FileName, byte[] Data)[] files)
        {
            var content = new MultipartFormDataContent();
            foreach (var file in files)
                content.Add(new ByteArrayContent(file.Data), file.Field, file.FileName);
            return content;
        }

        [Fact]
        public async Task MapFileUpload_stores_every_file_and_returns_them()
        {
            await using (var app = await StartAsync(a => a.MapFileUpload("/files")))
            {
                var content = Form(("file", "a.pdf", Pdf), ("other", "b.bin", new byte[] { 1, 2 }));
                content.Add(new StringContent("hello"), "note");

                var response = await app.Client.PostAsync("/files", content, Ct);

                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                var stored = await response.Content.ReadFromJsonAsync<List<StoredFileDto>>(Ct);
                Assert.Equal(2, stored.Count);
                Assert.Equal(new[] { "a.pdf", "b.bin" }, stored.Select(f => f.SourceName));
                Assert.Equal(new[] { "file", "other" }, stored.Select(f => f.FieldName));
                Assert.Equal("application/pdf", stored[0].ContentType);
                Assert.Equal(Pdf.Length, stored[0].Length);
                Assert.Equal(Pdf, (await app.Repository.DownloadAsync(stored[0].FileName, cancellationToken: Ct)).Data);
                Assert.Equal(new byte[] { 1, 2 }, (await app.Repository.DownloadAsync(stored[1].FileName, cancellationToken: Ct)).Data);
            }
        }

        [Fact]
        public async Task MapFileUpload_rejects_non_multipart_with_415()
        {
            await using (var app = await StartAsync(a => a.MapFileUpload("/files")))
            {
                var response = await app.Client.PostAsync("/files", new StringContent("{}", Encoding.UTF8, "application/json"), Ct);

                Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
            }
        }

        [Fact]
        public async Task MapFileUpload_with_generated_formats_stores_each_format()
        {
            var options = new FileUploadOptions { GenerateFormats = true, FileNameFactory = source => "fixed-" + source };
            await using (var app = await StartAsync(a => a.MapFileUpload("/files", options), new FileGenerator(new IFileFormat[] { new CopyFormat() })))
            {
                var response = await app.Client.PostAsync("/files", Form(("file", "a.pdf", Pdf)), Ct);

                response.EnsureSuccessStatusCode();
                Assert.Equal(Pdf, (await app.Repository.DownloadAsync("fixed-a.pdf", Original.FormatName, Ct)).Data);
                Assert.Equal(Pdf, (await app.Repository.DownloadAsync("fixed-a.pdf", "copy", Ct)).Data);
            }
        }

        [Fact]
        public async Task MapFileDownload_returns_bytes_or_404()
        {
            await using (var app = await StartAsync(a => a.MapFileDownload("/files/{**fileName}")))
            {
                await app.Repository.UploadAsync("folder/a.pdf", Pdf, new List<FileMeta>(), cancellationToken: Ct);

                var found = await app.Client.GetAsync("/files/folder/a.pdf", Ct);
                var missing = await app.Client.GetAsync("/files/folder/missing.pdf", Ct);

                Assert.Equal(HttpStatusCode.OK, found.StatusCode);
                Assert.Equal("application/pdf", found.Content.Headers.ContentType.MediaType);
                Assert.Equal(Pdf, await found.Content.ReadAsByteArrayAsync(Ct));
                Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
            }
        }

        [Fact]
        public async Task MapFileDownload_with_redirect_points_to_the_storage_link()
        {
            await using (var app = await StartAsync(a => a.MapFileDownload("/links/{**fileName}", redirect: true)))
            {
                await app.Repository.UploadAsync("a.pdf", Pdf, new List<FileMeta>(), cancellationToken: Ct);

                var response = await app.Client.GetAsync("/links/a.pdf", Ct);

                Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
                Assert.Equal("original/a.pdf", response.Headers.Location.OriginalString);
            }
        }

        [Fact]
        public async Task SaveFilesAsync_in_a_custom_handler_returns_form_fields()
        {
            await using (var app = await StartAsync(a => a.MapPost("/custom", async (HttpRequest request, IFileStorageRepository repository) =>
            {
                var result = await request.SaveFilesAsync(repository, cancellationToken: request.HttpContext.RequestAborted);
                return Results.Ok(new { files = result.Files.Count, note = result.Form["note"].Single() });
            })))
            {
                var content = Form(("file", "a.pdf", Pdf));
                content.Add(new StringContent("hello"), "note");

                var response = await app.Client.PostAsync("/custom", content, Ct);

                Assert.Equal("{\"files\":1,\"note\":\"hello\"}", await response.EnsureSuccessStatusCode().Content.ReadAsStringAsync(Ct));
            }
        }

        [Fact]
        public async Task IFormFile_bound_by_minimal_api_is_saved()
        {
            await using (var app = await StartAsync(a => a.MapPost("/form", async (IFormFile file, IFileStorageRepository repository) =>
                Results.Ok(await file.SaveAsync(repository))).DisableAntiforgery()))
            {
                var response = await app.Client.PostAsync("/form", Form(("file", "a.pdf", Pdf)), Ct);

                var stored = await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<StoredFileDto>(Ct);
                Assert.Equal("a.pdf", stored.SourceName);
                Assert.Equal(Pdf, (await app.Repository.DownloadAsync(stored.FileName, cancellationToken: Ct)).Data);
            }
        }

        [Fact]
        public async Task Failed_stream_upload_removes_the_partial_file()
        {
            var repository = new InMemoryFileStorageRepository(new InMemoryFileStorageSettings().UseFileGenerator(new FileGenerator()));
            var context = new DefaultHttpContext();
            var content = Form(("file", "a.pdf", Pdf));
            context.Request.ContentType = content.Headers.ContentType.ToString();
            var body = await content.ReadAsByteArrayAsync(Ct);
            context.Request.Body = new FailingAfterStream(body, failAfter: body.Length - 10);
            string storedName = null;

            await Assert.ThrowsAsync<IOException>(() => context.Request.SaveFilesAsync(repository, new FileUploadOptions { FileNameFactory = s => storedName = "x-" + s }, cancellationToken: Ct));

            Assert.Equal("x-a.pdf", storedName);
            Assert.False(await repository.FileExistsAsync(storedName, cancellationToken: Ct));
        }

        [Fact]
        public async Task Failed_cleanup_does_not_hide_the_upload_error()
        {
            var repository = new FailingDeleteRepository(new InMemoryFileStorageRepository(new InMemoryFileStorageSettings().UseFileGenerator(new FileGenerator())));
            var context = new DefaultHttpContext();
            var content = Form(("file", "a.pdf", Pdf));
            context.Request.ContentType = content.Headers.ContentType.ToString();
            var body = await content.ReadAsByteArrayAsync(Ct);
            context.Request.Body = new FailingAfterStream(body, failAfter: body.Length - 10);

            var ex = await Assert.ThrowsAsync<IOException>(() => context.Request.SaveFilesAsync(repository, cancellationToken: Ct));

            Assert.Equal("client disconnected", ex.Message);
            Assert.True(repository.DeleteCalled);
        }

        sealed class FailingDeleteRepository : IFileStorageRepository
        {
            readonly IFileStorageRepository inner;

            public FailingDeleteRepository(IFileStorageRepository inner) => this.inner = inner;

            public bool DeleteCalled { get; private set; }

            public Task UploadAsync(string fileName, byte[] data, IEnumerable<FileMeta> metaInfo, string format = "original", System.Threading.CancellationToken cancellationToken = default) => inner.UploadAsync(fileName, data, metaInfo, format, cancellationToken);
            public Task<IFile> DownloadAsync(string fileName, string format = "original", System.Threading.CancellationToken cancellationToken = default) => inner.DownloadAsync(fileName, format, cancellationToken);
            public Task<string> GetFileUriAsync(string fileName, string format = "original", System.Threading.CancellationToken cancellationToken = default) => inner.GetFileUriAsync(fileName, format, cancellationToken);
            public Task<bool> FileExistsAsync(string fileName, string format = "original", System.Threading.CancellationToken cancellationToken = default) => inner.FileExistsAsync(fileName, format, cancellationToken);
            public Stream GetStream(string fileName, IEnumerable<FileMeta> metaInfo, string format = "original") => inner.GetStream(fileName, metaInfo, format);

            public Task DeleteAsync(string fileName, System.Threading.CancellationToken cancellationToken = default)
            {
                DeleteCalled = true;
                throw new InvalidOperationException("storage unavailable");
            }
        }

        public sealed class StoredFileDto
        {
            public string FileName { get; set; }
            public string SourceName { get; set; }
            public string FieldName { get; set; }
            public string ContentType { get; set; }
            public long Length { get; set; }
        }

        sealed class FailingAfterStream : MemoryStream
        {
            readonly int failAfter;

            public FailingAfterStream(byte[] data, int failAfter) : base(data) => this.failAfter = failAfter;

            public override int Read(byte[] buffer, int offset, int count)
            {
                if (Position >= failAfter)
                    throw new IOException("client disconnected");
                return base.Read(buffer, offset, (int)Math.Min(count, failAfter - Position));
            }

            public override Task<int> ReadAsync(byte[] buffer, int offset, int count, System.Threading.CancellationToken cancellationToken) => Task.FromResult(Read(buffer, offset, count));

            public override ValueTask<int> ReadAsync(Memory<byte> buffer, System.Threading.CancellationToken cancellationToken = default)
            {
                var array = new byte[buffer.Length];
                var read = Read(array, 0, array.Length);
                array.AsSpan(0, read).CopyTo(buffer.Span);
                return new ValueTask<int>(read);
            }
        }
    }
}
