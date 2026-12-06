# Vatech.EzDent.Sdk

Open-source (MIT) C# .NET SDK and optional Local Bridge for integrating **Vatech EzDent-i** dental X-ray imaging software with Practice Management Systems (PMS) on Windows.

> **Disclaimer:** This project is an independent, community-maintained open-source integration library. It is **not affiliated with, endorsed by, or supported by Vatech Co., Ltd. or Ewoosoft Co., Ltd.**

---

## Tested With & Verification Status

| Check / Environment | Status | Notes |
| --- | --- | --- |
| .NET SDK `10.0.404` & `11.0.100` (`netstandard2.0`, `net48`, `net8.0`, `net10.0`) | **Verified (CI & Local Build)** | Builds with 0 warnings; all unit tests pass using mocked Registry/Process/DICOM fixtures |
| **Test 1:** `linkage.xml` schema (`dd/MM/yyyy`, `Male`/`Female`, `ChartNumber`) | **Pending Clinic Run (`HARSHALI-PC`)** | Run `tools/Verify-EzDentClinic.ps1` on EzDent-i `3.1.5.1`; schema fixture at `tests/Vatech.EzDent.Sdk.Tests/TestData/linkage.golden.xml` |
| **Test 2:** Marathi Devanagari + apostrophe (`आरव` `D'Souza`, UTF-8) | **Pending Clinic Run (`HARSHALI-PC`)** | Verify whether EzDent-i `3.1.5.1` displays UTF-8 cleanly or requires `XmlEncodingName` override |
| **Test 3:** Already-open EzDent-i switch to another patient | **Pending Clinic Run (`HARSHALI-PC`)** | Confirm `VTE2Loader32.exe` switches active patient chart while EzDent-i is already running |
| **Test 4:** Existing `ChartNumber` with differing name | **Pending Clinic Run (`HARSHALI-PC`)** | Document whether EzDent-i keeps existing name, updates it, or prompts |
| **Test 5:** Cold-start clean-up timing (empty `linkage.xml` after 3 s) | **Pending Clinic Run (`HARSHALI-PC`)** | Verify `CleanupMinimumDelayMs = 3000` is enough for cold startup; plus desktop shortcut check on empty file (`""` vs `<LinkageParameter/>`) |
| **Test 6:** Does EzDent-i alter or delete `linkage.xml`? | **Pending Clinic Run (`HARSHALI-PC`)** | Verify file-level ACL (`Read \| Write`, no `Delete`) stays intact after launch |
| **Test 7:** Exported `.dcm` `PatientID` `(0010,0020)` match | **Pending Clinic Run (`HARSHALI-PC`)** | Verify exported `.dcm` in `C:\xray` or `Cache\Images` carries `ChartNumber` |

---

## Core Capabilities (Desktop PMS / DentIQ)

1. **`DiscoverInstallation()`** (`EzDentInstallationLocator`):
   - Reads both 32-bit and 64-bit Windows Registry views (`HKLM\SOFTWARE\Ewoosoft\E2`, `HKLM\SOFTWARE\Ewoosoft\Common\FM`, `HKCU\Software\Ewoosoft\E2_Export`).
   - Supports regional folders including `EzDent-i for India` and `EzDent-i`, plus forward-slash export paths like `C:/xray`.
2. **`GrantLinkageFileAccess()` + `--grant-access`**:
   - One-time elevated step that creates `linkage.xml` (if missing) and grants `BUILTIN\Users` `Read | Write` (no `Delete`) on **`linkage.xml` only** — keeping the `Bin` folder itself protected so users cannot add or delete files next to EzDent-i's executables.
   - Daily front-desk `OpenPatientAsync()` calls overwrite `linkage.xml` as a normal standard user with **zero UAC prompts**.
3. **`OpenPatientAsync()`** (`EzDentClient`):
   - Serializes concurrent launches with an in-process `SemaphoreSlim` and named Windows `Mutex` (`Local\Vatech.EzDent.Sdk.LinkageLock`).
   - Returns immediately after starting the loader with typed `EzDentLaunchErrorCode` values (`ValidationFailed`, `EzDentNotInstalled`, `NoWriteAccess`, `LoaderStartFailed`, `Timeout`, `Cancelled`).
   - Clears `linkage.xml` in the background (emptying it instead of deleting it) after `CleanupMinimumDelayMs` (default 3000 ms) once the loader exits or `CleanupTimeoutMs` elapses — and cancels any pending cleanup automatically if a newer launch starts.
4. **`EzDentExportWatcher` + `EzDentExportMatcher`**:
   - Waits for newly exported files (e.g., `C:\xray\IS*.png`) to stop changing size and unlock exclusively before raising `ImageExported`.
   - Suppresses duplicate imports in memory and optionally persists handled paths (`ProcessedRegistryFilePath`) or moves handled files (`ArchiveSubfolderName`).
   - Attributes each exported image back to a patient with a confidence level (`High`, `Medium`, `Low`, `None`) by checking:
     1. Direct DICOM `(0010,0020)` `PatientID` (`High`)
     2. Companion `<stem>.dcm` in `Cache\Images` or `Common\FM\FMData\Files` (`High`)
     3. Known chart numbers in filename/folder (`Medium`)
     4. Most recently opened patient(s) via `OpenPatientAsync` within a configurable window (`Medium` / `Low`, returning `CandidateChartNumbers` when ambiguous).
        > **Note:** "Recently opened" matches only know about patients opened through the SDK since the application started, so staff must always confirm `Medium`/`Low` fallback matches before filing.

---

## Quick Start (WPF / Desktop C# PMS)

### 1. One-time Permission Setup (Run Once as Administrator)

```csharp
var client = new EzDentClient();
var acl = client.GrantLinkageFileAccess();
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
            // Prompt user once to run GrantLinkageFileAccess() as Administrator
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
    // High confidence -> auto-file; Medium/Low/None -> ask staff to confirm patient.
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

## Build, Test, and Publish

Prerequisites: [.NET 10 or .NET 11 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet build -c Release
dotnet test -c Release --no-build
dotnet pack src/Vatech.EzDent.Sdk/Vatech.EzDent.Sdk.csproj -c Release -o ./artifacts
```
