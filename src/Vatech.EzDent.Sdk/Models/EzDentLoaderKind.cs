namespace Vatech.EzDent.Sdk.Models
{
    /// <summary>
    /// Selects which Vatech loader executable to invoke when launching EzDent-i.
    /// </summary>
    public enum EzDentLoaderKind
    {
        /// <summary>
        /// Automatically picks <c>VTE2Loader32.exe</c> for v3.0.0+ (or <c>VTEzDent-iLoader32.exe</c> for legacy v2.3.6 and earlier).
        /// </summary>
        Auto = 0,

        /// <summary>
        /// Uses <c>VTE2Loader32.exe</c> (standard loader for EzDent-i v3.0.0+).
        /// </summary>
        StandardLoader = 1,

        /// <summary>
        /// Uses <c>VTE2Loader_ReqAdmin32.exe</c> (elevated UAC loader included in EzDent-i v3.x installations).
        /// </summary>
        AdminLoader = 2,

        /// <summary>
        /// Uses <c>VTEzDent-iLoader32.exe</c> (legacy loader for EzDent-i v2.3.6 and older).
        /// </summary>
        LegacyLoader = 3,

        /// <summary>
        /// Uses <c>VTEzBridge32.exe</c> when configured on the workstation.
        /// </summary>
        BridgeExecutable = 4,

        /// <summary>
        /// Uses a caller-supplied executable path via <see cref="EzDentLaunchOptions.CustomLoaderPath"/>.
        /// </summary>
        Custom = 5
    }
}
