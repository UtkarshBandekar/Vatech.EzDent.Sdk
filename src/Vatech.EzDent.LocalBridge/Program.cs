using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Win32;
using Vatech.EzDent.LocalBridge;
using Vatech.EzDent.Sdk.Models;
using Vatech.EzDent.Sdk.Security;
using Vatech.EzDent.Sdk.Services;

// 1. One-time elevated Bin ACL setup: --grant-access [--bin "C:\...\Bin"]
if (args.Contains("--grant-access", StringComparer.OrdinalIgnoreCase))
{
    var binOverride = GetArgValue(args, "--bin");

    if (OperatingSystem.IsWindows() && !EzDentPermissions.IsCurrentProcessElevated())
    {
        if (args.Contains("--elevated", StringComparer.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine("Elevation failed; run from an Administrator prompt.");
            Environment.ExitCode = 1;
            return;
        }

        var exePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exePath))
        {
            Console.Error.WriteLine("Unable to determine executable path for elevation.");
            Environment.ExitCode = 1;
            return;
        }

        var relaunchArgs = "--grant-access --elevated" +
                           (!string.IsNullOrWhiteSpace(binOverride) ? $" --bin \"{binOverride}\"" : string.Empty);

        try
        {
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = relaunchArgs,
                UseShellExecute = true,
                Verb = "runas"
            });
            proc?.WaitForExit();
            Environment.ExitCode = proc?.ExitCode ?? 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"UAC elevation was cancelled or failed: {ex.Message}");
            Environment.ExitCode = 1;
        }

        return;
    }

    var aclResult = EzDentPermissions.GrantLinkageFileAccess(binOverride);
    Console.WriteLine(aclResult.Message);
    Environment.ExitCode = aclResult.Success ? 0 : 1;
    return;
}

// 2. Windows Startup registration (per-user HKCU Run key, runs compiled exe rather than dotnet run)
if (args.Contains("--install-startup", StringComparer.OrdinalIgnoreCase))
{
    InstallStartupEntry();
    return;
}

if (args.Contains("--uninstall-startup", StringComparer.OrdinalIgnoreCase))
{
    UninstallStartupEntry();
    return;
}

// 3. Optional URI protocol registration / invocation
if (args.Contains("--register-uri", StringComparer.OrdinalIgnoreCase))
{
    var exePath = Environment.ProcessPath ?? AppContext.BaseDirectory;
    UriProtocolRegistrar.Register(exePath);
    Console.WriteLine($"Registered '{UriProtocolRegistrar.SchemeName}://' URI protocol.");
    return;
}

if (args.Contains("--unregister-uri", StringComparer.OrdinalIgnoreCase))
{
    UriProtocolRegistrar.Unregister();
    Console.WriteLine($"Unregistered '{UriProtocolRegistrar.SchemeName}://' URI protocol.");
    return;
}

var uriArgIndex = Array.FindIndex(args, a => string.Equals(a, "--uri", StringComparison.OrdinalIgnoreCase));
if (uriArgIndex >= 0 && uriArgIndex + 1 < args.Length)
{
    await HandleProtocolUriAsync(args[uriArgIndex + 1]);
    return;
}

// 4. Local HTTP Bridge Server (secure by default)
var builder = WebApplication.CreateBuilder(args);

var listenUrl = builder.Configuration["Bridge:ListenUrl"] ?? "http://127.0.0.1:47892";
var allowedOrigins = (builder.Configuration.GetSection("Bridge:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>())
    .Where(o => !string.IsNullOrWhiteSpace(o) && !string.Equals(o.Trim(), "*", StringComparison.Ordinal))
    .Select(o => o.Trim().TrimEnd('/'))
    .Distinct(StringComparer.OrdinalIgnoreCase)
    .ToArray();

var pairingToken = ResolveOrCreatePairingToken(builder.Configuration["Bridge:ApiKey"]);
var enableExportEndpoints = builder.Configuration.GetValue("Bridge:EnableExportEndpoints", false);
var explicitExportDirectory = builder.Configuration["Bridge:ExplicitExportDirectory"];
var defaultBirthdayFormat = builder.Configuration["Bridge:DefaultBirthdayFormat"] ?? "dd/MM/yyyy";
var defaultCleanup = builder.Configuration.GetValue("Bridge:CleanupLinkageXmlAfterLaunch", true);

builder.WebHost.UseUrls(listenUrl);

builder.Services.Configure<JsonOptions>(opts =>
{
    opts.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        if (allowedOrigins.Length > 0)
        {
            policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod();
        }
    });
});

builder.Services.AddSingleton<IEzDentClient, EzDentClient>();

var app = builder.Build();
var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Vatech.EzDent.LocalBridge");

