using System;

namespace Vatech.EzDent.Sdk.Models
{
    /// <summary>
    /// Describes a discovered local Vatech EzDent-i installation.
    /// </summary>
    public sealed class EzDentInstallation
    {
        /// <summary>
        /// Root installation directory (e.g., <c>C:\Program Files (x86)\VATECH\EzDent-i for India</c>).
        /// </summary>
        public string RootDirectory { get; set; } = string.Empty;

        /// <summary>
        /// Binary directory where executables and <c>linkage.xml</c> reside (e.g., <c>...\Bin</c>).
        /// </summary>
        public string BinDirectory { get; set; } = string.Empty;

        /// <summary>
        /// Detected version from the Windows Registry (<c>HKLM\SOFTWARE\Ewoosoft\E2</c>), if available.
        /// </summary>
        public Version? Version { get; set; }

        /// <summary>
        /// Path to <c>VTE2Loader32.exe</c>, if present.
        /// </summary>
        public string? StandardLoaderPath { get; set; }

        /// <summary>
        /// Path to <c>VTE2Loader_ReqAdmin32.exe</c>, if present.
        /// </summary>
        public string? AdminLoaderPath { get; set; }

        /// <summary>
        /// Path to <c>VTEzDent-iLoader32.exe</c> (legacy v2.x), if present.
        /// </summary>
        public string? LegacyLoaderPath { get; set; }

        /// <summary>
        /// Path to <c>VTEzBridge32.exe</c>, if present.
        /// </summary>
        public string? BridgeExecutablePath { get; set; }

        /// <summary>
        /// Path to <c>VTE232.exe</c>, if present.
        /// </summary>
        public string? MainExecutablePath { get; set; }

        /// <summary>
        /// Configured image export folder from <c>HKCU\Software\Ewoosoft\E2_Export\ExportPath</c> (e.g., <c>C:\xray</c>).
        /// </summary>
        public string? ExportDirectory { get; set; }

        /// <summary>
        /// Optional EzDent-i cache images directory (e.g., <c>...\EzDent-i for India\Cache\Images</c>) containing companion <c>.dcm</c> files.
        /// </summary>
        public string? CacheImagesDirectory { get; set; }

        /// <summary>
        /// Optional Vatech File Manager data root (e.g., <c>...\Common\FM\FMData\Files</c>) from <c>SOFTWARE\Ewoosoft\Common\FM</c>.
        /// </summary>
        public string? FmDataFilesDirectory { get; set; }

        /// <summary>
        /// Returns the best available default loader path for this installation.
        /// </summary>
        public string? PreferredLoaderPath =>
            StandardLoaderPath
            ?? AdminLoaderPath
            ?? LegacyLoaderPath
            ?? BridgeExecutablePath
            ?? MainExecutablePath;

        /// <summary>
        /// Indicates whether a usable EzDent-i installation and loader executable were found.
        /// </summary>
        public bool IsInstalled => !string.IsNullOrWhiteSpace(BinDirectory) && !string.IsNullOrWhiteSpace(PreferredLoaderPath);
    }
}
