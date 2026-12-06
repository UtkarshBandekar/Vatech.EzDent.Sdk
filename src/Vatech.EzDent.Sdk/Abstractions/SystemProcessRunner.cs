using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace Vatech.EzDent.Sdk.Abstractions
{
    /// <summary>
    /// Default <see cref="IProcessRunner"/> backed by <see cref="Process.Start(ProcessStartInfo)"/>.
    /// </summary>
    public sealed class SystemProcessRunner : IProcessRunner
    {
        /// <inheritdoc />
        public IProcessHandle? Start(ProcessStartInfo startInfo)
        {
            if (startInfo == null)
            {
                throw new ArgumentNullException(nameof(startInfo));
            }

            var process = Process.Start(startInfo);
            return process != null ? new SystemProcessHandle(process) : null;
        }

        private sealed class SystemProcessHandle : IProcessHandle
        {
            private readonly Process _process;

            public SystemProcessHandle(Process process)
            {
                _process = process;
            }

            public int? ProcessId
            {
                get
                {
                    try
                    {
                        return _process.Id;
                    }
                    catch
                    {
                        return null;
                    }
                }
            }

            public bool HasExited
            {
                get
                {
                    try
                    {
                        return _process.HasExited;
                    }
                    catch
                    {
                        return true;
                    }
                }
            }

            public async Task<bool> WaitForExitAsync(int timeoutMs, CancellationToken cancellationToken = default)
            {
                var elapsed = 0;
                const int pollMs = 100;

                while (elapsed < timeoutMs)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (HasExited)
                    {
                        return true;
                    }

                    var delay = Math.Min(pollMs, timeoutMs - elapsed);
                    await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
                    elapsed += delay;
                }

                return HasExited;
            }

            public void Dispose()
            {
                _process.Dispose();
            }
        }
    }
}
