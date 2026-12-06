namespace Vatech.EzDent.Sdk.Models
{
    /// <summary>
    /// Result returned after attempting to open a patient in Vatech EzDent-i.
    /// </summary>
    public sealed class EzDentLaunchResult
    {
        /// <summary>
        /// Whether <c>linkage.xml</c> was written and the loader process launched successfully.
        /// </summary>
        public bool Success { get; set; }

        /// <summary>
        /// Categorized error code when <see cref="Success"/> is <c>false</c>.
        /// </summary>
        public EzDentLaunchErrorCode ErrorCode { get; set; } = EzDentLaunchErrorCode.None;

        /// <summary>
        /// Full path to the loader executable that was invoked.
        /// </summary>
        public string? LoaderPath { get; set; }

        /// <summary>
        /// Full path to the generated <c>linkage.xml</c> file.
        /// </summary>
        public string? LinkageXmlPath { get; set; }

        /// <summary>
        /// Launched process ID, if available.
        /// </summary>
        public int? ProcessId { get; set; }

        /// <summary>
        /// Raw XML written to <c>linkage.xml</c>.
        /// </summary>
        public string? GeneratedXml { get; set; }

        /// <summary>
        /// Human-readable error message when <see cref="Success"/> is <c>false</c>.
        /// </summary>
        public string? ErrorMessage { get; set; }
    }
}
