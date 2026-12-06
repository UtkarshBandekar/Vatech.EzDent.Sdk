using System.Globalization;
using System.Runtime.InteropServices;
using System.Web;
using Vatech.EzDent.Sdk.Models;

namespace Vatech.EzDent.LocalBridge;

/// <summary>
/// Validates and confirms <c>vatech-ezdent://open?...</c> protocol invocations
/// so untrusted external links cannot silently launch EzDent-i.
/// </summary>
public static class UriProtocolHandler
{
    private static readonly HashSet<string> AllowedQueryKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "chartNumber",
        "firstName",
        "lastName",
        "dob",
        "gender",
        "phone",
        "mobile",
        "address",
        "zipCode",
        "socialId"
    };

    public static bool TryParseAndValidate(
        string rawUri,
        out EzDentPatient? patient,
        out string? errorMessage)
    {
        patient = null;
        errorMessage = null;

        if (string.IsNullOrWhiteSpace(rawUri) || rawUri.Length > 2048)
        {
            errorMessage = "Protocol URI is empty or exceeds maximum length.";
            return false;
        }

        if (!Uri.TryCreate(rawUri, UriKind.Absolute, out var uri))
        {
            errorMessage = "Protocol URI is malformed.";
            return false;
        }

        if (!string.Equals(uri.Scheme, UriProtocolRegistrar.SchemeName, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(uri.Host, "open", StringComparison.OrdinalIgnoreCase))
        {
            errorMessage = $"Unsupported protocol target. Expected '{UriProtocolRegistrar.SchemeName}://open?...'.";
            return false;
        }

        var query = HttpUtility.ParseQueryString(uri.Query);
        foreach (string? key in query.AllKeys)
        {
            if (string.IsNullOrWhiteSpace(key) || !AllowedQueryKeys.Contains(key))
            {
                errorMessage = $"Disallowed or empty query parameter '{key ?? "(null)"}'.";
                return false;
            }
        }

        var chartNumber = SanitizeField(query["chartNumber"], maxLength: 64, allowPathSeparators: false, out var chartErr);
        if (chartErr != null || string.IsNullOrWhiteSpace(chartNumber))
        {
            errorMessage = chartErr ?? "chartNumber is required.";
            return false;
        }

        var firstName = SanitizeField(query["firstName"], maxLength: 100, allowPathSeparators: true, out var fnErr);
        if (fnErr != null)
        {
            errorMessage = fnErr;
            return false;
        }

        var lastName = SanitizeField(query["lastName"], maxLength: 100, allowPathSeparators: true, out var lnErr);
        if (lnErr != null)
        {
            errorMessage = lnErr;
            return false;
        }

        if (string.IsNullOrWhiteSpace(firstName) && string.IsNullOrWhiteSpace(lastName))
        {
            errorMessage = "At least one of firstName or lastName is required.";
            return false;
        }

        DateTime? dob = null;
        var rawDob = query["dob"];
        if (!string.IsNullOrWhiteSpace(rawDob))
        {
            string[] allowedFormats = { "yyyy-MM-dd", "dd/MM/yyyy" };
            if (!DateTime.TryParseExact(rawDob.Trim(), allowedFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedDob))
            {
                errorMessage = "Invalid dob format. Expected yyyy-MM-dd or dd/MM/yyyy.";
                return false;
            }

            dob = parsedDob;
        }

        var gender = EzDentGender.Unknown;
        var rawGender = query["gender"];
        if (!string.IsNullOrWhiteSpace(rawGender))
        {
            if (!Enum.TryParse<EzDentGender>(rawGender.Trim(), ignoreCase: true, out gender))
            {
                errorMessage = "Invalid gender value.";
                return false;
            }
        }

        var phone = SanitizeField(query["phone"], 40, allowPathSeparators: true, out var phoneErr);
        var mobile = SanitizeField(query["mobile"], 40, allowPathSeparators: true, out var mobileErr);
        var address = SanitizeField(query["address"], 200, allowPathSeparators: true, out var addrErr);
        var zipCode = SanitizeField(query["zipCode"], 20, allowPathSeparators: false, out var zipErr);
        var socialId = SanitizeField(query["socialId"], 40, allowPathSeparators: false, out var ssnErr);

        errorMessage = phoneErr ?? mobileErr ?? addrErr ?? zipErr ?? ssnErr;
        if (errorMessage != null)
        {
            return false;
        }

        patient = new EzDentPatient
        {
            ChartNumber = chartNumber!,
            FirstName = firstName ?? string.Empty,
            LastName = lastName ?? string.Empty,
            Birthday = dob,
            Gender = gender,
            Phone = phone,
            Mobile = mobile,
            Address = address,
            ZipCode = zipCode,
            SocialId = socialId
        };

        return true;
    }

    public static bool ConfirmLaunch(EzDentPatient patient)
    {
        var prompt =
            $"An external link requested opening Vatech EzDent-i for:\n\n" +
            $"Chart Number: {patient.ChartNumber}\n" +
            $"Name: {patient.FirstName} {patient.LastName}".Trim() +
            "\n\nDo you want to launch EzDent-i for this patient?";

        if (OperatingSystem.IsWindows())
        {
            const uint mbYesNo = 0x00000004;
            const uint mbIconQuestion = 0x00000020;
            const uint mbTopMost = 0x00040000;
            const int idYes = 6;

            int result = MessageBoxW(IntPtr.Zero, prompt, "Confirm EzDent-i Launch", mbYesNo | mbIconQuestion | mbTopMost);
            return result == idYes;
        }

        Console.Write($"{prompt} [y/N]: ");
        var line = Console.ReadLine();
        return string.Equals(line?.Trim(), "y", StringComparison.OrdinalIgnoreCase);
    }

    private static string? SanitizeField(string? value, int maxLength, bool allowPathSeparators, out string? error)
    {
        error = null;
        if (value == null)
        {
            return null;
        }

        foreach (char c in value)
        {
            if (char.IsControl(c))
            {
                error = "Control characters are not allowed in protocol URI fields.";
                return null;
            }
        }

        var trimmed = value.Trim();
        if (trimmed.Length == 0)
        {
            return null;
        }

        if (trimmed.Length > maxLength)
        {
            error = $"Field exceeds maximum length of {maxLength} characters.";
            return null;
        }

        if (!allowPathSeparators)
        {
            foreach (char c in trimmed)
            {
                if (c == '/' || c == '\\' || c == '<' || c == '>')
                {
                    error = "Disallowed characters in identifier field.";
                    return null;
                }
            }
        }

        return trimmed;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int MessageBoxW(IntPtr hWnd, string lpText, string lpCaption, uint uType);
}
