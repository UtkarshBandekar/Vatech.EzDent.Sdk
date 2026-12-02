using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Vatech.EzDent.Sdk.Discovery;
using Vatech.EzDent.Sdk.Models;

namespace Vatech.EzDent.Sdk.Services
{
    /// <summary>
    /// Watches the EzDent-i image export folder (e.g., <c>C:\xray</c> from <c>HKCU\Software\Ewoosoft\E2_Export\ExportPath</c>)
    /// so a PMS can automatically detect and attach newly exported X-rays.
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
        private bool _disposed;

        /// <summary>
        /// Raised when a new exported image is created in the watched folder.
        /// </summary>
        public event EventHandler<EzDentExportedImageEventArgs>? ImageExported;

        /// <summary>
        /// The directory currently being watched.
        /// </summary>
        public string WatchDirectory { get; }

        /// <summary>
        /// Creates a watcher using the auto-discovered EzDent-i <c>ExportPath</c> (or a specified directory).
        /// </summary>
        public EzDentExportWatcher(string? exportDirectory = null, IEnumerable<string>? extensions = null)
        {
            var resolved = exportDirectory;
            if (string.IsNullOrWhiteSpace(resolved))
            {
                resolved = EzDentInstallationLocator.Discover().ExportDirectory;
            }

            if (string.IsNullOrWhiteSpace(resolved))
            {
                throw new DirectoryNotFoundException("Could not determine EzDent-i export directory. Pass exportDirectory explicitly.");
            }

            WatchDirectory = resolved!;
            Directory.CreateDirectory(WatchDirectory);

            _extensions = extensions != null
                ? new HashSet<string>(extensions, StringComparer.OrdinalIgnoreCase)
                : DefaultExtensions;

            _watcher = new FileSystemWatcher(WatchDirectory)
            {
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.LastWrite,
                IncludeSubdirectories = false,
                EnableRaisingEvents = false
            };

            _watcher.Created += OnFileCreated;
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

        private void OnFileCreated(object sender, FileSystemEventArgs e)
        {
            var ext = Path.GetExtension(e.FullPath);
            if (!_extensions.Contains(ext))
            {
                return;
            }

            long size = 0;
            try
            {
                var info = new FileInfo(e.FullPath);
                if (info.Exists)
                {
                    size = info.Length;
                }
            }
            catch
            {
                // File may still be flushing; surface path anyway.
            }

            ImageExported?.Invoke(
                this,
                new EzDentExportedImageEventArgs(e.FullPath, e.Name ?? Path.GetFileName(e.FullPath), size, DateTimeOffset.UtcNow));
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
            _watcher.Created -= OnFileCreated;
            _watcher.Dispose();
        }
    }
}
