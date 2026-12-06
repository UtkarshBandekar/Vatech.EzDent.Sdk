using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Vatech.EzDent.Sdk.Discovery;
using Vatech.EzDent.Sdk.Models;

namespace Vatech.EzDent.Sdk.Services
{
    /// <summary>
    /// Configuration options for <see cref="EzDentExportWatcher"/>.
    /// </summary>
    public sealed class EzDentExportWatcherOptions
    {
        /// <summary>
        /// Explicit export directory (recommended for Windows services or multi-user PCs instead of relying on HKCU).
        /// Supports forward-slash formats like <c>C:/xray</c>.
        /// </summary>
        public string? ExportDirectory { get; set; }

        /// <summary>
        /// File extensions to watch. Defaults to <c>.png, .jpg, .jpeg, .bmp, .tif, .tiff, .dcm</c>.
        /// </summary>
        public IEnumerable<string>? Extensions { get; set; }

        /// <summary>
        /// Maximum time in milliseconds to wait for an exported file to finish writing and unlock before raising the event.
        /// Defaults to 15000 ms.
        /// </summary>
        public int FileStabilityTimeoutMs { get; set; } = 15000;

        /// <summary>
        /// Poll interval in milliseconds while checking file size stability. Defaults to 200 ms.
        /// </summary>
        public int FileStabilityPollMs { get; set; } = 200;

        /// <summary>
        /// Optional path to a newline-delimited state file recording handled files so restarts never re-import them.
        /// </summary>
        public string? ProcessedRegistryFilePath { get; set; }

        /// <summary>
        /// Optional subfolder name inside the export folder (e.g., <c>Imported</c>) to move handled files into
        /// after raising <see cref="EzDentExportWatcher.ImageExported"/>.
        /// </summary>
        public string? ArchiveSubfolderName { get; set; }

        /// <summary>
        /// Optional matcher used to attach <see cref="ExportedImagePatientMatch"/> to each event.
        /// </summary>
        public EzDentExportMatcher? PatientMatcher { get; set; }
    }

    /// <summary>
    /// Watches the EzDent-i image export folder (e.g., <c>C:\xray</c>) with write-completion waiting
    /// and duplicate suppression so a PMS never imports partial or duplicate X-rays.
    /// </summary>
    public sealed class EzDentExportWatcher : IDisposable
    {
        private static readonly HashSet<string> DefaultExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".png",
            ".jpg",
            ".jpeg",
            ".bmp",
            ".tif",
            ".tiff",
            ".dcm"
        };

