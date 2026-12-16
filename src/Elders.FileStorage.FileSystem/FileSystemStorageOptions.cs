using System;

namespace FileStorage.FileSystem
{
    public class FileSystemStorageOptions
    {
        /// <summary>Folder that holds the files. Created on the first write.</summary>
        public string RootPath { get; set; }

        /// <summary>URL that serves <see cref="RootPath"/>. When not set, links are absolute file paths.</summary>
        public string BaseUrl { get; set; }

        public void Validate()
        {
            if (string.IsNullOrWhiteSpace(RootPath))
                throw new ArgumentException("A root path is required.", nameof(RootPath));

            if (string.IsNullOrWhiteSpace(BaseUrl) == false
                && (Uri.TryCreate(BaseUrl, UriKind.Absolute, out var uri) == false || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)))
                throw new ArgumentException($"'{BaseUrl}' is not an absolute http or https URL.", nameof(BaseUrl));
        }
    }
}
