using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Vatech.EzDent.Sdk.Abstractions;
using Vatech.EzDent.Sdk.Models;

namespace Vatech.EzDent.Sdk.Discovery
{
    /// <summary>
    /// Discovers local Vatech EzDent-i installations via Windows Registry (<c>Ewoosoft\E2</c>)
    /// and well-known installation directories (including regional variants such as <c>EzDent-i for India</c>).
    /// </summary>
    public static class EzDentInstallationLocator
    {
        /// <summary>
        /// Registry subkey under HKLM (both 32-bit and 64-bit views) for EzDent-i.
        /// </summary>
        public const string E2RegistryPath = @"SOFTWARE\Ewoosoft\E2";

        /// <summary>
        /// Registry subkey under HKLM for Vatech Common File Manager (<c>FMData</c>).
        /// </summary>
        public const string FmRegistryPath = @"SOFTWARE\Ewoosoft\Common\FM";

        /// <summary>
        /// Registry subkey under HKCU storing the configured export path.
        /// </summary>
        public const string E2ExportRegistryPath = @"Software\Ewoosoft\E2_Export";

        /// <summary>
        /// Standard loader executable for EzDent-i v3.0.0 and newer.
        /// </summary>
        public const string StandardLoaderExe = "VTE2Loader32.exe";

        /// <summary>
        /// Elevated loader executable included with EzDent-i v3.x installations.
        /// </summary>
        public const string AdminLoaderExe = "VTE2Loader_ReqAdmin32.exe";

        /// <summary>
        /// Legacy loader executable for EzDent-i v2.3.6 and older.
        /// </summary>
        public const string LegacyLoaderExe = "VTEzDent-iLoader32.exe";

        /// <summary>
        /// Vatech PMS bridge executable.
        /// </summary>
        public const string BridgeExe = "VTEzBridge32.exe";

        /// <summary>
        /// Main EzDent-i application executable.
        /// </summary>
        public const string MainExe = "VTE232.exe";

        private static readonly string[] KnownFolderNames =
        {
            "EzDent-i",
            "EzDent-i for India",
            "EzDent-i Global"
        };

        /// <summary>
        /// Attempts to locate the EzDent-i installation on the local Windows workstation.
        /// </summary>
        /// <param name="customBinOrRootDirectory">Optional explicit root or <c>Bin</c> directory override.</param>
        /// <param name="registryReader">Optional registry reader abstraction (primarily for testing).</param>
        public static EzDentInstallation Discover(string? customBinOrRootDirectory = null, IRegistryReader? registryReader = null)
        {
            var installation = new EzDentInstallation();
            var isExplicitOverride = !string.IsNullOrWhiteSpace(customBinOrRootDirectory);

            if (isExplicitOverride)
            {
                PopulateFromPath(installation, customBinOrRootDirectory!);
            }

#if NET5_0_OR_GREATER
            bool isWindows = OperatingSystem.IsWindows();
#else
            bool isWindows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
#endif
            if (registryReader != null || isWindows)
            {
                TryPopulateFromRegistry(installation, registryReader ?? new WindowsRegistryReader(), allowOverwritePaths: !isExplicitOverride);

                if (string.IsNullOrWhiteSpace(installation.BinDirectory) && !isExplicitOverride && isWindows)
                {
                    foreach (var candidateRoot in GetCandidateInstallRoots())
                    {
                        if (Directory.Exists(candidateRoot))
                        {
                            PopulateFromPath(installation, candidateRoot);
                            if (installation.IsInstalled)
                            {
                                break;
                            }
                        }
                    }
                }
            }

            return installation;
        }

