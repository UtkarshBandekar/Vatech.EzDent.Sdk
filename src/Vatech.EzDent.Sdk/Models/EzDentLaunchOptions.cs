namespace Vatech.EzDent.Sdk.Models
{
    /// <summary>
    /// Options controlling <c>linkage.xml</c> generation and EzDent-i process launching.
    /// </summary>
    public sealed class EzDentLaunchOptions
    {
        /// <summary>
        /// Which loader executable to use. Defaults to <see cref="EzDentLoaderKind.Auto"/>.
        /// </summary>
        public EzDentLoaderKind LoaderKind { get; set; } = EzDentLoaderKind.Auto;

        /// <summary>
        /// Optional override for the EzDent-i <c>Bin</c> directory where <c>linkage.xml</c> will be written.
        /// </summary>
        public string? CustomBinDirectory { get; set; }

        /// <summary>
        /// Optional full path to the loader executable (used when <see cref="LoaderKind"/> is <see cref="EzDentLoaderKind.Custom"/>,
        /// or as an explicit override).
        /// </summary>
        public string? CustomLoaderPath { get; set; }

        /// <summary>
        /// Date format string for the <c>&lt;Birthday&gt;</c> element.
        /// Defaults to <c>dd/MM/yyyy</c>, matching standard Vatech EzDent-i linkage conventions.
        /// </summary>
        public string BirthdayFormat { get; set; } = "dd/MM/yyyy";

        /// <summary>
        /// Requests Windows UAC elevation (<c>Verb = "runas"</c>) when starting the loader process.
        /// Useful when EzDent-i or Acquisition Agent requires Administrator privileges on Windows 10/11.
        /// </summary>
        public bool RunAsAdministrator { get; set; }

        /// <summary>
        /// Optional extra command-line arguments passed to the loader process.
        /// </summary>
        public string? AdditionalArguments { get; set; }

        /// <summary>
        /// When <c>true</c>, deletes <c>linkage.xml</c> after <see cref="CleanupDelayMs"/> to avoid leaving PHI on disk.
        /// </summary>
        public bool CleanupLinkageXmlAfterLaunch { get; set; }

        /// <summary>
        /// Delay in milliseconds before removing <c>linkage.xml</c> when <see cref="CleanupLinkageXmlAfterLaunch"/> is enabled.
        /// Defaults to 5000 ms so EzDent-i has time to read the file on startup.
        /// </summary>
        public int CleanupDelayMs { get; set; } = 5000;
    }
}
