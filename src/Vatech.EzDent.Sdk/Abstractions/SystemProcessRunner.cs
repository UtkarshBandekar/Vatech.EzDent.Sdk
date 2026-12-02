using System;
using System.Diagnostics;

namespace Vatech.EzDent.Sdk.Abstractions
{
    /// <summary>
    /// Default <see cref="IProcessRunner"/> backed by <see cref="Process.Start(ProcessStartInfo)"/>.
    /// </summary>
    public sealed class SystemProcessRunner : IProcessRunner
    {
        /// <inheritdoc />
        public int? Start(ProcessStartInfo startInfo)
        {
            if (startInfo == null)
            {
                throw new ArgumentNullException(nameof(startInfo));
            }

            using (var process = Process.Start(startInfo))
            {
                return process?.Id;
            }
        }
    }
}
