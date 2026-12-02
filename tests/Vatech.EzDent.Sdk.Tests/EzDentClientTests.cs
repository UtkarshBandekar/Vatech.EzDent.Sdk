using System;
using System.Diagnostics;
using System.IO;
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
    public async Task OpenPatientAsync_WritesLinkageXmlAndInvokesStandardLoader()
    {
        var loaderPath = Path.Combine(_binDir, EzDentInstallationLocator.StandardLoaderExe);
        await File.WriteAllTextAsync(loaderPath, "stub");

        var runner = new FakeProcessRunner(12345);
        var client = new EzDentClient(runner);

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
                CleanupLinkageXmlAfterLaunch = false
            });

        Assert.True(result.Success);
        Assert.Equal(12345, result.ProcessId);
        Assert.Equal(loaderPath, result.LoaderPath);
        Assert.NotNull(runner.LastStartInfo);
        Assert.Equal(loaderPath, runner.LastStartInfo!.FileName);
        Assert.Equal(_binDir, runner.LastStartInfo.WorkingDirectory);

        var expectedXmlPath = Path.Combine(_binDir, "linkage.xml");
        Assert.True(File.Exists(expectedXmlPath));
        var xml = await File.ReadAllTextAsync(expectedXmlPath);
        Assert.Contains("ChartNumber=\"1001\"", xml);
        Assert.Contains("21/07/1990", xml);
    }

    [Fact]
    public async Task OpenPatientAsync_WithAdminLoaderOption_SelectsReqAdminExecutable()
    {
        await File.WriteAllTextAsync(Path.Combine(_binDir, EzDentInstallationLocator.StandardLoaderExe), "stub");
        var adminLoader = Path.Combine(_binDir, EzDentInstallationLocator.AdminLoaderExe);
        await File.WriteAllTextAsync(adminLoader, "stub");

        var runner = new FakeProcessRunner(99);
        var client = new EzDentClient(runner);

        var result = await client.OpenPatientAsync(
            new EzDentPatient
            {
                ChartNumber = "1002",
                FirstName = "Rohan",
                LastName = "Patel"
            },
            new EzDentLaunchOptions
            {
                CustomBinDirectory = _binDir,
                LoaderKind = EzDentLoaderKind.AdminLoader,
                RunAsAdministrator = true
            });

        Assert.True(result.Success);
        Assert.Equal(adminLoader, result.LoaderPath);
        Assert.Equal("runas", runner.LastStartInfo?.Verb);
        Assert.True(runner.LastStartInfo?.UseShellExecute);
    }

    [Fact]
    public async Task OpenPatientAsync_MissingChartNumber_ReturnsValidationError()
    {
        var runner = new FakeProcessRunner(1);
        var client = new EzDentClient(runner);

        var result = await client.OpenPatientAsync(new EzDentPatient
        {
            FirstName = "NoChart"
        });

        Assert.False(result.Success);
        Assert.Contains("ChartNumber", result.ErrorMessage);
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
            // Ignore cleanup errors in temp directory.
        }
    }

    private sealed class FakeProcessRunner : IProcessRunner
    {
        private readonly int _pid;

        public FakeProcessRunner(int pid) => _pid = pid;

        public ProcessStartInfo? LastStartInfo { get; private set; }

        public int? Start(ProcessStartInfo startInfo)
        {
            LastStartInfo = startInfo;
            return _pid;
        }
    }
}
