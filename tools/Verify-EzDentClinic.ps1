<#
.SYNOPSIS
    Guided verification script to run on the clinic PC (e.g. HARSHALI-PC) with real Vatech EzDent-i 3.1.5.1.
    Covers Tests 1-7 plus the empty-file desktop shortcut check.
#>
param(
    [string]$BinDirectory = ""
)

$ErrorActionPreference = "Stop"

$installedDir = ""
if ([string]::IsNullOrWhiteSpace($BinDirectory)) {
    $regPath = "HKLM:\SOFTWARE\WOW6432Node\Ewoosoft\E2"
    if (-not (Test-Path $regPath)) {
        $regPath = "HKLM:\SOFTWARE\Ewoosoft\E2"
    }
    if (Test-Path $regPath) {
        $installedDir = (Get-ItemProperty $regPath).InstalledDirectory
        $BinDirectory = Join-Path $installedDir "Bin"
    }
} else {
    $installedDir = Split-Path $BinDirectory -Parent
}

if (-not (Test-Path $BinDirectory)) {
    Write-Error "EzDent-i Bin directory not found. Pass -BinDirectory explicitly."
    exit 1
}

$exportDir = "C:\xray"
$exportReg = "HKCU:\Software\Ewoosoft\E2_Export"
if (Test-Path $exportReg) {
    $rawExport = (Get-ItemProperty $exportReg -ErrorAction SilentlyContinue).ExportPath
    if (-not [string]::IsNullOrWhiteSpace($rawExport)) {
        $exportDir = $rawExport.Replace('/', '\').TrimEnd('\')
    }
}

$loader = Join-Path $BinDirectory "VTE2Loader32.exe"
$linkagePath = Join-Path $BinDirectory "linkage.xml"
$cacheImagesDir = Join-Path $installedDir "Cache\Images"

Write-Host "Using BinDirectory:  $BinDirectory" -ForegroundColor Cyan
Write-Host "Using Loader:        $loader" -ForegroundColor Cyan
Write-Host "Using ExportDir:     $exportDir" -ForegroundColor Cyan
Write-Host "Using Cache\Images:  $cacheImagesDir" -ForegroundColor Cyan

function New-LinkageXml {
    param(
        [string]$ChartNumber,
        [string]$FirstName,
        [string]$LastName,
        [string]$Birthday,
        [string]$Gender
    )

    return @"
<?xml version="1.0" encoding="utf-8"?>
<LinkageParameter>
  <Patient LastName="$LastName" FirstName="$FirstName" ChartNumber="$ChartNumber">
    <Birthday>$Birthday</Birthday>
    <Address>Clinic Test Address</Address>
    <ZipCode>411001</ZipCode>
    <Phone></Phone>
    <Mobile>+91-9999999999</Mobile>
    <SocialID></SocialID>
    <Gender>$Gender</Gender>
  </Patient>
</LinkageParameter>
"@
}

function Write-LinkageFile {
    param([string]$Content)
    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllText($linkagePath, $Content, $utf8NoBom)
}

function Invoke-EzDentTest {
    param(
        [string]$Title,
        [string]$ChartNumber,
        [string]$FirstName,
        [string]$LastName,
        [string]$Birthday,
        [string]$Gender
    )

    Write-Host "`n=== $Title ===" -ForegroundColor Yellow
    $xml = New-LinkageXml -ChartNumber $ChartNumber -FirstName $FirstName -LastName $LastName -Birthday $Birthday -Gender $Gender
    Write-LinkageFile -Content $xml
    Start-Process -FilePath $loader -WorkingDirectory $BinDirectory
    Read-Host "Observe EzDent-i behavior, then press Enter for the next test"
}

function Read-DicomPatientTags {
    param([string]$Path)

    $bytes = [System.IO.File]::ReadAllBytes($Path)
    if ($bytes.Length -lt 132) { return $null }
    $magic = [System.Text.Encoding]::ASCII.GetString($bytes, 128, 4)
    if ($magic -ne "DICM") { return $null }

    $pos = 132
    $explicitAfterMeta = $true
    $fourByteVrs = @("OB","OD","OF","OL","OW","SQ","UC","UN","UR","UT")
    $patientId = $null
    $patientName = $null

    while ($pos + 8 -le $bytes.Length) {
        $group = [BitConverter]::ToUInt16($bytes, $pos)
        $elem = [BitConverter]::ToUInt16($bytes, $pos + 2)
        $pos += 4
        if ($group -gt 0x0010) { break }

        $useExplicit = ($group -eq 0x0002) -or $explicitAfterMeta
        if ($useExplicit) {
            $vr = [System.Text.Encoding]::ASCII.GetString($bytes, $pos, 2)
            $pos += 2
            if ($fourByteVrs -contains $vr) {
                $pos += 2
                $len = [BitConverter]::ToUInt32($bytes, $pos)
                $pos += 4
            } else {
                $len = [BitConverter]::ToUInt16($bytes, $pos)
                $pos += 2
            }
        } else {
            $len = [BitConverter]::ToUInt32($bytes, $pos)
            $pos += 4
        }

        if ($len -eq 0xFFFFFFFF -or ($pos + $len) -gt $bytes.Length) { break }

        if ($group -eq 0x0002 -and $elem -eq 0x0010) {
            $ts = [System.Text.Encoding]::ASCII.GetString($bytes, $pos, $len).Trim([char]0, ' ')
            $explicitAfterMeta = ($ts -ne "1.2.840.10008.1.2")
        } elseif ($group -eq 0x0010 -and $elem -eq 0x0010) {
            $patientName = [System.Text.Encoding]::UTF8.GetString($bytes, $pos, $len).Trim([char]0, ' ')
        } elseif ($group -eq 0x0010 -and $elem -eq 0x0020) {
            $patientId = [System.Text.Encoding]::UTF8.GetString($bytes, $pos, $len).Trim([char]0, ' ')
        }
        $pos += $len
    }

    return [PSCustomObject]@{
        File        = $Path
        PatientID   = $patientId
        PatientName = $patientName
    }
}

# Tests 1-4
Invoke-EzDentTest -Title "Test 1: New/Unknown ChartNumber (ASCII, dd/MM/yyyy)" -ChartNumber "SDK-TEST-9001" -FirstName "John" -LastName "Smith" -Birthday "18/12/1972" -Gender "Male"
Invoke-EzDentTest -Title "Test 2: Marathi Devanagari + Apostrophe (UTF-8)" -ChartNumber "SDK-TEST-9002" -FirstName "आरव" -LastName "D&apos;Souza" -Birthday "09/03/1995" -Gender "Female"
Invoke-EzDentTest -Title "Test 3: Already-open EzDent-i switch to another patient" -ChartNumber "SDK-TEST-9001" -FirstName "John" -LastName "Smith" -Birthday "18/12/1972" -Gender "Male"
Invoke-EzDentTest -Title "Test 4: Existing ChartNumber with DIFFERENT name" -ChartNumber "SDK-TEST-9001" -FirstName "Johnny" -LastName "Smithson" -Birthday "18/12/1972" -Gender "Male"

# Test 5: Clean-up timing (cold start -> wait 3s -> clear linkage.xml)
Write-Host "`n=== Test 5: Cold-start clean-up timing (3 s delay before emptying linkage.xml) ===" -ForegroundColor Yellow
Read-Host "Close EzDent-i COMPLETELY first, then press Enter to launch SDK-TEST-9001 and clear after 3 seconds"
$test5Xml = New-LinkageXml -ChartNumber "SDK-TEST-9001" -FirstName "John" -LastName "Smith" -Birthday "18/12/1972" -Gender "Male"
Write-LinkageFile -Content $test5Xml
Start-Process -FilePath $loader -WorkingDirectory $BinDirectory
Start-Sleep -Seconds 3
Write-LinkageFile -Content ""
Write-Host "Emptied linkage.xml after 3 seconds." -ForegroundColor Cyan
Read-Host "Check whether EzDent-i still opened SDK-TEST-9001, then press Enter"

# Test 6: Does EzDent-i modify or delete linkage.xml?
Write-Host "`n=== Test 6: Does EzDent-i modify or delete linkage.xml? ===" -ForegroundColor Yellow
$test6Xml = New-LinkageXml -ChartNumber "SDK-TEST-9002" -FirstName "आरव" -LastName "D&apos;Souza" -Birthday "09/03/1995" -Gender "Female"
Write-LinkageFile -Content $test6Xml
Start-Process -FilePath $loader -WorkingDirectory $BinDirectory
Read-Host "Wait for EzDent-i to finish switching/loading, then press Enter to inspect linkage.xml"
if (-not (Test-Path $linkagePath)) {
    Write-Host "[RESULT] EzDent-i DELETED linkage.xml! (Important: file-only ACL without Delete cannot recreate it if deleted.)" -ForegroundColor Red
} else {
    $afterContent = [System.IO.File]::ReadAllText($linkagePath)
    if ($afterContent -eq $test6Xml) {
        Write-Host "[RESULT] linkage.xml still exists and is UNCHANGED." -ForegroundColor Green
    } else {
        Write-Host "[RESULT] linkage.xml still exists, but its content CHANGED (length $($afterContent.Length))." -ForegroundColor Yellow
    }
}

# Empty-file desktop shortcut check
Write-Host "`n=== Empty-file Desktop Shortcut Check ===" -ForegroundColor Yellow
Write-LinkageFile -Content ""
Read-Host "Close EzDent-i, double-click EzDent-i's normal desktop shortcut while linkage.xml is EMPTY, verify it starts without errors, then press Enter"

# Test 7: DICOM PatientID check
Write-Host "`n=== Test 7: DICOM PatientID check in $exportDir and $cacheImagesDir ===" -ForegroundColor Yellow
Read-Host "In EzDent-i for SDK-TEST-9001, capture/export an X-ray to $exportDir, then press Enter"
$dcmCandidates = @()
if (Test-Path $exportDir) {
    $dcmCandidates += Get-ChildItem -Path $exportDir -Filter "*.dcm" -File -ErrorAction SilentlyContinue | Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 3
}
if (Test-Path $cacheImagesDir) {
    $dcmCandidates += Get-ChildItem -Path $cacheImagesDir -Filter "*.dcm" -File -ErrorAction SilentlyContinue | Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 3
}

if ($dcmCandidates.Count -eq 0) {
    Write-Host "No .dcm files found in $exportDir or $cacheImagesDir." -ForegroundColor Red
} else {
    foreach ($dcm in $dcmCandidates) {
        $tags = Read-DicomPatientTags -Path $dcm.FullName
        if ($null -ne $tags) {
            Write-Host ("DICOM: {0} | PatientID='{1}' | PatientName='{2}'" -f $tags.File, $tags.PatientID, $tags.PatientName) -ForegroundColor Green
        } else {
            Write-Host ("Skipped non-Part10 DICOM: {0}" -f $dcm.FullName) -ForegroundColor Yellow
        }
    }
}

Write-Host "`nDone. Record Tests 1-7 results in README.md ('Tested With' table)." -ForegroundColor Green
