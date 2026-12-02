using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Vatech.EzDent.Sdk.Abstractions;
using Vatech.EzDent.Sdk.Discovery;
using Vatech.EzDent.Sdk.Models;
using Vatech.EzDent.Sdk.Xml;

namespace Vatech.EzDent.Sdk.Services
{
    /// <summary>
    /// Default implementation of <see cref="IEzDentClient"/> using the Vatech <c>linkage.xml</c> bridge.
    /// </summary>
    public sealed class EzDentClient : IEzDentClient
    {
        private readonly IProcessRunner _processRunner;

        /// <summary>
        /// Creates a new <see cref="EzDentClient"/> using the system process runner.
        /// </summary>
        public EzDentClient()
            : this(new SystemProcessRunner())
        {
        }

        /// <summary>
        /// Creates a new <see cref="EzDentClient"/> with a custom <see cref="IProcessRunner"/> (for testing).
        /// </summary>
        public EzDentClient(IProcessRunner processRunner)
        {
            _processRunner = processRunner ?? throw new ArgumentNullException(nameof(processRunner));
        }

        /// <inheritdoc />
        public EzDentInstallation DiscoverInstallation(string? customBinOrRootDirectory = null)
        {
            return EzDentInstallationLocator.Discover(customBinOrRootDirectory);
        }

        /// <inheritdoc />
        public string BuildLinkageXml(EzDentPatient patient, EzDentLaunchOptions? options = null)
        {
            if (patient == null)
            {
                throw new ArgumentNullException(nameof(patient));
            }

            var format = options?.BirthdayFormat ?? "dd/MM/yyyy";
            return LinkageXmlSerializer.Serialize(patient, format);
        }

        /// <inheritdoc />
        public async Task<EzDentLaunchResult> OpenPatientAsync(
            EzDentPatient patient,
            EzDentLaunchOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            if (patient == null)
            {
                throw new ArgumentNullException(nameof(patient));
            }

            options ??= new EzDentLaunchOptions();

            var errors = patient.Validate();
            if (errors.Count > 0)
            {
                return new EzDentLaunchResult
                {
                    Success = false,
                    ErrorMessage = string.Join(" ", errors)
                };
            }

            var installation = DiscoverInstallation(options.CustomBinDirectory);
            var loaderPath = ResolveLoaderPath(installation, options);
            var binDirectory = !string.IsNullOrWhiteSpace(options.CustomBinDirectory)
                ? installation.BinDirectory
                : (!string.IsNullOrWhiteSpace(loaderPath) ? Path.GetDirectoryName(loaderPath) : installation.BinDirectory);

            if (string.IsNullOrWhiteSpace(binDirectory) || string.IsNullOrWhiteSpace(loaderPath) || !File.Exists(loaderPath))
            {
                return new EzDentLaunchResult
                {
                    Success = false,
                    LoaderPath = loaderPath,
                    ErrorMessage = "EzDent-i installation or loader executable could not be found. " +
                                   "Verify EzDent-i is installed or set EzDentLaunchOptions.CustomBinDirectory / CustomLoaderPath."
                };
            }

            var xml = BuildLinkageXml(patient, options);
            var linkageXmlPath = Path.Combine(binDirectory, LinkageXmlSerializer.LinkageFileName);

            try
            {
                cancellationToken.ThrowIfCancellationRequested();

                var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
                File.WriteAllText(linkageXmlPath, xml, utf8NoBom);
            }
            catch (UnauthorizedAccessException ex)
            {
                return new EzDentLaunchResult
                {
                    Success = false,
                    LoaderPath = loaderPath,
                    LinkageXmlPath = linkageXmlPath,
                    GeneratedXml = xml,
                    ErrorMessage = $"Permission denied writing '{linkageXmlPath}'. " +
                                   "Grant Modify permission on the EzDent-i Bin folder or run the PMS/LocalBridge with elevated privileges. " +
                                   $"Details: {ex.Message}"
                };
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                return new EzDentLaunchResult
                {
                    Success = false,
                    LoaderPath = loaderPath,
                    LinkageXmlPath = linkageXmlPath,
                    GeneratedXml = xml,
                    ErrorMessage = $"Failed to write '{linkageXmlPath}': {ex.Message}"
                };
            }

            int? processId;
            try
            {
                cancellationToken.ThrowIfCancellationRequested();

                var startInfo = new ProcessStartInfo
                {
                    FileName = loaderPath,
                    WorkingDirectory = binDirectory,
                    UseShellExecute = options.RunAsAdministrator || !string.IsNullOrWhiteSpace(options.AdditionalArguments),
                    Arguments = options.AdditionalArguments ?? string.Empty
                };

                if (options.RunAsAdministrator)
                {
                    startInfo.UseShellExecute = true;
                    startInfo.Verb = "runas";
                }

                processId = _processRunner.Start(startInfo);
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                return new EzDentLaunchResult
                {
                    Success = false,
                    LoaderPath = loaderPath,
                    LinkageXmlPath = linkageXmlPath,
                    GeneratedXml = xml,
                    ErrorMessage = $"Failed to launch '{loaderPath}': {ex.Message}"
                };
            }

            if (options.CleanupLinkageXmlAfterLaunch)
            {
                var delay = options.CleanupDelayMs > 0 ? options.CleanupDelayMs : 5000;
                await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
                TryDeleteFile(linkageXmlPath);
            }

            return new EzDentLaunchResult
            {
                Success = true,
                LoaderPath = loaderPath,
                LinkageXmlPath = linkageXmlPath,
                ProcessId = processId,
                GeneratedXml = xml
            };
        }

        /// <inheritdoc />
        public bool DeleteLinkageXml(string? customBinOrRootDirectory = null)
        {
            var installation = DiscoverInstallation(customBinOrRootDirectory);
            if (string.IsNullOrWhiteSpace(installation.BinDirectory))
            {
                return false;
            }

            var linkageXmlPath = Path.Combine(installation.BinDirectory, LinkageXmlSerializer.LinkageFileName);
            return TryDeleteFile(linkageXmlPath);
        }

        private static string? ResolveLoaderPath(EzDentInstallation installation, EzDentLaunchOptions options)
        {
            if (!string.IsNullOrWhiteSpace(options.CustomLoaderPath))
            {
                return options.CustomLoaderPath;
            }

            switch (options.LoaderKind)
            {
                case EzDentLoaderKind.StandardLoader:
                    return installation.StandardLoaderPath;
                case EzDentLoaderKind.AdminLoader:
                    return installation.AdminLoaderPath;
                case EzDentLoaderKind.LegacyLoader:
                    return installation.LegacyLoaderPath;
                case EzDentLoaderKind.BridgeExecutable:
                    return installation.BridgeExecutablePath;
                case EzDentLoaderKind.Custom:
                    return options.CustomLoaderPath;
                case EzDentLoaderKind.Auto:
                default:
                    if (installation.Version != null && installation.Version.Major < 3 && installation.LegacyLoaderPath != null)
                    {
                        return installation.LegacyLoaderPath;
                    }

                    return installation.PreferredLoaderPath;
            }
        }

        private static bool TryDeleteFile(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                    return true;
                }
            }
            catch
            {
                // Ignore transient file lock or permission errors during cleanup.
            }

            return false;
        }
    }
}