        /// <summary>
        /// Normalizes forward-slash Windows paths (such as <c>C:/xray</c> stored in <c>E2_Export\ExportPath</c>)
        /// to platform directory separators without a trailing separator.
        /// </summary>
        public static string NormalizePath(string rawPath)
        {
            if (string.IsNullOrWhiteSpace(rawPath))
            {
                return string.Empty;
            }

            var normalized = rawPath.Trim().Replace('/', Path.DirectorySeparatorChar);
            var root = Path.GetPathRoot(normalized);
            if (!string.IsNullOrEmpty(root) && string.Equals(normalized, root, StringComparison.OrdinalIgnoreCase))
            {
                return normalized;
            }

            return normalized.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        private static void TryPopulateFromRegistry(EzDentInstallation installation, IRegistryReader registryReader, bool allowOverwritePaths)
        {
#pragma warning disable CA1416 // WindowsRegistryReader checks OperatingSystem.IsWindows(); enum values are safe for injected test doubles.
            try
            {
                foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
                {
                    var e2Values = registryReader.ReadSubKeyValues(RegistryHive.LocalMachine, view, E2RegistryPath);
                    if (e2Values != null)
                    {
                        if (allowOverwritePaths &&
                            string.IsNullOrWhiteSpace(installation.BinDirectory) &&
                            e2Values.TryGetValue("InstalledDirectory", out var rawDir) &&
                            rawDir is string installedDir &&
                            !string.IsNullOrWhiteSpace(installedDir))
                        {
                            PopulateFromPath(installation, installedDir);
                        }

                        if (installation.Version == null)
                        {
                            installation.Version = TryReadVersion(e2Values);
                        }
                    }

                    if (string.IsNullOrWhiteSpace(installation.FmDataFilesDirectory))
                    {
                        var fmValues = registryReader.ReadSubKeyValues(RegistryHive.LocalMachine, view, FmRegistryPath);
                        if (fmValues != null &&
                            fmValues.TryGetValue("InstalledDirectory", out var rawFmDir) &&
                            rawFmDir is string fmDir &&
                            !string.IsNullOrWhiteSpace(fmDir))
                        {
                            var normalizedFm = NormalizePath(fmDir);
                            var fmFiles = Path.Combine(normalizedFm, "FMData", "Files");
                            if (Directory.Exists(fmFiles))
                            {
                                installation.FmDataFilesDirectory = fmFiles;
                            }
                        }
                    }

                    if (!string.IsNullOrWhiteSpace(installation.BinDirectory) &&
                        installation.Version != null &&
                        !string.IsNullOrWhiteSpace(installation.FmDataFilesDirectory))
                    {
                        break;
                    }
                }

                if (string.IsNullOrWhiteSpace(installation.ExportDirectory))
                {
                    var exportValues = registryReader.ReadSubKeyValues(RegistryHive.CurrentUser, RegistryView.Default, E2ExportRegistryPath);
                    if (exportValues != null &&
                        exportValues.TryGetValue("ExportPath", out var rawExport) &&
                        rawExport is string exportPath &&
                        !string.IsNullOrWhiteSpace(exportPath))
                    {
                        installation.ExportDirectory = NormalizePath(exportPath);
                    }
                }
            }
            catch
            {
                // Registry access may be restricted; fall back to filesystem discovery.
            }
#pragma warning restore CA1416
        }

        private static Version? TryReadVersion(IReadOnlyDictionary<string, object?> values)
        {
            values.TryGetValue("Major Version", out var majorObj);
            values.TryGetValue("Minor Version", out var minorObj);
            values.TryGetValue("Build Version", out var buildObj);

            if (TryReadInt(majorObj, out var major) && TryReadInt(minorObj, out var minor))
            {
                TryReadInt(buildObj, out var build);
                return new Version(major, minor, build);
            }

            return null;
        }

        private static bool TryReadInt(object? raw, out int value)
        {
            value = 0;
            if (raw == null)
            {
                return false;
            }

            if (raw is int i)
            {
                value = i;
                return true;
            }

            return int.TryParse(raw.ToString(), out value);
        }

        private static void PopulateFromPath(EzDentInstallation installation, string path)
        {
            var normalized = NormalizePath(path);
            var binCandidate = Directory.Exists(Path.Combine(normalized, "Bin"))
                ? Path.Combine(normalized, "Bin")
                : normalized;

            var rootCandidate = string.Equals(Path.GetFileName(binCandidate), "Bin", StringComparison.OrdinalIgnoreCase)
                ? Directory.GetParent(binCandidate)?.FullName ?? normalized
                : normalized;

            installation.RootDirectory = rootCandidate;
            installation.BinDirectory = binCandidate;
            installation.StandardLoaderPath = ExistingFileOrNull(binCandidate, StandardLoaderExe);
            installation.AdminLoaderPath = ExistingFileOrNull(binCandidate, AdminLoaderExe);
            installation.LegacyLoaderPath = ExistingFileOrNull(binCandidate, LegacyLoaderExe);
            installation.BridgeExecutablePath = ExistingFileOrNull(binCandidate, BridgeExe);
            installation.MainExecutablePath = ExistingFileOrNull(binCandidate, MainExe);

            var cacheImages = Path.Combine(rootCandidate, "Cache", "Images");
            if (Directory.Exists(cacheImages))
            {
                installation.CacheImagesDirectory = cacheImages;
            }
        }

        private static IEnumerable<string> GetCandidateInstallRoots()
        {
            var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

            foreach (var baseDir in new[] { programFilesX86, programFiles })
            {
                if (string.IsNullOrWhiteSpace(baseDir))
                {
                    continue;
                }

                var vatechDir = Path.Combine(baseDir, "VATECH");
                foreach (var folder in KnownFolderNames)
                {
                    yield return Path.Combine(vatechDir, folder);
                }

                if (Directory.Exists(vatechDir))
                {
                    string[] subDirs;
                    try
                    {
                        subDirs = Directory.GetDirectories(vatechDir, "EzDent*");
                    }
                    catch
                    {
                        subDirs = Array.Empty<string>();
                    }

                    foreach (var dir in subDirs)
                    {
                        yield return dir;
                    }
                }
            }
        }

        private static string? ExistingFileOrNull(string directory, string fileName)
        {
            var fullPath = Path.Combine(directory, fileName);
            return File.Exists(fullPath) ? fullPath : null;
        }
    }
}
