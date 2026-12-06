# Vatech.EzDent.Sdk

Open-source (MIT) C# .NET SDK and optional Local Bridge for integrating **Vatech EzDent-i** dental X-ray imaging software with Practice Management Systems (PMS) on Windows.

> **Disclaimer:** This project is an independent, community-maintained open-source integration library. It is **not affiliated with, endorsed by, or supported by Vatech Co., Ltd. or Ewoosoft Co., Ltd.**

---

## Tested With & Verification Status

| Component / Environment | Status | Notes |
| --- | --- | --- |
| .NET SDK `10.0.404` & `11.0.100` (`netstandard2.0`, `net48`, `net8.0`, `net10.0`) | **Verified (CI & Local Build)** | Builds with 0 warnings; all unit tests pass using mocked Registry/Process/DICOM fixtures |
| `linkage.xml` schema (`<LinkageParameter><Patient ...>`) | **Schema Reference / Pending Clinic Run** | Golden fixture at `tests/Vatech.EzDent.Sdk.Tests/TestData/linkage.golden.xml`; run `tools/Verify-EzDentClinic.ps1` on `HARSHALI-PC` to confirm on EzDent-i `3.1.5.1` |
| EzDent-i for India `3.1.5.1` (`HARSHALI-PC`, Windows 11 Pro) | **Pending On-Device Clinic Test** | Paths & registry layout modeled directly from `HARSHALI-PC` inspection; verify Marathi/Devanagari encoding, `D'Souza` apostrophe, unknown `ChartNumber` creation, and already-open switching via `tools/Verify-EzDentClinic.ps1` |

---

## Core Capabilities (Desktop PMS / DentIQ)

1. **`DiscoverInstallation()`** (`EzDentInstallationLocator`):
   - Reads both 32-bit and 64-bit Windows Registry views (`HKLM\SOFTWARE\Ewoosoft\E2`, `HKLM\SOFTWARE\Ewoosoft\Common\FM`, `HKCU\Software\Ewoosoft\E2_Export`).
   - Supports regional folders including `EzDent-i for India` and `EzDent-i`, plus forward-slash export paths like `C:/xray`.
2. **`GrantBinFolderAccess()` + `--grant-access`**:
   - One-time elevated step that grants `BUILTIN\Users` `Modify` permission on the `Bin` folder only.
   - Daily front-desk `OpenPatientAsync()` calls run as a normal standard user with **zero UAC prompts**.
3. **`OpenPatientAsync()`** (`EzDentClient`):
   - Serializes concurrent launches with an in-process `SemaphoreSlim` and named Windows `Mutex` so rapid clicks never overwrite each other's `linkage.xml`.
   - Returns typed `EzDentLaunchErrorCode` values (`ValidationFailed`, `EzDentNotInstalled`, `NoWriteAccess`, `LoaderStartFailed`, `Timeout`, `Cancelled`).
   - Waits until the loader process exits or deletes `linkage.xml` (bounded by `CleanupTimeoutMs`) before cleaning up `linkage.xml`.
4. **`EzDentExportWatcher` + `EzDentExportMatcher`**:
   - Waits for newly exported files (e.g., `C:\xray\IS*.png`) to stop changing size and unlock exclusively before raising `ImageExported`.
   - Suppresses duplicate imports in memory and optionally persists handled paths (`ProcessedRegistryFilePath`) or moves handled files (`ArchiveSubfolderName`).
   - Attributes each exported image back to a patient with a confidence level (`High`, `Medium`, `Low`, `None`) by checking:
     1. Direct DICOM `(0010,0020)` `PatientID` (`High`)
     2. Companion `<stem>.dcm` in `Cache\Images` or `Common\FM\FMData\Files` (`High`)
     3. Known chart numbers in filename/folder (`Medium`)
     4. Most recently opened patient(s) via `OpenPatientAsync` within a configurable window (`Medium` / `Low`, returning `CandidateChartNumbers` when ambiguous)

---

## Quick Start (WPF / Desktop C# PMS)

### 1. One-time Permission Setup (Run Once as Administrator)

```csharp
var client = new EzDentClient();
var acl = client.GrantBinFolderAccess();
if (!acl.Success)
{
    MessageBox.Show(acl.Message);
}
```

