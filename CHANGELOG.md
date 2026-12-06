# Changelog

All notable changes to **Vatech.EzDent.Sdk** are documented in this file.

## [1.1.0] - 2026-12-06

### Added
- **One-time file-level permission setup:** Added `EzDentPermissions.GrantLinkageFileAccess()` / `IEzDentClient.GrantLinkageFileAccess()` and `Vatech.EzDent.LocalBridge.exe --grant-access` (self-elevates once via UAC to create `linkage.xml` if needed and grant `Users` `Read | Write` without `Delete` on `linkage.xml` only, keeping the `Bin` folder protected). Kept `GrantBinFolderAccess()` as `[Obsolete]` alias.
- **Structured launch error codes:** Added `EzDentLaunchErrorCode` (`ValidationFailed`, `EzDentNotInstalled`, `NoWriteAccess`, `LoaderStartFailed`, `Timeout`, `Cancelled`, `UnexpectedError`) on `EzDentLaunchResult`.
- **Non-blocking launch & background PHI cleanup:** Serialized concurrent `OpenPatientAsync` calls via `SemaphoreSlim` + named Windows `Mutex` (`Local\Vatech.EzDent.Sdk.LinkageLock`). `OpenPatientAsync` now returns immediately after launching the loader and clears (`ClearLinkageXml` / `TryClearFile`, overwriting instead of deleting) `linkage.xml` in the background after at least `CleanupMinimumDelayMs` (default 3000 ms), cancelling any pending cleanup when a new launch starts. Kept `DeleteLinkageXml()` as `[Obsolete]` alias.
- **Export-to-patient attribution:** Added zero-dependency `DicomMetadataReader` (reads DICOM `(0010,0020)` `PatientID` & `(0010,0010)` `PatientName`) and `EzDentExportMatcher` with `ExportMatchConfidence` (`High`, `Medium`, `Low`, `None`) across direct `.dcm` files, companion `.dcm` files in `Cache\Images` / `FMData`, filename patterns, and recently opened patients.
- **Reliable export watcher:** Updated `EzDentExportWatcher` to wait until files stop growing and unlock exclusively before firing `ImageExported`, deduplicate already-processed files in memory and via optional `ProcessedRegistryFilePath` / `ArchiveSubfolderName`, and accept explicit `ExportDirectory` values (including forward-slash paths like `C:/xray`).
- **Hardened LocalBridge security:** Removed `*` from `AllowedOrigins` (deny cross-origin by default), made `X-Bridge-Api-Key` pairing token mandatory (auto-generated into `%LocalAppData%\Vatech.EzDent.LocalBridge\pairing-token.txt` if omitted), disabled `/api/exports/*` endpoints by default (`EnableExportEndpoints: false`), implemented strict Chrome Private Network Access (`Access-Control-Allow-Private-Network: true`) for allowed origins only, added strict `vatech-ezdent://` validation + interactive confirmation prompt (`UriProtocolHandler`), removed PHI from logs, and added `--install-startup` / `--uninstall-startup`.
- **Packaging & verification:** Enabled built-in .NET SDK SourceLink metadata + `.snupkg` symbols, added `tests/Vatech.EzDent.Sdk.Tests/TestData/linkage.golden.xml`, `tools/Verify-EzDentClinic.ps1` (Tests 1–7 + empty-file shortcut check), and expanded unit tests covering 32/64-bit registry views, India-edition folder discovery, Marathi/apostrophe UTF-8 XML, forward-slash paths, write-access failure, concurrency, background cleanup cancellation, DICOM/recent-patient matching, and URI protocol validation.

## [1.0.0] - 2026-12-02

### Added
- Initial open-source release of `Vatech.EzDent.Sdk`, `Vatech.EzDent.LocalBridge`, WPF and Web samples, and unit tests.
