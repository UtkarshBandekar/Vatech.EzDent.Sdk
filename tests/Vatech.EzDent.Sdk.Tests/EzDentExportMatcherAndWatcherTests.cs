using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Vatech.EzDent.Sdk.Dicom;
using Vatech.EzDent.Sdk.Models;
using Vatech.EzDent.Sdk.Services;
using Xunit;

namespace Vatech.EzDent.Sdk.Tests;

public sealed class EzDentExportMatcherAndWatcherTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _exportDir;
    private readonly string _cacheDir;

    public EzDentExportMatcherAndWatcherTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "VatechExportTests_" + Guid.NewGuid().ToString("N"));
        _exportDir = Path.Combine(_tempDir, "xray");
        _cacheDir = Path.Combine(_tempDir, "Cache", "Images");
        Directory.CreateDirectory(_exportDir);
        Directory.CreateDirectory(_cacheDir);
    }

    [Fact]
    public void Match_DirectDicomFile_ReturnsHighConfidencePatientId()
    {
        var dcmPath = Path.Combine(_exportDir, "IS20261030_120336.dcm");
        WriteMinimalDicom(dcmPath, patientId: "CH-901", patientName: "Deshmukh^Meera");

        var matcher = new EzDentExportMatcher();
        var match = matcher.Match(dcmPath);

        Assert.Equal(ExportMatchConfidence.High, match.Confidence);
        Assert.Equal(ExportMatchSource.DicomHeader, match.Source);
        Assert.Equal("CH-901", match.ChartNumber);
        Assert.Equal("Meera Deshmukh", match.PatientName);
    }

    [Fact]
    public void Match_PngExportWithCompanionDicomInCache_ReturnsHighConfidence()
    {
        const string stem = "IS20261030_120336_7188_57355894";
        var pngPath = Path.Combine(_exportDir, stem + ".png");
        var dcmPath = Path.Combine(_cacheDir, stem + ".dcm");

        File.WriteAllBytes(pngPath, new byte[] { 137, 80, 78, 71 });
        WriteMinimalDicom(dcmPath, patientId: "P-202", patientName: "Joshi^Kabir");

        var options = new EzDentExportMatchOptions();
        options.CompanionDicomDirectories.Add(_cacheDir);

        var matcher = new EzDentExportMatcher(options: options);
        var match = matcher.Match(pngPath);

        Assert.Equal(ExportMatchConfidence.High, match.Confidence);
        Assert.Equal(ExportMatchSource.CompanionDicomFile, match.Source);
        Assert.Equal("P-202", match.ChartNumber);
        Assert.Equal("Kabir Joshi", match.PatientName);
        Assert.Equal(dcmPath, match.CompanionDicomPath);
    }

    [Fact]
    public void Match_PngWithoutDicom_FallsBackToRecentOpenedPatientWithConfidence()
    {
        var pngPath = Path.Combine(_exportDir, "IS20261030_999999.png");
        File.WriteAllBytes(pngPath, new byte[] { 137, 80, 78, 71 });

        var matcher = new EzDentExportMatcher();

        // Single recent patient (2 min ago) -> Medium confidence
        var singleRecent = new List<RecentOpenedPatient>
        {
            new(new EzDentPatient { ChartNumber = "P-55", FirstName = "Aarav", LastName = "Sharma" }, DateTimeOffset.UtcNow.AddMinutes(-2))
        };
        var mediumMatch = matcher.Match(pngPath, singleRecent);
        Assert.Equal(ExportMatchConfidence.Medium, mediumMatch.Confidence);
        Assert.Equal(ExportMatchSource.RecentOpenedPatient, mediumMatch.Source);
        Assert.Equal("P-55", mediumMatch.ChartNumber);

        // Multiple recent patients -> Low confidence with candidates
        var multiRecent = new List<RecentOpenedPatient>
        {
            new(new EzDentPatient { ChartNumber = "P-56", FirstName = "Neha", LastName = "Rao" }, DateTimeOffset.UtcNow.AddMinutes(-1)),
            new(new EzDentPatient { ChartNumber = "P-55", FirstName = "Aarav", LastName = "Sharma" }, DateTimeOffset.UtcNow.AddMinutes(-3))
        };
        var lowMatch = matcher.Match(pngPath, multiRecent);
        Assert.Equal(ExportMatchConfidence.Low, lowMatch.Confidence);
        Assert.Equal(2, lowMatch.CandidateChartNumbers.Count);
    }

    [Fact]
    public async Task Watcher_WaitsForFileReadyAndNeverImportsSameFileTwice()
    {
        var stateFile = Path.Combine(_tempDir, "processed.log");
        var raisedFiles = new List<string>();
        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        using (var watcher = new EzDentExportWatcher(new EzDentExportWatcherOptions
        {
            ExportDirectory = _tempDir + "/xray", // Forward-slash test
            ProcessedRegistryFilePath = stateFile,
            FileStabilityPollMs = 50,
            FileStabilityTimeoutMs = 5000
        }))
        {
            watcher.ImageExported += (_, args) =>
            {
                raisedFiles.Add(args.FileName);
                tcs.TrySetResult(true);
            };
            watcher.Start();

            var testFile = Path.Combine(_exportDir, "IS_TEST_01.png");
            await File.WriteAllBytesAsync(testFile, new byte[] { 1, 2, 3, 4 });

            var completed = await Task.WhenAny(tcs.Task, Task.Delay(4000));
            Assert.Same(tcs.Task, completed);
            Assert.Single(raisedFiles);
            Assert.True(watcher.IsAlreadyProcessed(testFile));
        }

        // Restarting watcher with same state file remembers the already-imported file.
        using (var restartedWatcher = new EzDentExportWatcher(new EzDentExportWatcherOptions
        {
            ExportDirectory = _exportDir,
            ProcessedRegistryFilePath = stateFile
        }))
        {
            Assert.True(restartedWatcher.IsAlreadyProcessed(Path.Combine(_exportDir, "IS_TEST_01.png")));
        }
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }
        catch
        {
            // Ignore cleanup errors.
        }
    }

    private static void WriteMinimalDicom(string path, string patientId, string patientName)
    {
        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write);
        using var bw = new BinaryWriter(fs, Encoding.ASCII);

        bw.Write(new byte[128]);
        bw.Write(Encoding.ASCII.GetBytes("DICM"));

        WriteExplicitElement(bw, 0x0002, 0x0010, "UI", "1.2.840.10008.1.2.1");
        WriteExplicitElement(bw, 0x0010, 0x0010, "PN", patientName);
        WriteExplicitElement(bw, 0x0010, 0x0020, "LO", patientId);
    }

    private static void WriteExplicitElement(BinaryWriter bw, ushort group, ushort element, string vr, string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        if (bytes.Length % 2 != 0)
        {
            Array.Resize(ref bytes, bytes.Length + 1);
            bytes[^1] = (byte)' ';
        }

        bw.Write(group);
        bw.Write(element);
        bw.Write(Encoding.ASCII.GetBytes(vr));
        bw.Write((ushort)bytes.Length);
        bw.Write(bytes);
    }
}
