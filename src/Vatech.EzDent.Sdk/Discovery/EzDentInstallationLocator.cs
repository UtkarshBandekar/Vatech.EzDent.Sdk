using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Vatech.EzDent.Sdk.Models;

namespace Vatech.EzDent.Sdk.Discovery
{
    /// <summary>
    /// Discovers local Vatech EzDent-i installations via Windows Registry (<c>Ewoosoft\E2</c>)
    /// and well-known installation directories (including regional variants such as <c>EzDent-i for India</c>).
    /// </summary>
    public static class EzDentInstallationLocator
    {
        private const string E2RegistryPath = @"SOFTWARE\Ewoosoft\E2";
        private const string E2ExportRegistryPath = @"Software\Ewoosoft\E2_Export";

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
        public static EzDentInstallation Discover(string? customBinOrRootDirectory = null)
        {
            var installation = new EzDentInstallation();

            if (!string.IsNullOrWhiteSpace(customBinOrRootDirectory))
            {
                PopulateFromPath(installation, customBinOrRootDirectory!);
            }

#if NET5_0_OR_GREATER
            if (OperatingSystem.IsWindows())
#else
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
#endif
            {
                TryPopulateFromRegistry(installation);

                if (string.IsNullOrWhiteSpace(installation.BinDirectory))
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

#if NET5_0_OR_GREATER
        [System.Runtime.Versioning.SupportedOSPlatform("windows")]
#endif
        private static void TryPopulateFromRegistry(EzDentInstallation installation)
        {
            try
            {
                foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
                {
                    using (var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                    using (var e2Key = baseKey.OpenSubKey(E2RegistryPath))
                    {
                        if (e2Key == null)
                        {
                            continue;
                        }

                        var installedDir = e2Key.GetValue("InstalledDirectory") as string;
                        if (string.IsNullOrWhiteSpace(installation.BinDirectory) && !string.IsNullOrWhiteSpace(installedDir))
                        {
                            PopulateFromPath(installation, installedDir!);
                        }

                        if (installation.Version == null)
                        {
                            installation.Version = TryReadVersion(e2Key);
                        }

                        if (!string.IsNullOrWhiteSpace(installation.BinDirectory) && installation.Version != null)
                        {
                            break;
                        }
                    }
                }

                if (string.IsNullOrWhiteSpace(installation.ExportDirectory))
                {
                    using (var exportKey = Registry.CurrentUser.OpenSubKey(E2ExportRegistryPath))
                    {
                        var exportPath = exportKey?.GetValue("ExportPath") as string;
                        if (!string.IsNullOrWhiteSpace(exportPath))
                        {
                            installation.ExportDirectory = NormalizePath(exportPath!);
                        }
                    }
                }
            }
            catch
            {
                // Registry access may be restricted in hardened environments; fall back to filesystem discovery.
            }
        }

#if NET5_0_OR_GREATER
        [System.Runtime.Versioning.SupportedOSPlatform("windows")]
#endif
        private static Version? TryReadVersion(RegistryKey key)
        {
            if (TryReadInt(key.GetValue("Major Version"), out var major) &&
                TryReadInt(key.GetValue("Minor Version"), out var minor))
            {
                TryReadInt(key.GetValue("Build Version"), out var build);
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

        private static string NormalizePath(string rawPath)
        {
            return rawPath.Trim().Replace('/', Path.DirectorySeparatorChar).TrimEnd(Path.DirectorySeparatorChar);
        }
    }
}
