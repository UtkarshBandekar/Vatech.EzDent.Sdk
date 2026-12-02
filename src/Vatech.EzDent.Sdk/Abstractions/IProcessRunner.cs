using System.Diagnostics;

namespace Vatech.EzDent.Sdk.Abstractions
{
    /// <summary>
    /// Abstracts starting external processes to support unit testing without launching EzDent-i.
    /// </summary>
    public interface IProcessRunner
    {
        /// <summary>
        /// Starts a process with the specified <see cref="ProcessStartInfo"/> and returns its process ID if available.
        /// </summary>
        int? Start(ProcessStartInfo startInfo);
    }
}
