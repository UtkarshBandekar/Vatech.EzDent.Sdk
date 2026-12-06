using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using Vatech.EzDent.Sdk.Discovery;

namespace Vatech.EzDent.Sdk.Security
{
    /// <summary>
    /// Result of granting non-admin write access to the EzDent-i <c>Bin</c> directory.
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
        /// Human-readable status or error message.
        /// </summary>
        public string? Message { get; set; }
    }

    /// <summary>
    /// One-time permission setup helper so standard front-desk Windows accounts can write
    /// <c>linkage.xml</c> inside <c>...\VATECH\EzDent-i*\Bin</c> without daily UAC prompts.
    /// </summary>
    public static class EzDentPermissions
    {
        /// <summary>
        /// Grants <c>BUILTIN\Users</c> <see cref="FileSystemRights.Modify"/> permissions on the EzDent-i <c>Bin</c>
        /// folder only (non-recursive), plus any pre-existing <c>linkage.xml</c> file inside it.
        /// Must be called once from an elevated (Administrator) process.
        /// </summary>
        public static GrantBinFolderAccessResult GrantBinFolderAccess(string? customBinOrRootDirectory = null)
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
                    Message = "Folder ACL setup is only supported on Windows."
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
            try
            {
                var usersSid = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);

                // Grant Users Modify on the Bin folder only (InheritanceFlags.None keeps existing Bin files/subfolders untouched,
                // while allowing standard users to create, modify, and delete linkage.xml inside Bin).
                var dirInfo = new DirectoryInfo(binDirectory);
                var dirSecurity = dirInfo.GetAccessControl();
                var dirRule = new FileSystemAccessRule(
                    usersSid,
                    FileSystemRights.Modify,
                    InheritanceFlags.None,
                    PropagationFlags.None,
                    AccessControlType.Allow);
                dirSecurity.AddAccessRule(dirRule);
                dirInfo.SetAccessControl(dirSecurity);

                // If an admin-created linkage.xml already exists, grant Users Modify on that file too so non-admins can overwrite/delete it.
                var linkagePath = Path.Combine(binDirectory, Xml.LinkageXmlSerializer.LinkageFileName);
                if (File.Exists(linkagePath))
                {
                    var fileInfo = new FileInfo(linkagePath);
                    var fileSecurity = fileInfo.GetAccessControl();
                    var fileRule = new FileSystemAccessRule(
                        usersSid,
                        FileSystemRights.Modify,
                        AccessControlType.Allow);
                    fileSecurity.AddAccessRule(fileRule);
                    fileInfo.SetAccessControl(fileSecurity);
                }

                return new GrantBinFolderAccessResult
                {
                    Success = true,
                    BinDirectory = binDirectory,
                    Message = $"Granted Users Modify permission on '{binDirectory}'."
                };
            }
            catch (UnauthorizedAccessException ex)
            {
                return new GrantBinFolderAccessResult
                {
                    Success = false,
                    BinDirectory = binDirectory,
                    Message = $"Administrator privileges are required to modify permissions on '{binDirectory}'. {ex.Message}"
                };
            }
            catch (Exception ex)
            {
                return new GrantBinFolderAccessResult
                {
                    Success = false,
                    BinDirectory = binDirectory,
                    Message = $"Failed to update permissions on '{binDirectory}': {ex.Message}"
                };
            }
        }
    }
}
