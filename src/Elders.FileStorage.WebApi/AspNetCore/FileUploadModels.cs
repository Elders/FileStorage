using System;
using System.Collections.Generic;

namespace FileStorage.AspNetCore
{
    public sealed class StoredFile
    {
        public StoredFile(string fileName, string sourceName, string fieldName, string contentType, long length)
        {
            FileName = fileName;
            SourceName = sourceName;
            FieldName = fieldName;
            ContentType = contentType;
            Length = length;
        }

        /// <summary>Name the file is stored under.</summary>
        public string FileName { get; }

        /// <summary>File name sent by the client.</summary>
        public string SourceName { get; }

        /// <summary>Name of the form field that carried the file.</summary>
        public string FieldName { get; }

        /// <summary>Content type detected from the file bytes.</summary>
        public string ContentType { get; }

        public long Length { get; }
    }

    public sealed class FileUploadResult
    {
        public FileUploadResult(IReadOnlyList<StoredFile> files, IReadOnlyDictionary<string, string[]> form)
        {
            Files = files;
            Form = form;
        }

        public IReadOnlyList<StoredFile> Files { get; }

        /// <summary>Non-file form fields, by field name.</summary>
        public IReadOnlyDictionary<string, string[]> Form { get; }
    }

    public sealed class FileUploadOptions
    {
        /// <summary>
        /// When true, each file is read into memory and stored in every format registered in the <see cref="IFileGenerator"/>.
        /// When false, only the original is stored, streamed without buffering the whole file.
        /// </summary>
        public bool GenerateFormats { get; set; }

        /// <summary>Chooses the stored name from the client file name. Defaults to a new GUID.</summary>
        public Func<string, string> FileNameFactory { get; set; }
    }
}
