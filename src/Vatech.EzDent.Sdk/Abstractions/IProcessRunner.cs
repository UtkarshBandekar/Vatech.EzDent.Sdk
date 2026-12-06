using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace Vatech.EzDent.Sdk.Abstractions
{
    /// <summary>
    /// Represents a launched process so callers can observe when the loader has exited.
    /// </summary>
    public interface IProcessHandle : IDisposable
    {
        /// <summary>
        /// Operating system process ID, if available.
        /// </summary>
        int? ProcessId { get; }

        /// <summary>
        /// Indicates whether the launched process has already exited.
        /// </summary>
        bool HasExited { get; }

        /// <summary>
        /// Waits asynchronously until the process exits or the timeout/cancellation triggers.
        /// </summary>
        Task<bool> WaitForExitAsync(int timeoutMs, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// Abstracts starting external processes to support unit testing without launching EzDent-i.
    /// </summary>
    public interface IProcessRunner
    {
        /// <summary>
        /// Starts a process with the specified <see cref="ProcessStartInfo"/> and returns a handle to it.
        /// </summary>
        IProcessHandle? Start(ProcessStartInfo startInfo);
    }
}