Or via the CLI helper (prompts UAC once if needed):

```powershell
Vatech.EzDent.LocalBridge.exe --grant-access
```

### 2. Discover & Open Patient (No Admin Prompt)

```csharp
using Vatech.EzDent.Sdk.Models;
using Vatech.EzDent.Sdk.Services;

var client = new EzDentClient();
var install = client.DiscoverInstallation();

var result = await client.OpenPatientAsync(new EzDentPatient
{
    ChartNumber = "P-1001",
    FirstName = "Aarav",
    LastName = "D'Souza",
    Birthday = new DateTime(1992, 5, 14),
    Gender = EzDentGender.Male,
    Mobile = "+91-9876543210"
});

if (!result.Success)
{
    switch (result.ErrorCode)
    {
        case EzDentLaunchErrorCode.NoWriteAccess:
            // Prompt user once to grant Bin folder write access
            break;
        case EzDentLaunchErrorCode.EzDentNotInstalled:
            // Show EzDent-i not found message
            break;
        case EzDentLaunchErrorCode.LoaderStartFailed:
            // Report loader failure
            break;
    }
}
```

### 3. Watch Export Folder & Match Images to Patients

```csharp
var matcher = new EzDentExportMatcher(client);

using var watcher = new EzDentExportWatcher(new EzDentExportWatcherOptions
{
    ExportDirectory = install.ExportDirectory, // Or explicit path for Windows Services (avoids HKCU dependency)
    ProcessedRegistryFilePath = Path.Combine(appDataDir, "processed-exports.log"),
    PatientMatcher = matcher
});

watcher.ImageExported += (sender, e) =>
{
    // e.PatientMatch.Confidence == High / Medium / Low / None
    // e.PatientMatch.ChartNumber -> matched patient chart number
};
watcher.Start();
```

---

## Optional Local Bridge (Web Frontends Only)

Desktop apps (like DentIQ WPF) should call `Vatech.EzDent.Sdk` directly without running `Vatech.EzDent.LocalBridge`.

For browser-based PMS frontends, `Vatech.EzDent.LocalBridge` binds strictly to `http://127.0.0.1:47892` with **secure-by-default** settings:
- **No wildcard CORS (`*`):** Cross-origin browser calls are blocked until exact PMS origins are configured in `Bridge:AllowedOrigins`.
- **Mandatory pairing token (`X-Bridge-Api-Key`):** If `Bridge:ApiKey` is blank, a 256-bit token is automatically generated in `%LocalAppData%\Vatech.EzDent.LocalBridge\pairing-token.txt`.
- **Export endpoints off by default:** `/api/exports/recent` and `/api/exports/file` return `403 Forbidden` unless `Bridge:EnableExportEndpoints` is set to `true`.
- **Chrome Private Network Access (PNA):** Emits `Access-Control-Allow-Private-Network: true` on `OPTIONS` preflight requests only for origins listed in `Bridge:AllowedOrigins`.
- **Safe `vatech-ezdent://` handling:** Validates every field, rejects control characters/unknown parameters, and requires explicit user confirmation before launching.
- **PHI-free logging & startup:** Logs never include patient names or demographics. Use `--install-startup` on the published `.exe` (never `dotnet run`) to launch at Windows sign-in.

---

## Clinic PC Verification Checklist (`HARSHALI-PC`)

Run [Verify-EzDentClinic.ps1](tools/Verify-EzDentClinic.ps1) on the clinic laptop with EzDent-i `3.1.5.1` installed to verify and record:
1. Element names, `dd/MM/yyyy` date format, `Male`/`Female`, and `ChartNumber` matching.
2. Marathi/Hindi Devanagari characters and apostrophes (`D'Souza`) rendering without garbling.
3. Unknown `ChartNumber` creation vs existing `ChartNumber` with a differing name.
4. Second launch behavior when EzDent-i is already open.

---

## Build, Test, and Publish

Prerequisites: [.NET 10 or .NET 11 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet build -c Release
dotnet test -c Release --no-build
dotnet pack src/Vatech.EzDent.Sdk/Vatech.EzDent.Sdk.csproj -c Release -o ./artifacts
```
