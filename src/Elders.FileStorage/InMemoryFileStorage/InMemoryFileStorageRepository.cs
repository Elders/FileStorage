using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using FileStorage.FileFormats;

namespace FileStorage.InMemoryFileStorage
{
    public class InMemoryFileStorageRepository : IFileStorageRepository
    {
        readonly ConcurrentDictionary<string, InMemoryFile> storage = new ConcurrentDictionary<string, InMemoryFile>();
        readonly InMemoryFileStorageSettings storageSettings;

        public InMemoryFileStorageRepository(InMemoryFileStorageSettings storageSettings)
        {
            if (storageSettings is null) throw new ArgumentNullException(nameof(storageSettings));
            this.storageSettings = storageSettings;
        }

        public async Task<IFile> DownloadAsync(string fileName, string format = "original", CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(fileName)) throw new ArgumentNullException(nameof(fileName));

            if (storage.TryGetValue(GetKey(fileName, format), out var stored))
                return new LocalFile(stored.Data, fileName);

            if (format == Original.FormatName || storageSettings.IsGenerationEnabled == false)
                return null;

            var original = await DownloadAsync(fileName, Original.FormatName, cancellationToken).ConfigureAwait(false);
            if (original is null)
                return null;

            var generated = storageSettings.Generator.Generate(original.Data, format);
            return new LocalFile(generated.Data, fileName);
        }

        public Task<bool> FileExistsAsync(string fileName, string format = "original", CancellationToken cancellationToken = default)
        {
            var key = GetKey(fileName, format);
            return Task.FromResult(storage.ContainsKey(key));
        }

        public Task<string> GetFileUriAsync(string fileName, string format = "original", CancellationToken cancellationToken = default)
        {
            var key = GetKey(fileName, format);
            return Task.FromResult(storage.ContainsKey(key) ? key : string.Empty);
        }

        public Stream GetStream(string fileName, IEnumerable<FileMeta> metaInfo, string format = "original")
        {
            if (string.IsNullOrWhiteSpace(fileName)) throw new ArgumentNullException(nameof(fileName));
            if (metaInfo is null) throw new ArgumentNullException(nameof(metaInfo));

            return new InMemoryUploadStream(data => UploadAsync(fileName, data, metaInfo, format));
        }

        public Task UploadAsync(string fileName, byte[] data, IEnumerable<FileMeta> metaInfo, string format = "original", CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(fileName)) throw new ArgumentNullException(nameof(fileName));
            if (data is null) throw new ArgumentNullException(nameof(data));
            if (metaInfo is null) throw new ArgumentNullException(nameof(metaInfo));

            var key = GetKey(fileName, format);

            var metaDictionary = new Dictionary<string, string>();
            foreach (var meta in metaInfo)
            {
                metaDictionary.Add(Uri.EscapeDataString(meta.Key), Uri.EscapeDataString(meta.Value));
            }

            var contentType = data.GetMimeType();

            var file = new InMemoryFile(data, metaDictionary, contentType);

            storage[key] = file;

            return Task.CompletedTask;
        }

        public Task DeleteAsync(string fileName, CancellationToken cancellationToken = default)
        {
            foreach (var format in storageSettings.Generator.Formats)
            {
                var key = GetKey(fileName, format.Name);

                storage.TryRemove(key, out _);
            }

            return Task.CompletedTask;
        }

        string GetKey(string fileName, string format)
        {
            return format + "/" + fileName;
        }


        sealed class InMemoryUploadStream : MemoryStream
        {
            readonly Func<byte[], Task> store;
            bool stored;

            public InMemoryUploadStream(Func<byte[], Task> store) => this.store = store;

            protected override void Dispose(bool disposing)
            {
                if (disposing && stored == false)
                {
                    stored = true;
                    store(ToArray()).GetAwaiter().GetResult();
                }
                base.Dispose(disposing);
            }
        }

        class InMemoryFile
        {
            public InMemoryFile(byte[] data, Dictionary<string, string> metaInfo, string contentType)
            {
                Data = data;
                MetaInfo = metaInfo;
                ContentType = contentType;
            }

            public byte[] Data { get; private set; }

            public Dictionary<string, string> MetaInfo { get; private set; }

            public string ContentType { get; private set; }
        }
    }
}
