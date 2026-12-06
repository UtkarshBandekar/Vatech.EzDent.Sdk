using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Vatech.EzDent.Sdk.Models;
using Vatech.EzDent.Sdk.Security;

namespace Vatech.EzDent.Sdk.Services
{
    /// <summary>
    /// Represents a record of a patient recently opened via <see cref="IEzDentClient.OpenPatientAsync"/>.
    /// </summary>
    public sealed class RecentOpenedPatient
    {
        /// <summary>
        /// Initializes a new instance of <see cref="RecentOpenedPatient"/>.
        /// </summary>
        public RecentOpenedPatient(EzDentPatient patient, DateTimeOffset openedAtUtc)
        {
            Patient = patient;
            OpenedAtUtc = openedAtUtc;
        }

        /// <summary>
        /// Patient details sent to EzDent-i.
        /// </summary>
        public EzDentPatient Patient { get; }

        /// <summary>
        /// UTC timestamp when the patient was opened.
        /// </summary>
        public DateTimeOffset OpenedAtUtc { get; }
    }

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
        /// Grants <c>Users</c> Modify permission on the EzDent-i <c>Bin</c> folder once (requires Administrator)
        /// so subsequent <see cref="OpenPatientAsync"/> calls succeed without any UAC prompt.
        /// </summary>
        GrantBinFolderAccessResult GrantBinFolderAccess(string? customBinOrRootDirectory = null);

        /// <summary>
        /// Builds the <c>linkage.xml</c> string for the specified patient without writing to disk or launching EzDent-i.
        /// </summary>
        string BuildLinkageXml(EzDentPatient patient, EzDentLaunchOptions? options = null);

        /// <summary>
        /// Serializes concurrent launches, writes <c>linkage.xml</c> into the EzDent-i <c>Bin</c> folder,
        /// launches the appropriate loader, and cleans up <c>linkage.xml</c> once consumed.
        /// </summary>
        Task<EzDentLaunchResult> OpenPatientAsync(
            EzDentPatient patient,
            EzDentLaunchOptions? options = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Removes <c>linkage.xml</c> from the EzDent-i <c>Bin</c> folder if present.
        /// </summary>
        bool DeleteLinkageXml(string? customBinOrRootDirectory = null);

        /// <summary>
        /// Returns patients recently opened through this client within the specified time window, newest first.
        /// </summary>
        IReadOnlyList<RecentOpenedPatient> GetRecentOpenedPatients(TimeSpan withinWindow);
    }
}
