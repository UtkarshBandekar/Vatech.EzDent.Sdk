namespace Vatech.EzDent.Sdk.Models
{
    /// <summary>
    /// Represents patient gender values recognized by the Vatech EzDent-i linkage bridge.
    /// </summary>
    public enum EzDentGender
    {
        /// <summary>
        /// Gender is unspecified or unknown.
        /// </summary>
        Unknown = 0,

        /// <summary>
        /// Male patient.
        /// </summary>
        Male = 1,

        /// <summary>
        /// Female patient.
        /// </summary>
        Female = 2,

        /// <summary>
        /// Other gender designation.
        /// </summary>
        Other = 3
    }
}
