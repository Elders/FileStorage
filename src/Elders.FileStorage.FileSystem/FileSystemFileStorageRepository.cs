using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FileStorage.Extensions;

namespace FileStorage.FileSystem
{
    public class FileSystemFileStorageRepository : IFileStorageRepository
    {
        const int BufferSize = 81_920;

        static readonly char[] Separators = { '/', '\\' };
        static readonly char[] InvalidNameChars = Path.GetInvalidFileNameChars();

        readonly FileSystemStorageOptions options;
        readonly IFileGenerator generator;

        public FileSystemFileStorageRepository(FileSystemStorageOptions options, IFileGenerator generator)
        {
            if (options is null) throw new ArgumentNullException(nameof(options));
            if (generator is null) throw new ArgumentNullException(nameof(generator));

            options.Validate();

            this.options = options;
            this.generator = generator;
            RootPath = Path.GetFullPath(options.RootPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        }

        internal string RootPath { get; }

        public async Task UploadAsync(string fileName, byte[] data, IEnumerable<FileMeta> metaInfo, string format = "original", CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(fileName)) throw new ArgumentNullException(nameof(fileName));
            if (data is null) throw new ArgumentNullException(nameof(data));
            if (metaInfo is null) throw new ArgumentNullException(nameof(metaInfo));

            var path = GetPath(fileName, format);
            var temp = CreateTempPath(path);
            try
            {
                using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize, useAsync: true))
                    await file.WriteAsync(data, 0, data.Length, cancellationToken).ConfigureAwait(false);

                MoveIntoPlace(temp, path);
            }
            catch
            {
                TryDelete(temp);
                throw;
            }
        }

        public async Task<IFile> DownloadAsync(string fileName, string format = "original", CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(fileName)) throw new ArgumentNullException(nameof(fileName));

            var path = GetPath(fileName, format);
            try
            {
                using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, useAsync: true))
                    return new LocalFile(await file.ToByteArrayAsync(cancellationToken).ConfigureAwait(false), fileName);
            }
            catch (FileNotFoundException)
            {
                return null;
            }
            catch (DirectoryNotFoundException)
            {
                return null;
            }
        }

        public Task<bool> FileExistsAsync(string fileName, string format = "original", CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(fileName)) throw new ArgumentNullException(nameof(fileName));

            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(File.Exists(GetPath(fileName, format)));
        }

        public Task<string> GetFileUriAsync(string fileName, string format = "original", CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(fileName)) throw new ArgumentNullException(nameof(fileName));

            var path = GetPath(fileName, format);

            if (string.IsNullOrWhiteSpace(options.BaseUrl))
                return Task.FromResult(path);

            var segments = new[] { format }.Concat(SplitName(fileName)).Select(Uri.EscapeDataString);
            return Task.FromResult(options.BaseUrl.TrimEnd('/') + "/" + string.Join("/", segments));
        }

        public Stream GetStream(string fileName, IEnumerable<FileMeta> metaInfo, string format = "original")
        {
            if (string.IsNullOrWhiteSpace(fileName)) throw new ArgumentNullException(nameof(fileName));
            if (metaInfo is null) throw new ArgumentNullException(nameof(metaInfo));

            var path = GetPath(fileName, format);
            var temp = CreateTempPath(path);
            return new FileSystemFileStorageStream(new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize, useAsync: true), temp, path);
        }

        public Task DeleteAsync(string fileName, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(fileName)) throw new ArgumentNullException(nameof(fileName));

            var paths = generator.Formats.Select(format => GetPath(fileName, format.Name)).ToList();
            foreach (var path in paths)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (File.Exists(path))
                    File.Delete(path);
            }

            return Task.CompletedTask;
        }

        internal string GetPath(string fileName, string format)
        {
            if (string.IsNullOrWhiteSpace(format)) throw new ArgumentNullException(nameof(format));
            if (format.IndexOfAny(Separators) >= 0 || IsValidSegment(format) == false)
                throw new ArgumentException($"'{format}' is not a valid format name.", nameof(format));

            var segments = SplitName(fileName);
            if (segments.Length == 0 || segments.All(IsValidSegment) == false)
                throw new ArgumentException($"'{fileName}' is not a valid file name.", nameof(fileName));

            var path = Path.GetFullPath(Path.Combine(new[] { RootPath, format }.Concat(segments).ToArray()));
            if (path.StartsWith(RootPath, StringComparison.OrdinalIgnoreCase) == false)
                throw new ArgumentException($"'{fileName}' is outside the storage folder.", nameof(fileName));

            return path;
        }

        internal static void MoveIntoPlace(string temp, string path)
        {
#if NETSTANDARD2_0
            try
            {
                File.Move(temp, path);
            }
            catch (IOException) when (File.Exists(path))
            {
                File.Replace(temp, path, null, ignoreMetadataErrors: true);
            }
#else
            File.Move(temp, path, overwrite: true);
#endif
        }

        internal static void TryDelete(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        static string CreateTempPath(string path)
        {
            var directory = Path.GetDirectoryName(path);
            Directory.CreateDirectory(directory);
            return Path.Combine(directory, "." + Path.GetFileName(path) + "." + Guid.NewGuid().ToString("N") + ".tmp");
        }

        static string[] SplitName(string fileName)
        {
            return fileName.Split(Separators);
        }

        static bool IsValidSegment(string segment)
        {
            return string.IsNullOrWhiteSpace(segment) == false
                && segment != "."
                && segment != ".."
                && segment.IndexOfAny(InvalidNameChars) < 0;
        }
    }
}
