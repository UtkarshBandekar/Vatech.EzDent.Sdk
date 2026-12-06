using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Vatech.EzDent.Sdk.Dicom;
using Vatech.EzDent.Sdk.Discovery;
using Vatech.EzDent.Sdk.Models;

namespace Vatech.EzDent.Sdk.Services
{
    /// <summary>
    /// Options controlling how exported X-ray images (e.g., <c>C:\xray\IS*.png</c>) are matched back to patients.
    /// </summary>
    public sealed class EzDentExportMatchOptions
    {
        /// <summary>
        /// Directories searched for companion <c>&lt;stem&gt;.dcm</c> files when the exported file is a PNG/JPEG.
        /// When empty, defaults to discovered <c>Cache\Images</c> and <c>Common\FM\FMData\Files</c> if available.
        /// </summary>
        public IList<string> CompanionDicomDirectories { get; } = new List<string>();

        /// <summary>
        /// Known chart numbers to check for inside exported filenames or subfolders.
        /// </summary>
        public IList<string> KnownChartNumbers { get; } = new List<string>();

        /// <summary>
        /// Maximum time window after opening a patient in EzDent-i to consider them a recent fallback match.
        /// Defaults to 30 minutes.
        /// </summary>
        public TimeSpan RecentPatientWindow { get; set; } = TimeSpan.FromMinutes(30);

        /// <summary>
        /// Age threshold within <see cref="RecentPatientWindow"/> where a single recent patient gets
        /// <see cref="ExportMatchConfidence.Medium"/> instead of <see cref="ExportMatchConfidence.Low"/>.
        /// Defaults to 10 minutes.
        /// </summary>
        public TimeSpan MediumConfidenceWindow { get; set; } = TimeSpan.FromMinutes(10);
    }

    /// <summary>
    /// Resolves which patient an exported EzDent-i X-ray file belongs to, using:
    /// 1) Direct DICOM <c>(0010,0020)</c> PatientID,
    /// 2) Companion <c>.dcm</c> with matching file stem (e.g. in <c>Cache\Images</c> or <c>FMData</c>),
    /// 3) Known chart numbers in filename/folder,
    /// 4) Fallback to recently opened patients within a configurable window.
    /// </summary>
    public sealed class EzDentExportMatcher
    {
        private readonly IEzDentClient? _client;
        private readonly EzDentExportMatchOptions _options;

        /// <summary>
        /// Initializes a new <see cref="EzDentExportMatcher"/>.
        /// </summary>
        public EzDentExportMatcher(IEzDentClient? client = null, EzDentExportMatchOptions? options = null)
        {
            _client = client;
            _options = options ?? new EzDentExportMatchOptions();
        }

        /// <summary>
        /// Attempts to match an exported image file to a patient and returns both the match and confidence level.
        /// </summary>
        public ExportedImagePatientMatch Match(string exportedFilePath, IReadOnlyList<RecentOpenedPatient>? recentOverride = null)
        {
            if (string.IsNullOrWhiteSpace(exportedFilePath))
            {
                return new ExportedImagePatientMatch
                {
                    Confidence = ExportMatchConfidence.None,
                    Source = ExportMatchSource.Unmatched,
                    Reason = "Exported file path was empty."
                };
            }

            // 1. Direct DICOM file
            if (string.Equals(Path.GetExtension(exportedFilePath), ".dcm", StringComparison.OrdinalIgnoreCase) &&
                DicomMetadataReader.TryRead(exportedFilePath, out var directDicom) &&
                directDicom != null &&
                !string.IsNullOrWhiteSpace(directDicom.PatientId))
            {
                return new ExportedImagePatientMatch
                {
                    ChartNumber = directDicom.PatientId,
                    PatientName = NormalizeDicomName(directDicom.PatientName),
                    Confidence = ExportMatchConfidence.High,
                    Source = ExportMatchSource.DicomHeader,
                    Reason = "Read PatientID directly from DICOM (0010,0020) header.",
                    CompanionDicomPath = exportedFilePath
                };
            }

            // 2. Companion <stem>.dcm in same folder or EzDent-i Cache/Images / FMData
            var companionPath = FindCompanionDicomPath(exportedFilePath);
            if (companionPath != null &&
                DicomMetadataReader.TryRead(companionPath, out var companionDicom) &&
                companionDicom != null &&
                !string.IsNullOrWhiteSpace(companionDicom.PatientId))
            {
                return new ExportedImagePatientMatch
                {
                    ChartNumber = companionDicom.PatientId,
                    PatientName = NormalizeDicomName(companionDicom.PatientName),
                    Confidence = ExportMatchConfidence.High,
                    Source = ExportMatchSource.CompanionDicomFile,
                    Reason = $"Matched companion DICOM '{Path.GetFileName(companionPath)}' with PatientID (0010,0020).",
                    CompanionDicomPath = companionPath
                };
            }

            // 3. Filename or parent folder contains a known ChartNumber
            if (_options.KnownChartNumbers.Count > 0)
            {
                var fileName = Path.GetFileNameWithoutExtension(exportedFilePath) ?? string.Empty;
                var parentFolder = Path.GetFileName(Path.GetDirectoryName(exportedFilePath) ?? string.Empty) ?? string.Empty;

                var matchedChart = _options.KnownChartNumbers
                    .Where(c => !string.IsNullOrWhiteSpace(c))
                    .OrderByDescending(c => c.Length)
                    .FirstOrDefault(chart =>
                        ContainsToken(fileName, chart) || ContainsToken(parentFolder, chart));

                if (!string.IsNullOrWhiteSpace(matchedChart))
                {
                    return new ExportedImagePatientMatch
                    {
                        ChartNumber = matchedChart,
                        Confidence = ExportMatchConfidence.Medium,
                        Source = ExportMatchSource.FilePathPattern,
                        Reason = $"Exported file path contained known chart number '{matchedChart}'."
                    };
                }
            }

            // 4. Fallback to most recently opened patient(s)
            var recent = recentOverride ?? _client?.GetRecentOpenedPatients(_options.RecentPatientWindow) ?? Array.Empty<RecentOpenedPatient>();
            if (recent.Count > 0)
            {
                var cutoff = DateTimeOffset.UtcNow - _options.RecentPatientWindow;
                var inWindow = recent
                    .Where(r => r.OpenedAtUtc >= cutoff)
                    .OrderByDescending(r => r.OpenedAtUtc)
                    .ToList();

                if (inWindow.Count > 0)
                {
                    var distinctCharts = inWindow
                        .Select(r => r.Patient.ChartNumber)
                        .Where(c => !string.IsNullOrWhiteSpace(c))
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToList();

                    var latest = inWindow[0];
                    var age = DateTimeOffset.UtcNow - latest.OpenedAtUtc;

                    if (distinctCharts.Count == 1)
                    {
                        var confidence = age <= _options.MediumConfidenceWindow
                            ? ExportMatchConfidence.Medium
                            : ExportMatchConfidence.Low;

                        return new ExportedImagePatientMatch
                        {
                            ChartNumber = latest.Patient.ChartNumber,
                            PatientName = FormatPatientName(latest.Patient),
                            Confidence = confidence,
                            Source = ExportMatchSource.RecentOpenedPatient,
                            Reason = $"Matched to the only patient opened in EzDent-i within the last {(int)Math.Ceiling(age.TotalMinutes)} minute(s).",
                            CandidateChartNumbers = distinctCharts
                        };
                    }

                    return new ExportedImagePatientMatch
                    {
                        ChartNumber = latest.Patient.ChartNumber,
                        PatientName = FormatPatientName(latest.Patient),
                        Confidence = ExportMatchConfidence.Low,
                        Source = ExportMatchSource.RecentOpenedPatient,
                        Reason = $"{distinctCharts.Count} different patients were opened in EzDent-i within the last {(int)_options.RecentPatientWindow.TotalMinutes} minutes; confirm with staff.",
                        CandidateChartNumbers = distinctCharts
                    };
                }
            }

            return new ExportedImagePatientMatch
            {
                Confidence = ExportMatchConfidence.None,
                Source = ExportMatchSource.Unmatched,
                Reason = "No DICOM PatientID, companion .dcm file, filename pattern, or recent EzDent-i launch matched this export."
            };
        }

