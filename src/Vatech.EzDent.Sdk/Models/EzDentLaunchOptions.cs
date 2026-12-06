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
        /// Text encoding name used when writing <c>linkage.xml</c> (for example <c>utf-8</c> or <c>windows-1252</c>).
        /// Defaults to <c>utf-8</c>.
        /// </summary>
        public string XmlEncodingName { get; set; } = "utf-8";

        /// <summary>
        /// Requests Windows UAC elevation (<c>Verb = "runas"</c>) when starting the loader process.
        /// Prefer running <c>GrantLinkageFileAccess()</c> once as Administrator instead so daily launches need no prompt.
        /// </summary>
        public bool RunAsAdministrator { get; set; }

        /// <summary>
        /// Optional extra command-line arguments passed to the loader process.
        /// </summary>
        public string? AdditionalArguments { get; set; }

        /// <summary>
        /// When <c>true</c>, clears <c>linkage.xml</c> in the background once the loader exits (after at least
        /// <see cref="CleanupMinimumDelayMs"/>) or <see cref="CleanupTimeoutMs"/> elapses, without blocking <c>OpenPatientAsync</c>.
        /// Defaults to <c>true</c>.
        /// </summary>
        public bool CleanupLinkageXmlAfterLaunch { get; set; } = true;

        /// <summary>
        /// Minimum time in milliseconds to keep <c>linkage.xml</c> on disk after launch before clearing it,
        /// even if the loader executable exits immediately. Defaults to 3000 ms.
        /// </summary>
        public int CleanupMinimumDelayMs { get; set; } = 3000;

        /// <summary>
        /// Maximum time in milliseconds to wait for the loader process to exit before clearing <c>linkage.xml</c>.
        /// Defaults to 15000 ms.
        /// </summary>
        public int CleanupTimeoutMs { get; set; } = 15000;

        /// <summary>
        /// Content written to <c>linkage.xml</c> when clearing PHI (defaults to empty string; set to
        /// <c>&lt;LinkageParameter/&gt;</c> if a specific EzDent-i build complains on a zero-byte file).
        /// </summary>
        public string CleanupEmptyContent { get; set; } = string.Empty;

        /// <summary>
        /// Maximum time in milliseconds to wait for another concurrent launch to finish before failing with
        /// <see cref="EzDentLaunchErrorCode.Timeout"/>. Defaults to 15000 ms.
        /// </summary>
        public int LockTimeoutMs { get; set; } = 15000;
    }
}
