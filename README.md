# Vatech.EzDent.Sdk

Open-source (MIT) C# .NET SDK and Local Bridge for integrating **Vatech EzDent-i** dental X-ray imaging software with Practice Management Systems (PMS) that have **WPF desktop** and/or **Web** frontends.

## How EzDent-i Integration Works

Vatech EzDent-i integrates with third-party PMS applications via a local XML file bridge (`linkage.xml`) and bundled loader executables:

1. **Discovery:** Auto-locates EzDent-i from the Windows Registry:
   - `HKLM\SOFTWARE\Ewoosoft\E2\InstalledDirectory` (supporting 32-bit/64-bit views and regional folders such as `C:\Program Files (x86)\VATECH\EzDent-i for India` as well as `EzDent-i`)
   - `HKCU\Software\Ewoosoft\E2_Export\ExportPath` (e.g., `C:\xray`)
2. **XML Bridge (`linkage.xml`):** Writes `<LinkageParameter><Patient ...>` into the EzDent-i `Bin` folder.
3. **Loader Launch:** Starts the appropriate Vatech loader:
   - `VTE2Loader32.exe` (EzDent-i v3.0.0+)
   - `VTE2Loader_ReqAdmin32.exe` (elevated UAC loader)
   - `VTEzDent-iLoader32.exe` (legacy v2.3.6 and older)
   - `VTEzBridge32.exe` (when selected via `EzDentLoaderKind.BridgeExecutable`)
4. **Export Watcher:** Optionally monitors EzDent-i's `ExportPath` (e.g., `C:\xray`) for newly exported `.png` / `.dcm` images so your PMS can attach them back to the patient record.

## Repository Layout

| Project / Folder | Purpose |
| --- | --- |
| `src/Vatech.EzDent.Sdk` | Reusable NuGet SDK (`netstandard2.0`, `net48`, `net8.0`) for WPF, WinForms, Console, and backend services |
| `src/Vatech.EzDent.LocalBridge` | Local Windows HTTP (`http://127.0.0.1:47892`) + `vatech-ezdent://` URI bridge for **Web frontends** |
| `samples/Vatech.EzDent.Sample.Wpf` | Sample WPF desktop PMS window |
| `samples/web-client` | Sample JavaScript client (`vatech-ezdent-bridge.js`) and HTML demo page |
| `tests/Vatech.EzDent.Sdk.Tests` | xUnit unit tests |

---

## 1. Using the SDK in Your WPF Application

Install or reference `Vatech.EzDent.Sdk`:

```csharp
using Vatech.EzDent.Sdk.Models;
using Vatech.EzDent.Sdk.Services;

var client = new EzDentClient();

var patient = new EzDentPatient
{
    ChartNumber = "P-1001",
    FirstName = "Aarav",
    LastName = "Sharma",
    Birthday = new DateTime(1992, 5, 14),
    Gender = EzDentGender.Male,
    Mobile = "+91-9876543210",
    Address = "Clinic Road"
};

var result = await client.OpenPatientAsync(patient, new EzDentLaunchOptions
{
    CleanupLinkageXmlAfterLaunch = true
});

if (!result.Success)
{
    MessageBox.Show(result.ErrorMessage);
}
```

### Watching for Exported X-Rays (`C:\xray`)

```csharp
using var watcher = new EzDentExportWatcher(); // Reads HKCU\Software\Ewoosoft\E2_Export\ExportPath
watcher.ImageExported += (sender, e) =>
{
    // e.FilePath -> e.g. C:\xray\IS20261030_120336_7188_57355894.png
};
watcher.Start();
```

---

## 2. Using the SDK with Your Web Frontend

Browsers cannot write `linkage.xml` into `C:\Program Files (x86)\VATECH\...` or execute `VTE2Loader32.exe` directly. Run `Vatech.EzDent.LocalBridge` on the X-ray clinic laptop (just like alpinDent's helper or Dentrix Ascend's Acquisition Agent):

1. Start the local bridge on the clinic laptop:
   ```powershell
   dotnet run --project src/Vatech.EzDent.LocalBridge
   ```
   It listens on `http://127.0.0.1:47892` (configure `AllowedOrigins` and `ApiKey` in `appsettings.json` for production).

2. From your Web PMS frontend (React, Blazor, Angular, or plain JS):
   ```js
   import { EzDentWebBridgeClient } from "./vatech-ezdent-bridge.js";

   const bridge = new EzDentWebBridgeClient({ baseUrl: "http://127.0.0.1:47892" });
   await bridge.openPatient({
     chartNumber: "P-1001",
     firstName: "Aarav",
     lastName: "Sharma",
     birthday: "1992-05-14",
     gender: "Male",
     mobile: "+91-9876543210"
   });
   ```

### Optional Custom URI Protocol (`vatech-ezdent://`)

If you prefer launching without keeping a background HTTP server open:

```powershell
Vatech.EzDent.LocalBridge.exe --register-uri
```

---

## 3. Windows Permissions Note (Important on Windows 11)

Because Vatech installs into `C:\Program Files (x86)\VATECH\EzDent-i for India\Bin\`, standard non-admin Windows users may get `UnauthorizedAccessException` when writing `linkage.xml` there. Either:
- Grant `Modify` permission to `Users` on `C:\Program Files (x86)\VATECH\EzDent-i for India\Bin`, **or**
- Set `RunAsAdministrator = true` / `LoaderKind = EzDentLoaderKind.AdminLoader`, or run your WPF app / `Vatech.EzDent.LocalBridge` as Administrator (same requirement noted in Vatech's Dentrix Ascend FAQ).

---

## 4. Build, Test, and Publish Free to NuGet

Prerequisites: [.NET 10 or .NET 11 SDK](https://dotnet.microsoft.com/download) (also builds `netstandard2.0`, `net48`, `net8.0`, and `net10.0` NuGet targets).

```powershell
# Restore & test
dotnet test

# Create NuGet package (.nupkg + .snupkg)
dotnet pack src/Vatech.EzDent.Sdk/Vatech.EzDent.Sdk.csproj -c Release -o ./artifacts

# Publish to NuGet.org
dotnet nuget push ./artifacts/Vatech.EzDent.Sdk.1.0.0.nupkg --api-key <YOUR_NUGET_API_KEY> --source https://api.nuget.org/v3/index.json
```
