using System;

namespace Vatech.EzDent.Sdk.Models
{
    /// <summary>
    /// Event arguments raised when EzDent-i finishes writing an exported image into the watched export folder.
    /// </summary>
    public sealed class EzDentExportedImageEventArgs : EventArgs
    {
        /// <summary>
        /// Initializes a new instance of <see cref="EzDentExportedImageEventArgs"/>.
        /// </summary>
        public EzDentExportedImageEventArgs(
            string filePath,
            string fileName,
            long fileSizeBytes,
            DateTimeOffset detectedAtUtc,
            ExportedImagePatientMatch? patientMatch = null)
        {
            FilePath = filePath;
            FileName = fileName;
            FileSizeBytes = fileSizeBytes;
            DetectedAtUtc = detectedAtUtc;
            PatientMatch = patientMatch;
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
        /// File size in bytes once the file finished flushing to disk.
        /// </summary>
        public long FileSizeBytes { get; }

        /// <summary>
        /// UTC timestamp when the file became ready.
        /// </summary>
        public DateTimeOffset DetectedAtUtc { get; }

        /// <summary>
        /// Best-effort patient attribution and confidence score, if an <see cref="Services.EzDentExportMatcher"/> is configured.
        /// </summary>
        public ExportedImagePatientMatch? PatientMatch { get; }
    }
}
