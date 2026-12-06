using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Vatech.EzDent.Sdk.Abstractions;
using Vatech.EzDent.Sdk.Discovery;
using Vatech.EzDent.Sdk.Models;
using Vatech.EzDent.Sdk.Security;
using Vatech.EzDent.Sdk.Xml;

namespace Vatech.EzDent.Sdk.Services
{
    /// <summary>
    /// Default implementation of <see cref="IEzDentClient"/> using the Vatech <c>linkage.xml</c> bridge
    /// with serialized locking and non-blocking background PHI cleanup.
    /// </summary>
    public sealed class EzDentClient : IEzDentClient
    {
        private const string GlobalMutexName = @"Local\Vatech.EzDent.Sdk.LinkageLock";
        private static readonly SemaphoreSlim InProcessLock = new SemaphoreSlim(1, 1);

        private readonly IProcessRunner _processRunner;
        private readonly IRegistryReader? _registryReader;
        private readonly object _historyGate = new object();
        private readonly List<RecentOpenedPatient> _recentPatients = new List<RecentOpenedPatient>();
        private CancellationTokenSource? _pendingCleanup;

        /// <summary>
        /// Creates a new <see cref="EzDentClient"/> using the system process runner.
        /// </summary>
        public EzDentClient()
            : this(new SystemProcessRunner(), null)
        {
        }

        /// <summary>
        /// Creates a new <see cref="EzDentClient"/> with custom abstractions (primarily for testing).
        /// </summary>
        public EzDentClient(IProcessRunner processRunner, IRegistryReader? registryReader = null)
        {
            _processRunner = processRunner ?? throw new ArgumentNullException(nameof(processRunner));
            _registryReader = registryReader;
        }

        /// <inheritdoc />
        public EzDentInstallation DiscoverInstallation(string? customBinOrRootDirectory = null)
        {
            return EzDentInstallationLocator.Discover(customBinOrRootDirectory, _registryReader);
        }

        /// <inheritdoc />
        public GrantBinFolderAccessResult GrantLinkageFileAccess(string? customBinOrRootDirectory = null)
        {
            return EzDentPermissions.GrantLinkageFileAccess(customBinOrRootDirectory);
        }

        /// <inheritdoc />
        [Obsolete("Use GrantLinkageFileAccess() instead.")]
        public GrantBinFolderAccessResult GrantBinFolderAccess(string? customBinOrRootDirectory = null)
        {
            return GrantLinkageFileAccess(customBinOrRootDirectory);
        }

        /// <inheritdoc />
        public string BuildLinkageXml(EzDentPatient patient, EzDentLaunchOptions? options = null)
        {
            if (patient == null)
            {
                throw new ArgumentNullException(nameof(patient));
            }

            var format = options?.BirthdayFormat ?? "dd/MM/yyyy";
            var encoding = options?.XmlEncodingName ?? "utf-8";
            return LinkageXmlSerializer.Serialize(patient, format, encoding);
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
                    ErrorCode = EzDentLaunchErrorCode.ValidationFailed,
                    ErrorMessage = string.Join(" ", errors)
                };
            }

            var lockTimeoutMs = options.LockTimeoutMs > 0 ? options.LockTimeoutMs : 15000;
            bool inProcessAcquired = false;
            Mutex? namedMutex = null;
            bool mutexAcquired = false;