        private string? FindCompanionDicomPath(string exportedFilePath)
        {
            var stem = Path.GetFileNameWithoutExtension(exportedFilePath);
            if (string.IsNullOrWhiteSpace(stem))
            {
                return null;
            }

            var dcmFileName = stem + ".dcm";
            var sameDir = Path.GetDirectoryName(exportedFilePath);
            if (!string.IsNullOrWhiteSpace(sameDir))
            {
                var localCandidate = Path.Combine(sameDir, dcmFileName);
                if (File.Exists(localCandidate))
                {
                    return localCandidate;
                }
            }

            var searchDirs = new List<string>(_options.CompanionDicomDirectories);
            if (searchDirs.Count == 0)
            {
                var install = _client?.DiscoverInstallation() ?? EzDentInstallationLocator.Discover();
                if (!string.IsNullOrWhiteSpace(install.CacheImagesDirectory))
                {
                    searchDirs.Add(install.CacheImagesDirectory!);
                }

                if (!string.IsNullOrWhiteSpace(install.FmDataFilesDirectory))
                {
                    searchDirs.Add(install.FmDataFilesDirectory!);
                }
            }

            foreach (var dir in searchDirs)
            {
                if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
                {
                    continue;
                }

                var direct = Path.Combine(dir, dcmFileName);
                if (File.Exists(direct))
                {
                    return direct;
                }

                try
                {
                    var nested = Directory.EnumerateFiles(dir, dcmFileName, SearchOption.AllDirectories).FirstOrDefault();
                    if (nested != null)
                    {
                        return nested;
                    }
                }
                catch
                {
                    // Ignore inaccessible subdirectories.
                }
            }

            return null;
        }

        private static bool ContainsToken(string haystack, string chartNumber)
        {
            var idx = haystack.IndexOf(chartNumber, StringComparison.OrdinalIgnoreCase);
            if (idx < 0)
            {
                return false;
            }

            bool startOk = idx == 0 || !char.IsLetterOrDigit(haystack[idx - 1]);
            int endIdx = idx + chartNumber.Length;
            bool endOk = endIdx == haystack.Length || !char.IsLetterOrDigit(haystack[endIdx]);
            return startOk && endOk;
        }

        private static string? NormalizeDicomName(string? dicomName)
        {
            if (string.IsNullOrWhiteSpace(dicomName))
            {
                return null;
            }

            var parts = dicomName!.Split('^');
            if (parts.Length >= 2)
            {
                return $"{parts[1].Trim()} {parts[0].Trim()}".Trim();
            }

            return dicomName.Trim();
        }

        private static string FormatPatientName(EzDentPatient patient)
        {
            return $"{patient.FirstName} {patient.LastName}".Trim();
        }
    }
}
