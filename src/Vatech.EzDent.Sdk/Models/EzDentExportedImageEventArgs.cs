using System;

namespace Vatech.EzDent.Sdk.Models
{
    /// <summary>
    /// Event arguments raised when EzDent-i exports a new image into the configured export folder.
    /// </summary>
    public sealed class EzDentExportedImageEventArgs : EventArgs
    {
        /// <summary>
        /// Initializes a new instance of <see cref="EzDentExportedImageEventArgs"/>.
        /// </summary>
        public EzDentExportedImageEventArgs(string filePath, string fileName, long fileSizeBytes, DateTimeOffset detectedAtUtc)
        {
            FilePath = filePath;
            FileName = fileName;
            FileSizeBytes = fileSizeBytes;
            DetectedAtUtc = detectedAtUtc;
        }

        /// <summary>
        /// Full path to the exported image file (for example, <c>C:\xray\IS20261030_120336_7188_57355894.png</c>).
        /// </summary>
        public string FilePath { get; }

        /// <summary>
        /// File name including extension.
        /// </summary>
        public string FileName { get; }

        /// <summary>
        /// File size in bytes when detected.
        /// </summary>
        public long FileSizeBytes { get; }

        /// <summary>
        /// UTC timestamp when the file was observed.
        /// </summary>
        public DateTimeOffset DetectedAtUtc { get; }
    }
}