            try
            {
                inProcessAcquired = await InProcessLock.WaitAsync(lockTimeoutMs, cancellationToken).ConfigureAwait(false);
                if (!inProcessAcquired)
                {
                    return new EzDentLaunchResult
                    {
                        Success = false,
                        ErrorCode = EzDentLaunchErrorCode.Timeout,
                        ErrorMessage = "Timed out waiting for a previous EzDent-i launch to finish."
                    };
                }

                try
                {
                    namedMutex = new Mutex(false, GlobalMutexName);
                    try
                    {
                        mutexAcquired = namedMutex.WaitOne(lockTimeoutMs);
                    }
                    catch (AbandonedMutexException)
                    {
                        mutexAcquired = true;
                    }

                    if (!mutexAcquired)
                    {
                        return new EzDentLaunchResult
                        {
                            Success = false,
                            ErrorCode = EzDentLaunchErrorCode.Timeout,
                            ErrorMessage = "Timed out waiting for another PMS instance to finish launching EzDent-i."
                        };
                    }
                }
                catch
                {
                    // Cross-process mutex may not be supported in some sandboxes; in-process SemaphoreSlim still serializes calls.
                }

                return OpenPatientCore(patient, options, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                return new EzDentLaunchResult
                {
                    Success = false,
                    ErrorCode = EzDentLaunchErrorCode.Cancelled,
                    ErrorMessage = "Launching EzDent-i was cancelled."
                };
            }
            finally
            {
                if (mutexAcquired && namedMutex != null)
                {
                    try { namedMutex.ReleaseMutex(); } catch { }
                }

                namedMutex?.Dispose();

                if (inProcessAcquired)
                {
                    InProcessLock.Release();
                }
            }
        }

        /// <inheritdoc />
        public bool ClearLinkageXml(string? customBinOrRootDirectory = null, string? emptyContent = null)
        {
            var installation = DiscoverInstallation(customBinOrRootDirectory);
            if (string.IsNullOrWhiteSpace(installation.BinDirectory))
            {
                return false;
            }

            var linkageXmlPath = Path.Combine(installation.BinDirectory, LinkageXmlSerializer.LinkageFileName);
            return TryClearFile(linkageXmlPath, emptyContent);
        }

        /// <inheritdoc />
        [Obsolete("Use ClearLinkageXml() instead.")]
        public bool DeleteLinkageXml(string? customBinOrRootDirectory = null)
        {
            return ClearLinkageXml(customBinOrRootDirectory);
        }

        /// <inheritdoc />
        public IReadOnlyList<RecentOpenedPatient> GetRecentOpenedPatients(TimeSpan withinWindow)
        {
            var cutoff = DateTimeOffset.UtcNow - withinWindow;
            lock (_historyGate)
            {
                return _recentPatients
                    .Where(p => p.OpenedAtUtc >= cutoff)
                    .OrderByDescending(p => p.OpenedAtUtc)
                    .ToList();
            }
        }

        private EzDentLaunchResult OpenPatientCore(
            EzDentPatient patient,
            EzDentLaunchOptions options,
            CancellationToken cancellationToken)
        {
            // Cancel any pending background cleanup from an earlier launch before touching linkage.xml.
            _pendingCleanup?.Cancel();
            _pendingCleanup?.Dispose();
            _pendingCleanup = null;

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
                    ErrorCode = EzDentLaunchErrorCode.EzDentNotInstalled,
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
                var encoding = LinkageXmlSerializer.ResolveEncoding(options.XmlEncodingName);
                File.WriteAllText(linkageXmlPath, xml, encoding);
            }
            catch (UnauthorizedAccessException ex)
            {
                return new EzDentLaunchResult
                {
                    Success = false,
                    ErrorCode = EzDentLaunchErrorCode.NoWriteAccess,
                    LoaderPath = loaderPath,
                    LinkageXmlPath = linkageXmlPath,
                    GeneratedXml = xml,
                    ErrorMessage = $"Permission denied writing '{linkageXmlPath}'. " +
                                   "Run GrantLinkageFileAccess() (or --grant-access) once as Administrator so standard users can overwrite linkage.xml. " +
                                   $"Details: {ex.Message}"
                };
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                return new EzDentLaunchResult
                {
                    Success = false,
                    ErrorCode = EzDentLaunchErrorCode.UnexpectedError,
                    LoaderPath = loaderPath,
                    LinkageXmlPath = linkageXmlPath,
                    GeneratedXml = xml,
                    ErrorMessage = $"Failed to write '{linkageXmlPath}': {ex.Message}"
                };
            }