        private readonly FileSystemWatcher _watcher;
        private readonly HashSet<string> _extensions;
        private readonly EzDentExportWatcherOptions _options;
        private readonly ConcurrentDictionary<string, byte> _inFlight = new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<string, byte> _processed = new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);
        private readonly object _registryLock = new object();
        private readonly CancellationTokenSource _disposeCts = new CancellationTokenSource();
        private bool _disposed;

        /// <summary>
        /// Raised once a new exported image has finished writing to disk and passed deduplication.
        /// </summary>
        public event EventHandler<EzDentExportedImageEventArgs>? ImageExported;

        /// <summary>
        /// Normalized directory currently being watched.
        /// </summary>
        public string WatchDirectory { get; }

        /// <summary>
        /// Creates a watcher using an optional explicit export directory (or auto-discovered HKCU <c>ExportPath</c>).
        /// </summary>
        public EzDentExportWatcher(string? exportDirectory = null, IEnumerable<string>? extensions = null)
            : this(new EzDentExportWatcherOptions
            {
                ExportDirectory = exportDirectory,
                Extensions = extensions
            })
        {
        }

        /// <summary>
        /// Creates a watcher with full configuration options.
        /// </summary>
        public EzDentExportWatcher(EzDentExportWatcherOptions options)
        {
            _options = options ?? throw new ArgumentNullException(nameof(options));

            var resolved = !string.IsNullOrWhiteSpace(options.ExportDirectory)
                ? EzDentInstallationLocator.NormalizePath(options.ExportDirectory!)
                : EzDentInstallationLocator.Discover().ExportDirectory;

            if (string.IsNullOrWhiteSpace(resolved))
            {
                throw new DirectoryNotFoundException("Could not determine EzDent-i export directory. Pass ExportDirectory explicitly.");
            }

            WatchDirectory = resolved!;
            Directory.CreateDirectory(WatchDirectory);

            _extensions = options.Extensions != null
                ? new HashSet<string>(options.Extensions, StringComparer.OrdinalIgnoreCase)
                : DefaultExtensions;

            LoadProcessedRegistry();

            _watcher = new FileSystemWatcher(WatchDirectory)
            {
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.LastWrite,
                IncludeSubdirectories = false,
                EnableRaisingEvents = false
            };

            _watcher.Created += OnFileChanged;
            _watcher.Renamed += OnFileRenamed;
        }

        /// <summary>
        /// Starts watching for newly exported X-ray images.
        /// </summary>
        public void Start()
        {
            ThrowIfDisposed();
            _watcher.EnableRaisingEvents = true;
        }

        /// <summary>
        /// Stops watching for exported images.
        /// </summary>
        public void Stop()
        {
            if (!_disposed)
            {
                _watcher.EnableRaisingEvents = false;
            }
        }

        /// <summary>
        /// Returns whether the specified file has already been processed by this watcher.
        /// </summary>
        public bool IsAlreadyProcessed(string filePath)
        {
            var normalized = EzDentInstallationLocator.NormalizePath(filePath);
            return _processed.ContainsKey(normalized);
        }

        /// <summary>
        /// Marks a file path as processed so it will not be raised again.
        /// </summary>
        public void MarkAsProcessed(string filePath)
        {
            var normalized = EzDentInstallationLocator.NormalizePath(filePath);
            if (_processed.TryAdd(normalized, 0))
            {
                AppendProcessedRegistry(normalized);
            }
        }

        /// <summary>
        /// Lists recently exported image files in <see cref="WatchDirectory"/> ordered newest first.
        /// </summary>
        public IReadOnlyList<FileInfo> GetRecentExports(int maxCount = 25)
        {
            ThrowIfDisposed();

            if (!Directory.Exists(WatchDirectory))
            {
                return Array.Empty<FileInfo>();
            }

            return new DirectoryInfo(WatchDirectory)
                .EnumerateFiles()
                .Where(f => _extensions.Contains(f.Extension))
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .Take(maxCount)
                .ToList();
        }

        /// <summary>
        /// Waits until a newly written file has a non-zero, stabilized size and can be opened exclusively.
        /// </summary>
        public static async Task<long?> WaitForFileReadyAsync(
            string filePath,
            int timeoutMs = 15000,
            int pollMs = 200,
            CancellationToken cancellationToken = default)
        {
            var effectivePoll = pollMs > 0 ? pollMs : 200;
            var effectiveTimeout = timeoutMs > 0 ? timeoutMs : 15000;
            var elapsed = 0;
            long? previousSize = null;
            var stableCount = 0;

            while (elapsed < effectiveTimeout)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (File.Exists(filePath))
                {
                    try
                    {
                        using (var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.None))
                        {
                            long currentSize = stream.Length;
                            if (currentSize > 0)
                            {
                                if (previousSize.HasValue && previousSize.Value == currentSize)
                                {
                                    stableCount++;
                                    if (stableCount >= 1)
                                    {
                                        return currentSize;
                                    }
                                }
                                else
                                {
                                    stableCount = 0;
                                }

                                previousSize = currentSize;
                            }
                        }
                    }
                    catch (IOException)
                    {
                        // File is still locked by EzDent-i while flushing.
                        stableCount = 0;
                    }
                    catch (UnauthorizedAccessException)
                    {
                        stableCount = 0;
                    }
                }

                var delay = Math.Min(effectivePoll, effectiveTimeout - elapsed);
                await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
                elapsed += delay;
            }

            return null;
        }

        private void OnFileChanged(object sender, FileSystemEventArgs e)
        {
            ScheduleProcessFile(e.FullPath);
        }

        private void OnFileRenamed(object sender, RenamedEventArgs e)
        {
            ScheduleProcessFile(e.FullPath);
        }

        private void ScheduleProcessFile(string fullPath)
        {
            if (_disposed)
            {
                return;
            }

            var ext = Path.GetExtension(fullPath);
            if (!_extensions.Contains(ext))
            {
                return;
            }

            var normalized = EzDentInstallationLocator.NormalizePath(fullPath);
            if (_processed.ContainsKey(normalized) || !_inFlight.TryAdd(normalized, 0))
            {
                return;
            }

            _ = Task.Run(() => HandleDetectedFileAsync(normalized, _disposeCts.Token));
        }

        private async Task HandleDetectedFileAsync(string normalizedPath, CancellationToken cancellationToken)
        {
            try
            {
                var fileSize = await WaitForFileReadyAsync(
                    normalizedPath,
                    _options.FileStabilityTimeoutMs,
                    _options.FileStabilityPollMs,
                    cancellationToken).ConfigureAwait(false);

                if (!fileSize.HasValue || _disposed || _processed.ContainsKey(normalizedPath))
                {
                    return;
                }

                MarkAsProcessed(normalizedPath);

                var match = _options.PatientMatcher?.Match(normalizedPath);
                var finalPath = normalizedPath;

                if (!string.IsNullOrWhiteSpace(_options.ArchiveSubfolderName))
                {
                    finalPath = TryMoveToArchive(normalizedPath, _options.ArchiveSubfolderName!);
                }

                ImageExported?.Invoke(
                    this,
                    new EzDentExportedImageEventArgs(
                        finalPath,
                        Path.GetFileName(finalPath),
                        fileSize.Value,
                        DateTimeOffset.UtcNow,
                        match));
            }
            catch (OperationCanceledException)
            {
                // Watcher disposed.
            }
            finally
            {
                _inFlight.TryRemove(normalizedPath, out _);
            }
        }

        private string TryMoveToArchive(string sourcePath, string subfolderName)
        {
            try
            {
                var archiveDir = Path.Combine(WatchDirectory, subfolderName);
                Directory.CreateDirectory(archiveDir);
                var destPath = Path.Combine(archiveDir, Path.GetFileName(sourcePath));
                if (File.Exists(destPath))
                {
                    var stem = Path.GetFileNameWithoutExtension(sourcePath);
                    var ext = Path.GetExtension(sourcePath);
                    destPath = Path.Combine(archiveDir, $"{stem}_{DateTime.UtcNow:yyyyMMddHHmmssfff}{ext}");
                }

                File.Move(sourcePath, destPath);
                return destPath;
            }
            catch
            {
                return sourcePath;
            }
        }

        private void LoadProcessedRegistry()
        {
            if (string.IsNullOrWhiteSpace(_options.ProcessedRegistryFilePath) || !File.Exists(_options.ProcessedRegistryFilePath))
            {
                return;
            }

            try
            {
                foreach (var line in File.ReadAllLines(_options.ProcessedRegistryFilePath))
                {
                    if (!string.IsNullOrWhiteSpace(line))
                    {
                        _processed.TryAdd(EzDentInstallationLocator.NormalizePath(line), 0);
                    }
                }
            }
            catch
            {
                // Ignore corrupt/unreadable registry file.
            }
        }

        private void AppendProcessedRegistry(string normalizedPath)
        {
            if (string.IsNullOrWhiteSpace(_options.ProcessedRegistryFilePath))
            {
                return;
            }

            try
            {
                lock (_registryLock)
                {
                    var parent = Path.GetDirectoryName(_options.ProcessedRegistryFilePath);
                    if (!string.IsNullOrWhiteSpace(parent))
                    {
                        Directory.CreateDirectory(parent);
                    }

                    File.AppendAllText(_options.ProcessedRegistryFilePath, normalizedPath + Environment.NewLine);
                }
            }
            catch
            {
                // Best-effort persistence.
            }
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(EzDentExportWatcher));
            }
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _disposeCts.Cancel();
            _watcher.Created -= OnFileChanged;
            _watcher.Renamed -= OnFileRenamed;
            _watcher.Dispose();
            _disposeCts.Dispose();
        }
    }
}
