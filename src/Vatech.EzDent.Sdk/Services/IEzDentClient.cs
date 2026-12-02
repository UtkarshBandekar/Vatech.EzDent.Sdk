using System.Threading;
using System.Threading.Tasks;
using Vatech.EzDent.Sdk.Models;

namespace Vatech.EzDent.Sdk.Services
{
    /// <summary>
    /// High-level client for integrating a C# PMS with Vatech EzDent-i.
    /// </summary>
    public interface IEzDentClient
    {
        /// <summary>
        /// Discovers the local EzDent-i installation via Windows Registry and fallback paths.
        /// </summary>
        EzDentInstallation DiscoverInstallation(string? customBinOrRootDirectory = null);

        /// <summary>
        /// Builds the <c>linkage.xml</c> string for the specified patient without writing to disk or launching EzDent-i.
        /// </summary>
        string BuildLinkageXml(EzDentPatient patient, EzDentLaunchOptions? options = null);

        /// <summary>
        /// Writes <c>linkage.xml</c> into the EzDent-i <c>Bin</c> folder and launches the appropriate EzDent-i loader
        /// so the patient's imaging chart opens (or is created automatically).
        /// </summary>
        Task<EzDentLaunchResult> OpenPatientAsync(
            EzDentPatient patient,
            EzDentLaunchOptions? options = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Removes <c>linkage.xml</c> from the EzDent-i <c>Bin</c> folder if present (recommended on PMS shutdown for PHI hygiene).
        /// </summary>
        bool DeleteLinkageXml(string? customBinOrRootDirectory = null);
    }
}
