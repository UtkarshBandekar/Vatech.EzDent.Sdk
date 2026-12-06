using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using Vatech.EzDent.Sdk.Discovery;

namespace Vatech.EzDent.Sdk.Security
{
    /// <summary>
    /// Result of granting non-admin write access to EzDent-i's <c>linkage.xml</c> file.
    /// </summary>
    public sealed class GrantBinFolderAccessResult
    {
        /// <summary>
        /// Whether the ACL update succeeded.
        /// </summary>
        public bool Success { get; set; }

        /// <summary>
        /// Resolved EzDent-i <c>Bin</c> directory path.
        /// </summary>
        public string? BinDirectory { get; set; }

        /// <summary>
        /// Full path to the <c>linkage.xml</c> file whose ACL was configured.
        /// </summary>
        public string? LinkageFilePath { get; set; }

        /// <summary>
        /// Human-readable status or error message.
        /// </summary>
        public string? Message { get; set; }
    }

    /// <summary>
    /// One-time permission setup helper so standard front-desk Windows accounts can overwrite
    /// <c>linkage.xml</c> inside <c>...\VATECH\EzDent-i*\Bin</c> without daily UAC prompts
    /// and without granting write access to the <c>Bin</c> folder itself.
    /// </summary>
    public static class EzDentPermissions
    {
        /// <summary>
        /// Creates <c>linkage.xml</c> (if missing) and grants <c>BUILTIN\Users</c>
        /// <see cref="FileSystemRights.Read"/> and <see cref="FileSystemRights.Write"/> (no <c>Delete</c>)
        /// on that single file. Must be called once from an elevated (Administrator) process.
        /// </summary>
        public static GrantBinFolderAccessResult GrantLinkageFileAccess(string? customBinOrRootDirectory = null)
        {
#if NET5_0_OR_GREATER
            if (!OperatingSystem.IsWindows())
#else
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
#endif
            {
                return new GrantBinFolderAccessResult
                {
                    Success = false,
                    Message = "File ACL setup is only supported on Windows."
                };
            }

            var installation = EzDentInstallationLocator.Discover(customBinOrRootDirectory);
            var binDirectory = installation.BinDirectory;

            if (string.IsNullOrWhiteSpace(binDirectory) || !Directory.Exists(binDirectory))
            {
                return new GrantBinFolderAccessResult
                {
                    Success = false,
                    BinDirectory = binDirectory,
                    Message = "Could not locate an existing EzDent-i Bin directory."
                };
            }

            return ApplyWindowsAcl(binDirectory);
        }

        /// <summary>
        /// Obsolete alias for <see cref="GrantLinkageFileAccess"/>.
        /// </summary>
        [Obsolete("Use GrantLinkageFileAccess() instead. This method grants Read/Write access on linkage.xml only.")]
        public static GrantBinFolderAccessResult GrantBinFolderAccess(string? customBinOrRootDirectory = null)
        {
            return GrantLinkageFileAccess(customBinOrRootDirectory);
        }

        /// <summary>
        /// Checks whether the current process is running with Windows Administrator privileges.
        /// </summary>
        public static bool IsCurrentProcessElevated()
        {
#if NET5_0_OR_GREATER
            if (!OperatingSystem.IsWindows())
#else
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
#endif
            {
                return false;
            }

            return IsWindowsAdministratorCore();
        }

#if NET5_0_OR_GREATER
        [System.Runtime.Versioning.SupportedOSPlatform("windows")]
#endif
        private static bool IsWindowsAdministratorCore()
        {
            using (var identity = WindowsIdentity.GetCurrent())
            {
                var principal = new WindowsPrincipal(identity);
                return principal.IsInRole(WindowsBuiltInRole.Administrator);
            }
        }

#if NET5_0_OR_GREATER
        [System.Runtime.Versioning.SupportedOSPlatform("windows")]
#endif
        private static GrantBinFolderAccessResult ApplyWindowsAcl(string binDirectory)
        {
            var linkagePath = Path.Combine(binDirectory, Xml.LinkageXmlSerializer.LinkageFileName);

            try
            {
                var usersSid = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);

                // Users may rewrite this one file; they still cannot add files next to EzDent-i's programs
                // or delete linkage.xml (leaving out Delete prevents a user from breaking future launches).
                if (!File.Exists(linkagePath))
                {
                    File.WriteAllText(linkagePath, string.Empty);
                }

                var file = new FileInfo(linkagePath);
                var security = file.GetAccessControl();
                security.AddAccessRule(new FileSystemAccessRule(
                    usersSid,
                    FileSystemRights.Read | FileSystemRights.Write,
                    AccessControlType.Allow));
                file.SetAccessControl(security);

                return new GrantBinFolderAccessResult
                {
                    Success = true,
                    BinDirectory = binDirectory,
                    LinkageFilePath = linkagePath,
                    Message = $"Granted Users Read/Write permission on '{linkagePath}'."
                };
            }
            catch (UnauthorizedAccessException ex)
            {
                return new GrantBinFolderAccessResult
                {
                    Success = false,
                    BinDirectory = binDirectory,
                    LinkageFilePath = linkagePath,
                    Message = $"Administrator privileges are required to configure permissions on '{linkagePath}'. {ex.Message}"
                };
            }
            catch (Exception ex)
            {
                return new GrantBinFolderAccessResult
                {
                    Success = false,
                    BinDirectory = binDirectory,
                    LinkageFilePath = linkagePath,
                    Message = $"Failed to update permissions on '{linkagePath}': {ex.Message}"
                };
            }
        }
    }
}
