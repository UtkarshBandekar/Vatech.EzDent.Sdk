using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Vatech.EzDent.LocalBridge;

/// <summary>
/// Registers or unregisters a per-user Windows URI protocol (<c>vatech-ezdent://</c>)
/// under <c>HKCU\Software\Classes</c> (no admin required) as an alternative to the localhost HTTP bridge.
/// </summary>
public static class UriProtocolRegistrar
{
    public const string SchemeName = "vatech-ezdent";

    public static void Register(string executablePath)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("URI protocol registration is only supported on Windows.");
        }

        using var root = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{SchemeName}");
        root.SetValue(string.Empty, "URL:Vatech EzDent-i PMS Bridge");
        root.SetValue("URL Protocol", string.Empty);

        using var iconKey = root.CreateSubKey("DefaultIcon");
        iconKey.SetValue(string.Empty, $"\"{executablePath}\",0");

        using var commandKey = root.CreateSubKey(@"shell\open\command");
        commandKey.SetValue(string.Empty, $"\"{executablePath}\" --uri \"%1\"");
    }

    public static void Unregister()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        Registry.CurrentUser.DeleteSubKeyTree($@"Software\Classes\{SchemeName}", throwOnMissingSubKey: false);
    }
}
