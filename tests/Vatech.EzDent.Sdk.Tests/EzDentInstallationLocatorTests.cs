using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Versioning;
using Microsoft.Win32;
using Vatech.EzDent.Sdk.Abstractions;
using Vatech.EzDent.Sdk.Discovery;
using Xunit;

namespace Vatech.EzDent.Sdk.Tests;

[SupportedOSPlatform("windows")]
public sealed class EzDentInstallationLocatorTests : IDisposable
{
    private readonly string _tempRoot;

    public EzDentInstallationLocatorTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "VatechLocatorTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempRoot);
    }

    [Theory]
    [InlineData(RegistryView.Registry32)]
    [InlineData(RegistryView.Registry64)]
    public void Discover_ReadsIndiaEditionFromBothRegistryViewsAndNormalizesForwardSlashExportPath(RegistryView expectedView)
    {
        var indiaRoot = Path.Combine(_tempRoot, "EzDent-i for India");
        var binDir = Path.Combine(indiaRoot, "Bin");
        var cacheImagesDir = Path.Combine(indiaRoot, "Cache", "Images");
        Directory.CreateDirectory(binDir);
        Directory.CreateDirectory(cacheImagesDir);

        var loaderPath = Path.Combine(binDir, EzDentInstallationLocator.StandardLoaderExe);
        File.WriteAllText(loaderPath, "stub");

        var registry = new FakeRegistryReader();
        registry.Add(RegistryHive.LocalMachine, expectedView, EzDentInstallationLocator.E2RegistryPath, new Dictionary<string, object?>
        {
            ["InstalledDirectory"] = indiaRoot,
            ["Major Version"] = 3,
            ["Minor Version"] = 1,
            ["Build Version"] = 5
        });
        registry.Add(RegistryHive.CurrentUser, RegistryView.Default, EzDentInstallationLocator.E2ExportRegistryPath, new Dictionary<string, object?>
        {
            ["ExportPath"] = "C:/xray/"
        });

        var install = EzDentInstallationLocator.Discover(registryReader: registry);

        Assert.True(install.IsInstalled);
        Assert.Equal(indiaRoot, install.RootDirectory);
        Assert.Equal(binDir, install.BinDirectory);
        Assert.Equal(loaderPath, install.StandardLoaderPath);
        Assert.Equal(cacheImagesDir, install.CacheImagesDirectory);
        Assert.Equal(new Version(3, 1, 5), install.Version);
        Assert.Equal(@"C:\xray", install.ExportDirectory);
    }

    [Fact]
    public void NormalizePath_ConvertsForwardSlashesAndTrimsTrailingSlash()
    {
        Assert.Equal(@"C:\xray", EzDentInstallationLocator.NormalizePath("C:/xray"));
        Assert.Equal(@"C:\xray", EzDentInstallationLocator.NormalizePath(" C:/xray/ "));
        Assert.Equal(@"C:\", EzDentInstallationLocator.NormalizePath("C:/"));
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempRoot))
            {
                Directory.Delete(_tempRoot, recursive: true);
            }
        }
        catch
        {
            // Ignore temp cleanup errors.
        }
    }

    private sealed class FakeRegistryReader : IRegistryReader
    {
        private readonly Dictionary<(RegistryHive Hive, RegistryView View, string Path), IReadOnlyDictionary<string, object?>> _entries = new();

        public void Add(RegistryHive hive, RegistryView view, string path, IReadOnlyDictionary<string, object?> values)
        {
            _entries[(hive, view, path.ToUpperInvariant())] = values;
        }

        public IReadOnlyDictionary<string, object?>? ReadSubKeyValues(RegistryHive hive, RegistryView view, string subKeyPath)
        {
            _entries.TryGetValue((hive, view, subKeyPath.ToUpperInvariant()), out var values);
            return values;
        }
    }
}
