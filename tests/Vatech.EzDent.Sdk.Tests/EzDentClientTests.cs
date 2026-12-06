using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Vatech.EzDent.Sdk.Abstractions;
using Vatech.EzDent.Sdk.Discovery;
using Vatech.EzDent.Sdk.Models;
using Vatech.EzDent.Sdk.Services;
using Xunit;

namespace Vatech.EzDent.Sdk.Tests;

public sealed class EzDentClientTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _binDir;

    public EzDentClientTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "VatechEzDentTests_" + Guid.NewGuid().ToString("N"));
        _binDir = Path.Combine(_tempDir, "Bin");
        Directory.CreateDirectory(_binDir);
    }

    [Fact]
    public async Task OpenPatientAsync_ReturnsImmediatelyRespectsMinimumDelayAndEmptiesFileInBackground()
    {
        var loaderPath = Path.Combine(_binDir, EzDentInstallationLocator.StandardLoaderExe);
        await File.WriteAllTextAsync(loaderPath, "stub");

        var handle = new FakeProcessHandle(12345, hasExited: true);
        var runner = new FakeProcessRunner(handle);
        var client = new EzDentClient(runner);

        var sw = Stopwatch.StartNew();
        var result = await client.OpenPatientAsync(
            new EzDentPatient
            {
                ChartNumber = "1001",
                FirstName = "Priya",
                LastName = "Nair",
                Birthday = new DateTime(1990, 7, 21),
                Gender = EzDentGender.Female
            },
            new EzDentLaunchOptions
            {
                CustomBinDirectory = _binDir,
                CleanupLinkageXmlAfterLaunch = true,
                CleanupMinimumDelayMs = 250,
                CleanupTimeoutMs = 2000
            });
        sw.Stop();

        Assert.True(result.Success);
        Assert.Equal(EzDentLaunchErrorCode.None, result.ErrorCode);
        Assert.Equal(12345, result.ProcessId);
        Assert.Equal(loaderPath, result.LoaderPath);
        Assert.NotNull(runner.LastStartInfo);
        Assert.Equal(loaderPath, runner.LastStartInfo!.FileName);
        Assert.Equal(_binDir, runner.LastStartInfo.WorkingDirectory);

        // Returns immediately without blocking on CleanupMinimumDelayMs.
        var linkagePath = Path.Combine(_binDir, "linkage.xml");
        Assert.True(File.Exists(linkagePath));
        Assert.Contains("ChartNumber=\"1001\"", await File.ReadAllTextAsync(linkagePath));

        // After the minimum delay passes, linkage.xml still exists and is emptied (not deleted).
        await Task.Delay(500);
        Assert.True(File.Exists(linkagePath));
        Assert.Equal(string.Empty, await File.ReadAllTextAsync(linkagePath));
    }

    [Fact]
    public async Task OpenPatientAsync_SecondLaunchCancelsPendingCleanupFromFirstLaunch()
    {
        var loaderPath = Path.Combine(_binDir, EzDentInstallationLocator.StandardLoaderExe);
        await File.WriteAllTextAsync(loaderPath, "stub");

        var client = new EzDentClient(new FakeProcessRunner(new FakeProcessHandle(10, hasExited: true)));

        await client.OpenPatientAsync(
            new EzDentPatient { ChartNumber = "FIRST", FirstName = "One", LastName = "Patient" },
            new EzDentLaunchOptions
            {
                CustomBinDirectory = _binDir,
                CleanupLinkageXmlAfterLaunch = true,
                CleanupMinimumDelayMs = 250,
                CleanupTimeoutMs = 1000
            });

        await Task.Delay(50);

        await client.OpenPatientAsync(
            new EzDentPatient { ChartNumber = "SECOND", FirstName = "Two", LastName = "Patient" },
            new EzDentLaunchOptions
            {
                CustomBinDirectory = _binDir,
                CleanupLinkageXmlAfterLaunch = false
            });

        // Wait past the first launch's 250 ms minimum delay; its cancelled cleanup must NOT clear SECOND.
        await Task.Delay(400);
        var linkageContent = await File.ReadAllTextAsync(Path.Combine(_binDir, "linkage.xml"));
        Assert.Contains("ChartNumber=\"SECOND\"", linkageContent);
    }

    [Fact]
    public async Task ClearLinkageXml_OverwritesFileWithoutDeletingIt()
    {
        var loaderPath = Path.Combine(_binDir, EzDentInstallationLocator.StandardLoaderExe);
        await File.WriteAllTextAsync(loaderPath, "stub");

        var linkagePath = Path.Combine(_binDir, "linkage.xml");
        await File.WriteAllTextAsync(linkagePath, "<LinkageParameter/>");

        var client = new EzDentClient(new FakeProcessRunner(new FakeProcessHandle(1, true)));
        var cleared = client.ClearLinkageXml(_binDir);

        Assert.True(cleared);
        Assert.True(File.Exists(linkagePath));
        Assert.Equal(string.Empty, await File.ReadAllTextAsync(linkagePath));
    }

    [Fact]
    public async Task OpenPatientAsync_WithReadOnlyLinkageFile_ReturnsNoWriteAccessErrorCode()
    {
        var loaderPath = Path.Combine(_binDir, EzDentInstallationLocator.StandardLoaderExe);
        await File.WriteAllTextAsync(loaderPath, "stub");

        var linkagePath = Path.Combine(_binDir, "linkage.xml");
        await File.WriteAllTextAsync(linkagePath, "locked");
        File.SetAttributes(linkagePath, FileAttributes.ReadOnly);

        try
        {
            var runner = new FakeProcessRunner(new FakeProcessHandle(1, true));
            var client = new EzDentClient(runner);

            var result = await client.OpenPatientAsync(
                new EzDentPatient
                {
                    ChartNumber = "1005",
                    FirstName = "Asha",
                    LastName = "Kulkarni"
                },
                new EzDentLaunchOptions
                {
                    CustomBinDirectory = _binDir
                });

            Assert.False(result.Success);
            Assert.Equal(EzDentLaunchErrorCode.NoWriteAccess, result.ErrorCode);
            Assert.Null(runner.LastStartInfo);
        }
        finally
        {
            File.SetAttributes(linkagePath, FileAttributes.Normal);
        }
    }

    [Fact]
    public async Task OpenPatientAsync_WhenLoaderFailsToStart_ReturnsLoaderStartFailedAndEmptiesXml()
    {
        var loaderPath = Path.Combine(_binDir, EzDentInstallationLocator.StandardLoaderExe);
        await File.WriteAllTextAsync(loaderPath, "stub");

        var runner = new ThrowingProcessRunner(new InvalidOperationException("Simulated start error"));
        var client = new EzDentClient(runner);

        var result = await client.OpenPatientAsync(
            new EzDentPatient
            {
                ChartNumber = "1006",
                FirstName = "Test",
                LastName = "User"
            },
            new EzDentLaunchOptions
            {
                CustomBinDirectory = _binDir
            });

        Assert.False(result.Success);
        Assert.Equal(EzDentLaunchErrorCode.LoaderStartFailed, result.ErrorCode);
        var linkagePath = Path.Combine(_binDir, "linkage.xml");
        Assert.True(File.Exists(linkagePath));
        Assert.Equal(string.Empty, await File.ReadAllTextAsync(linkagePath));
    }

    [Fact]
    public async Task OpenPatientAsync_WhenNotInstalled_ReturnsEzDentNotInstalledErrorCode()
    {
        var emptyBin = Path.Combine(_tempDir, "EmptyBin");
        Directory.CreateDirectory(emptyBin);

        var client = new EzDentClient(new FakeProcessRunner(new FakeProcessHandle(1, true)));
        var result = await client.OpenPatientAsync(
            new EzDentPatient
            {
                ChartNumber = "1007",
                FirstName = "Test",
                LastName = "User"
            },
            new EzDentLaunchOptions
            {
                CustomBinDirectory = emptyBin
            });

        Assert.False(result.Success);
        Assert.Equal(EzDentLaunchErrorCode.EzDentNotInstalled, result.ErrorCode);
    }

    [Fact]
    public async Task OpenPatientAsync_SerializesConcurrentClicksSoFilesDoNotOverwriteEachOther()
    {
        var loaderPath = Path.Combine(_binDir, EzDentInstallationLocator.StandardLoaderExe);
        await File.WriteAllTextAsync(loaderPath, "stub");

        var observedCharts = new List<string>();
        var runner = new InspectingProcessRunner(Path.Combine(_binDir, "linkage.xml"), observedCharts);
        var client = new EzDentClient(runner);

        var task1 = client.OpenPatientAsync(
            new EzDentPatient { ChartNumber = "C-1", FirstName = "One", LastName = "Patient" },
            new EzDentLaunchOptions { CustomBinDirectory = _binDir, CleanupLinkageXmlAfterLaunch = false });

        var task2 = client.OpenPatientAsync(
            new EzDentPatient { ChartNumber = "C-2", FirstName = "Two", LastName = "Patient" },
            new EzDentLaunchOptions { CustomBinDirectory = _binDir, CleanupLinkageXmlAfterLaunch = false });

        var results = await Task.WhenAll(task1, task2);

        Assert.All(results, r => Assert.True(r.Success));
        Assert.Equal(2, observedCharts.Count);
        Assert.Contains("ChartNumber=\"C-1\"", observedCharts[0]);
        Assert.Contains("ChartNumber=\"C-2\"", observedCharts[1]);
    }

    [Fact]
    public async Task OpenPatientAsync_MissingChartNumber_ReturnsValidationFailed()
    {
        var runner = new FakeProcessRunner(new FakeProcessHandle(1, true));
        var client = new EzDentClient(runner);

        var result = await client.OpenPatientAsync(new EzDentPatient { FirstName = "NoChart" });

        Assert.False(result.Success);
        Assert.Equal(EzDentLaunchErrorCode.ValidationFailed, result.ErrorCode);
        Assert.Null(runner.LastStartInfo);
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

    private sealed class FakeProcessHandle : IProcessHandle
    {
        private readonly bool _hasExited;

        public FakeProcessHandle(int pid, bool hasExited)
        {
            ProcessId = pid;
            _hasExited = hasExited;
        }

        public int? ProcessId { get; }
        public bool HasExited => _hasExited;

        public Task<bool> WaitForExitAsync(int timeoutMs, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(_hasExited);
        }

        public void Dispose() { }
    }

    private sealed class FakeProcessRunner : IProcessRunner
    {
        private readonly IProcessHandle _handle;

        public FakeProcessRunner(IProcessHandle handle) => _handle = handle;

        public ProcessStartInfo? LastStartInfo { get; private set; }

        public IProcessHandle? Start(ProcessStartInfo startInfo)
        {
            LastStartInfo = startInfo;
            return _handle;
        }
    }

    private sealed class ThrowingProcessRunner : IProcessRunner
    {
        private readonly Exception _ex;

        public ThrowingProcessRunner(Exception ex) => _ex = ex;

        public IProcessHandle? Start(ProcessStartInfo startInfo) => throw _ex;
    }

    private sealed class InspectingProcessRunner : IProcessRunner
    {
        private readonly string _linkageXmlPath;
        private readonly List<string> _observed;

        public InspectingProcessRunner(string linkageXmlPath, List<string> observed)
        {
            _linkageXmlPath = linkageXmlPath;
            _observed = observed;
        }

        public IProcessHandle? Start(ProcessStartInfo startInfo)
        {
            _observed.Add(File.ReadAllText(_linkageXmlPath));
            return new FakeProcessHandle(200 + _observed.Count, hasExited: true);
        }
    }
}
