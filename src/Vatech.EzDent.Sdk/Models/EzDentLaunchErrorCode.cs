namespace Vatech.EzDent.Sdk.Models
{
    /// <summary>
    /// Categorized error codes returned by <see cref="EzDentLaunchResult.ErrorCode"/>
    /// so Practice Management Systems can show actionable UI guidance.
    /// </summary>
    public enum EzDentLaunchErrorCode
    {
        /// <summary>
        /// No error; launch succeeded.
        /// </summary>
        None = 0,

        /// <summary>
        /// Required patient demographic fields (such as ChartNumber or Name) are missing.
        /// </summary>
        ValidationFailed = 1,

        /// <summary>
        /// EzDent-i installation or loader executable could not be found on this PC.
        /// </summary>
        EzDentNotInstalled = 2,

        /// <summary>
        /// Write permission was denied when creating or updating <c>linkage.xml</c> in the <c>Bin</c> folder.
        /// Run <c>GrantBinFolderAccess()</c> (or <c>--grant-access</c>) once as Administrator.
        /// </summary>
        NoWriteAccess = 3,

        /// <summary>
        /// The EzDent-i loader executable was found, but starting the process failed.
        /// </summary>
        LoaderStartFailed = 4,

        /// <summary>
        /// Waiting for another launch or for the loader to finish reading timed out.
        /// </summary>
        Timeout = 5,

        /// <summary>
        /// Operation was cancelled via <see cref="System.Threading.CancellationToken"/>.
        /// </summary>
        Cancelled = 6,

        /// <summary>
        /// An unexpected error occurred.
        /// </summary>
        UnexpectedError = 99
    }
}
