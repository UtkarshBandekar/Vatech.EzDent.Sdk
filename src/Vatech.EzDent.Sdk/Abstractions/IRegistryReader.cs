using System;
using System.Collections.Generic;
using Microsoft.Win32;

namespace Vatech.EzDent.Sdk.Abstractions
{
    /// <summary>
    /// Abstracts Windows Registry reads so discovery logic can be unit-tested across 32-bit and 64-bit views.
    /// </summary>
    public interface IRegistryReader
    {
        /// <summary>
        /// Reads key values from the specified hive, view, and subkey path, or returns <c>null</c> if missing.
        /// </summary>
        IReadOnlyDictionary<string, object?>? ReadSubKeyValues(RegistryHive hive, RegistryView view, string subKeyPath);
    }

    /// <summary>
    /// Default <see cref="IRegistryReader"/> backed by <see cref="RegistryKey"/> on Windows.
    /// </summary>
    public sealed class WindowsRegistryReader : IRegistryReader
    {
        /// <inheritdoc />
        public IReadOnlyDictionary<string, object?>? ReadSubKeyValues(RegistryHive hive, RegistryView view, string subKeyPath)
        {
            if (string.IsNullOrWhiteSpace(subKeyPath))
            {
                return null;
            }

#if NET5_0_OR_GREATER
            if (!OperatingSystem.IsWindows())
            {
                return null;
            }
#endif
            return ReadWindowsRegistryCore(hive, view, subKeyPath);
        }

#if NET5_0_OR_GREATER
        [System.Runtime.Versioning.SupportedOSPlatform("windows")]
#endif
        private static IReadOnlyDictionary<string, object?>? ReadWindowsRegistryCore(RegistryHive hive, RegistryView view, string subKeyPath)
        {
            try
            {
                using (var baseKey = RegistryKey.OpenBaseKey(hive, view))
                using (var subKey = baseKey.OpenSubKey(subKeyPath))
                {
                    if (subKey == null)
                    {
                        return null;
                    }

                    var dict = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                    foreach (var name in subKey.GetValueNames())
                    {
                        dict[name] = subKey.GetValue(name);
                    }

                    return dict;
                }
            }
            catch
            {
                return null;
            }
        }
    }
}