// Enforce explicit origin & Chrome Private Network Access (PNA) preflight rules ONLY for configured allowedOrigins.
app.Use(async (context, next) =>
{
    var origin = context.Request.Headers.Origin.ToString().TrimEnd('/');
    if (!string.IsNullOrEmpty(origin))
    {
        bool originAllowed = allowedOrigins.Contains(origin, StringComparer.OrdinalIgnoreCase);
        if (!originAllowed)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new { error = "Origin is not in Bridge:AllowedOrigins." });
            return;
        }

        if (HttpMethods.IsOptions(context.Request.Method) &&
            string.Equals(context.Request.Headers["Access-Control-Request-Private-Network"], "true", StringComparison.OrdinalIgnoreCase))
        {
            context.Response.Headers["Access-Control-Allow-Private-Network"] = "true";
        }
    }

    await next();
});

app.UseCors();

// Mandatory pairing token / API key authentication for all endpoints except unprivileged /health ping.
app.Use(async (context, next) =>
{
    if (!string.Equals(context.Request.Path.Value, "/health", StringComparison.OrdinalIgnoreCase) &&
        !HttpMethods.IsOptions(context.Request.Method))
    {
        if (!context.Request.Headers.TryGetValue("X-Bridge-Api-Key", out var provided) ||
            !FixedTimeEquals(provided.ToString(), pairingToken.Token))
        {
            logger.LogWarning("Rejected unauthorized request to {Path}", context.Request.Path.Value);
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync(new { error = "Invalid or missing X-Bridge-Api-Key header." });
            return;
        }
    }

    await next();
});

app.MapGet("/health", (IEzDentClient client) =>
{
    var install = client.DiscoverInstallation();
    return Results.Ok(new
    {
        status = "ok",
        installed = install.IsInstalled,
        version = install.Version?.ToString()
    });
});

app.MapPost("/api/patients/open", async (OpenPatientRequest request, IEzDentClient client, CancellationToken ct) =>
{
    var patient = new EzDentPatient
    {
        ChartNumber = request.ChartNumber ?? string.Empty,
        FirstName = request.FirstName ?? string.Empty,
        LastName = request.LastName ?? string.Empty,
        Birthday = request.Birthday,
        Gender = request.Gender,
        Address = request.Address,
        ZipCode = request.ZipCode,
        Phone = request.Phone,
        Mobile = request.Mobile,
        SocialId = request.SocialId
    };

    var options = new EzDentLaunchOptions
    {
        LoaderKind = request.LoaderKind ?? EzDentLoaderKind.Auto,
        BirthdayFormat = string.IsNullOrWhiteSpace(request.BirthdayFormat) ? defaultBirthdayFormat : request.BirthdayFormat!,
        RunAsAdministrator = request.RunAsAdministrator ?? false,
        CleanupLinkageXmlAfterLaunch = request.CleanupLinkageXmlAfterLaunch ?? defaultCleanup
    };

    var result = await client.OpenPatientAsync(patient, options, ct);

    // Log status and error code only — never log patient names or demographics.
    logger.LogInformation("OpenPatient completed: Success={Success}, ErrorCode={ErrorCode}", result.Success, result.ErrorCode);

    return result.Success ? Results.Ok(result) : Results.BadRequest(result);
});

app.MapGet("/api/exports/recent", (int? count, IEzDentClient client) =>
{
    if (!enableExportEndpoints)
    {
        return Results.StatusCode(StatusCodes.Status403Forbidden);
    }

    var exportDir = !string.IsNullOrWhiteSpace(explicitExportDirectory)
        ? explicitExportDirectory
        : client.DiscoverInstallation().ExportDirectory;

    if (string.IsNullOrWhiteSpace(exportDir) || !Directory.Exists(exportDir))
    {
        return Results.Ok(new { files = Array.Empty<object>() });
    }

    using var watcher = new EzDentExportWatcher(exportDir);
    var files = watcher.GetRecentExports(Math.Clamp(count ?? 20, 1, 100))
        .Select(f => new
        {
            fileName = f.Name,
            sizeBytes = f.Length,
            lastWriteTimeUtc = f.LastWriteTimeUtc
        });

    return Results.Ok(new { files });
});

app.MapGet("/api/exports/file", (string name, IEzDentClient client) =>
{
    if (!enableExportEndpoints)
    {
        return Results.StatusCode(StatusCodes.Status403Forbidden);
    }

    var exportDir = !string.IsNullOrWhiteSpace(explicitExportDirectory)
        ? explicitExportDirectory
        : client.DiscoverInstallation().ExportDirectory;

    if (string.IsNullOrWhiteSpace(exportDir))
    {
        return Results.NotFound(new { error = "EzDent-i export directory is not configured." });
    }

    var safeFileName = Path.GetFileName(name);
    var fullPath = Path.Combine(exportDir, safeFileName);
    if (!File.Exists(fullPath))
    {
        return Results.NotFound(new { error = "Requested export file was not found." });
    }

    var ext = Path.GetExtension(safeFileName).ToLowerInvariant();
    var contentType = ext switch
    {
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".bmp" => "image/bmp",
        ".tif" or ".tiff" => "image/tiff",
        ".dcm" => "application/dicom",
        _ => "application/octet-stream"
    };

    return Results.File(fullPath, contentType, safeFileName);
});

