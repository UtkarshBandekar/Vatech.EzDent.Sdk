using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http.Json;
using Vatech.EzDent.LocalBridge;
using Vatech.EzDent.Sdk.Models;
using Vatech.EzDent.Sdk.Services;

// Support CLI utility modes: --register-uri, --unregister-uri, --uri "vatech-ezdent://open?..."
if (args.Contains("--register-uri", StringComparer.OrdinalIgnoreCase))
{
    var exePath = Environment.ProcessPath ?? AppContext.BaseDirectory;
    UriProtocolRegistrar.Register(exePath);
    Console.WriteLine($"Registered '{UriProtocolRegistrar.SchemeName}://' URI protocol for '{exePath}'.");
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

var builder = WebApplication.CreateBuilder(args);

var listenUrl = builder.Configuration["Bridge:ListenUrl"] ?? "http://127.0.0.1:47892";
var allowedOrigins = builder.Configuration.GetSection("Bridge:AllowedOrigins").Get<string[]>() ?? new[] { "*" };
var configuredApiKey = builder.Configuration["Bridge:ApiKey"];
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
        if (allowedOrigins.Contains("*"))
        {
            policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod();
        }
        else
        {
            policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod();
        }
    });
});

builder.Services.AddSingleton<IEzDentClient, EzDentClient>();

var app = builder.Build();
app.UseCors();

// Optional API key middleware when Bridge:ApiKey is configured
if (!string.IsNullOrWhiteSpace(configuredApiKey))
{
    app.Use(async (context, next) =>
    {
        if (!string.Equals(context.Request.Path.Value, "/health", StringComparison.OrdinalIgnoreCase))
        {
            if (!context.Request.Headers.TryGetValue("X-Bridge-Api-Key", out var provided) ||
                !string.Equals(provided.ToString(), configuredApiKey, StringComparison.Ordinal))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                await context.Response.WriteAsJsonAsync(new { error = "Invalid or missing X-Bridge-Api-Key header." });
                return;
            }
        }

        await next();
    });
}

app.MapGet("/health", (IEzDentClient client) =>
{
    var install = client.DiscoverInstallation();
    return Results.Ok(new
    {
        status = "ok",
        installed = install.IsInstalled,
        version = install.Version?.ToString(),
        rootDirectory = install.RootDirectory,
        binDirectory = install.BinDirectory,
        preferredLoaderPath = install.PreferredLoaderPath,
        exportDirectory = install.ExportDirectory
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
    return result.Success ? Results.Ok(result) : Results.BadRequest(result);
});

app.MapGet("/api/exports/recent", (int? count, IEzDentClient client) =>
{
    var install = client.DiscoverInstallation();
    if (string.IsNullOrWhiteSpace(install.ExportDirectory) || !Directory.Exists(install.ExportDirectory))
    {
        return Results.Ok(new { exportDirectory = install.ExportDirectory, files = Array.Empty<object>() });
    }

    using var watcher = new EzDentExportWatcher(install.ExportDirectory);
    var files = watcher.GetRecentExports(Math.Clamp(count ?? 20, 1, 100))
        .Select(f => new
        {
            fileName = f.Name,
            sizeBytes = f.Length,
            lastWriteTimeUtc = f.LastWriteTimeUtc
        });

    return Results.Ok(new { exportDirectory = install.ExportDirectory, files });
});

app.MapGet("/api/exports/file", (string name, IEzDentClient client) =>
{
    var install = client.DiscoverInstallation();
    if (string.IsNullOrWhiteSpace(install.ExportDirectory))
    {
        return Results.NotFound(new { error = "EzDent-i export directory is not configured." });
    }

    var safeFileName = Path.GetFileName(name);
    var fullPath = Path.Combine(install.ExportDirectory, safeFileName);
    if (!File.Exists(fullPath))
    {
        return Results.NotFound(new { error = $"File '{safeFileName}' was not found." });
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
app.Run();

static async Task HandleProtocolUriAsync(string rawUri)
{
    if (!Uri.TryCreate(rawUri, UriKind.Absolute, out var uri))
    {
        Console.Error.WriteLine($"Invalid URI: {rawUri}");
        return;
    }

    var query = System.Web.HttpUtility.ParseQueryString(uri.Query);
    DateTime? dob = DateTime.TryParse(query["dob"], out var parsedDob) ? parsedDob : null;
    Enum.TryParse<EzDentGender>(query["gender"], ignoreCase: true, out var gender);

    var patient = new EzDentPatient
    {
        ChartNumber = query["chartNumber"] ?? string.Empty,
        FirstName = query["firstName"] ?? string.Empty,
        LastName = query["lastName"] ?? string.Empty,
        Birthday = dob,
        Gender = gender,
        Phone = query["phone"],
        Mobile = query["mobile"],
        Address = query["address"]
    };

    var client = new EzDentClient();
    var result = await client.OpenPatientAsync(patient, new EzDentLaunchOptions
    {
        CleanupLinkageXmlAfterLaunch = true
    });

    if (!result.Success)
    {
        Console.Error.WriteLine(result.ErrorMessage);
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