            IProcessHandle? processHandle = null;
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

                processHandle = _processRunner.Start(startInfo);
                processId = processHandle?.ProcessId;
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                processHandle?.Dispose();
                TryClearFile(linkageXmlPath, options.CleanupEmptyContent);

                return new EzDentLaunchResult
                {
                    Success = false,
                    ErrorCode = EzDentLaunchErrorCode.LoaderStartFailed,
                    LoaderPath = loaderPath,
                    LinkageXmlPath = linkageXmlPath,
                    GeneratedXml = xml,
                    ErrorMessage = $"Failed to launch '{loaderPath}': {ex.Message}"
                };
            }

            RecordOpenedPatient(patient);

            if (options.CleanupLinkageXmlAfterLaunch)
            {
                var minDelayMs = options.CleanupMinimumDelayMs >= 0 ? options.CleanupMinimumDelayMs : 0;
                var timeoutMs = options.CleanupTimeoutMs > 0 ? Math.Max(options.CleanupTimeoutMs, minDelayMs) : Math.Max(15000, minDelayMs);
                var clearContent = options.CleanupEmptyContent ?? string.Empty;

                var cts = new CancellationTokenSource();
                _pendingCleanup = cts;
                var handle = processHandle;
                processHandle = null; // Background task now owns disposal of handle.

                _ = Task.Run(async () =>
                {
                    try
                    {
                        await WaitUntilConsumedThenClearAsync(linkageXmlPath, handle, timeoutMs, minDelayMs, clearContent, cts.Token)
                            .ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        // A newer launch cancelled this cleanup before taking over linkage.xml.
                    }
                    finally
                    {
                        handle?.Dispose();
                    }
                });
            }
            else
            {
                processHandle?.Dispose();
            }

            return new EzDentLaunchResult
            {
                Success = true,
                ErrorCode = EzDentLaunchErrorCode.None,
                LoaderPath = loaderPath,
                LinkageXmlPath = linkageXmlPath,
                ProcessId = processId,
                GeneratedXml = xml
            };
        }

        private async Task WaitUntilConsumedThenClearAsync(
            string linkageXmlPath,
            IProcessHandle? processHandle,
            int timeoutMs,
            int minDelayMs,
            string clearContent,
            CancellationToken cancellationToken)
        {
            var elapsed = 0;
            const int pollMs = 100;

            if (minDelayMs > 0)
            {
                await Task.Delay(minDelayMs, cancellationToken).ConfigureAwait(false);
                elapsed += minDelayMs;
            }

            while (elapsed < timeoutMs)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (!File.Exists(linkageXmlPath))
                {
                    return;
                }

                if (processHandle == null || processHandle.HasExited)
                {
                    break;
                }

                var step = Math.Min(pollMs, timeoutMs - elapsed);
                await Task.Delay(step, cancellationToken).ConfigureAwait(false);
                elapsed += step;
            }

            cancellationToken.ThrowIfCancellationRequested();

            // Synchronize file clearing with OpenPatientAsync so a concurrent launch cannot be overwritten.
            await InProcessLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (!cancellationToken.IsCancellationRequested)
                {
                    TryClearFile(linkageXmlPath, clearContent);
                }
            }
            finally
            {
                InProcessLock.Release();
            }
        }

        private void RecordOpenedPatient(EzDentPatient patient)
        {
            lock (_historyGate)
            {
                _recentPatients.Add(new RecentOpenedPatient(patient, DateTimeOffset.UtcNow));
                if (_recentPatients.Count > 50)
                {
                    _recentPatients.RemoveRange(0, _recentPatients.Count - 50);
                }
            }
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

        private static bool TryClearFile(string path, string? emptyContent = null)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.WriteAllText(path, emptyContent ?? string.Empty);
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