Console.WriteLine($"Vatech EzDent-i Local Bridge listening on {listenUrl}");
Console.WriteLine($"AllowedOrigins configured: {(allowedOrigins.Length == 0 ? "(none - cross-origin browser requests blocked)" : string.Join(", ", allowedOrigins))}");
Console.WriteLine($"Export endpoints enabled: {enableExportEndpoints}");
Console.WriteLine($"Pairing token file: {pairingToken.TokenFilePath ?? "(configured in appsettings.json)"}");
app.Run();

static (string Token, string? TokenFilePath) ResolveOrCreatePairingToken(string? configuredKey)
{
    if (!string.IsNullOrWhiteSpace(configuredKey))
    {
        return (configuredKey.Trim(), null);
    }

    var dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Vatech.EzDent.LocalBridge");
    Directory.CreateDirectory(dir);
    var tokenFile = Path.Combine(dir, "pairing-token.txt");

    if (File.Exists(tokenFile))
    {
        var existing = File.ReadAllText(tokenFile).Trim();
        if (!string.IsNullOrWhiteSpace(existing))
        {
            return (existing, tokenFile);
        }
    }

    var bytes = RandomNumberGenerator.GetBytes(32);
    var generated = Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    File.WriteAllText(tokenFile, generated);
    return (generated, tokenFile);
}

static bool FixedTimeEquals(string a, string b)
{
    var left = Encoding.UTF8.GetBytes(a);
    var right = Encoding.UTF8.GetBytes(b);
    return CryptographicOperations.FixedTimeEquals(left, right);
}

static string? GetArgValue(string[] args, string flag)
{
    var idx = Array.FindIndex(args, a => string.Equals(a, flag, StringComparison.OrdinalIgnoreCase));
    return (idx >= 0 && idx + 1 < args.Length) ? args[idx + 1] : null;
}

static void InstallStartupEntry()
{
    if (!OperatingSystem.IsWindows())
    {
        Console.Error.WriteLine("Startup registration is only supported on Windows.");
        return;
    }

    var exePath = Environment.ProcessPath;
    if (string.IsNullOrWhiteSpace(exePath) || exePath.EndsWith("dotnet.exe", StringComparison.OrdinalIgnoreCase))
    {
        Console.Error.WriteLine("Publish/build Vatech.EzDent.LocalBridge.exe first; do not register 'dotnet run' at startup.");
        Environment.ExitCode = 1;
        return;
    }

    using var runKey = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
    runKey.SetValue("VatechEzDentLocalBridge", $"\"{exePath}\"");
    Console.WriteLine($"Registered Windows startup entry for '{exePath}'.");
}

static void UninstallStartupEntry()
{
    if (!OperatingSystem.IsWindows())
    {
        return;
    }

    using var runKey = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: true);
    runKey?.DeleteValue("VatechEzDentLocalBridge", throwOnMissingValue: false);
    Console.WriteLine("Removed Windows startup entry.");
}

static async Task HandleProtocolUriAsync(string rawUri)
{
    if (!UriProtocolHandler.TryParseAndValidate(rawUri, out var patient, out var validationError) || patient == null)
    {
        Console.Error.WriteLine($"Rejected protocol URI: {validationError}");
        Environment.ExitCode = 1;
        return;
    }

    if (!UriProtocolHandler.ConfirmLaunch(patient))
    {
        Console.WriteLine("EzDent-i launch cancelled by user.");
        return;
    }

    var client = new EzDentClient();
    var result = await client.OpenPatientAsync(patient, new EzDentLaunchOptions
    {
        CleanupLinkageXmlAfterLaunch = true
    });

    if (!result.Success)
    {
        Console.Error.WriteLine($"Launch failed ({result.ErrorCode}): {result.ErrorMessage}");
        Environment.ExitCode = 1;
    }
}

public sealed class OpenPatientRequest
{
    public string? ChartNumber { get; set; }
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public DateTime? Birthday { get; set; }
    public EzDentGender Gender { get; set; } = EzDentGender.Unknown;
    public string? Address { get; set; }
    public string? ZipCode { get; set; }
    public string? Phone { get; set; }
    public string? Mobile { get; set; }
    public string? SocialId { get; set; }
    public EzDentLoaderKind? LoaderKind { get; set; }
    public string? BirthdayFormat { get; set; }
    public bool? RunAsAdministrator { get; set; }
    public bool? CleanupLinkageXmlAfterLaunch { get; set; }
}
