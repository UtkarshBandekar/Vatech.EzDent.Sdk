using System;
using System.Collections.Generic;

namespace Vatech.EzDent.Sdk.Models
{
    /// <summary>
    /// Indicates how confident the SDK is that an exported X-ray belongs to the matched patient.
    /// </summary>
    public enum ExportMatchConfidence
    {
        /// <summary>
        /// No match could be determined; prompt staff to pick the patient.
        /// </summary>
        None = 0,

        /// <summary>
        /// Low-confidence fallback (for example, multiple patients were opened recently or the last launch was older).
        /// Staff confirmation is recommended.
        /// </summary>
        Low = 1,

        /// <summary>
        /// Medium-confidence heuristic (for example, a single patient was recently opened in EzDent-i,
        /// or the filename/folder matched a known chart number).
        /// </summary>
        Medium = 2,

        /// <summary>
        /// High-confidence match read directly from a DICOM <c>PatientID</c> tag (<c>(0010,0020)</c>)
        /// in the exported <c>.dcm</c> or its companion <c>.dcm</c> file.
        /// </summary>
        High = 3
    }

    /// <summary>
    /// Identifies which matching strategy produced the patient attribution.
    /// </summary>
    public enum ExportMatchSource
    {
        /// <summary>
        /// Could not match the exported image to a patient.
        /// </summary>
        Unmatched = 0,

        /// <summary>
        /// Read directly from the exported <c>.dcm</c> file's DICOM header.
        /// </summary>
        DicomHeader = 1,

        /// <summary>
        /// Read from a companion <c>.dcm</c> file sharing the same stem (e.g., in <c>Cache\Images</c> or <c>FMData</c>).
        /// </summary>
        CompanionDicomFile = 2,

        /// <summary>
        /// Matched a known chart number embedded in the file name or parent directory.
        /// </summary>
        FilePathPattern = 3,

        /// <summary>
        /// Matched to the patient most recently opened via <see cref="Services.IEzDentClient.OpenPatientAsync"/>.
        /// </summary>
        RecentOpenedPatient = 4
    }

    /// <summary>
    /// Describes the best-effort patient attribution for an exported EzDent-i image.
    /// </summary>
    public sealed class ExportedImagePatientMatch
    {
        /// <summary>
        /// Matched PMS chart number / DICOM PatientID, if any.
        /// </summary>
        public string? ChartNumber { get; set; }

        /// <summary>
        /// Matched patient name (from DICOM header or recent PMS launch), if available.
        /// </summary>
        public string? PatientName { get; set; }

        /// <summary>
        /// Confidence level so the PMS can decide whether to auto-attach or ask staff to confirm.
        /// </summary>
        public ExportMatchConfidence Confidence { get; set; } = ExportMatchConfidence.None;

        /// <summary>
        /// Strategy that produced this match.
        /// </summary>
        public ExportMatchSource Source { get; set; } = ExportMatchSource.Unmatched;

        /// <summary>
        /// Human-readable explanation of how the match was determined.
        /// </summary>
        public string Reason { get; set; } = string.Empty;

        /// <summary>
        /// Path to the companion <c>.dcm</c> file if one was used to resolve the patient.
        /// </summary>
        public string? CompanionDicomPath { get; set; }

        /// <summary>
        /// Distinct candidate chart numbers seen in the recent launch window when confidence is ambiguous.
        /// </summary>
        public IReadOnlyList<string> CandidateChartNumbers { get; set; } = Array.Empty<string>();
    }
}
