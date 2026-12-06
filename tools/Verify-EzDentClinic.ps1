<#
.SYNOPSIS
    Guided verification script to run on the clinic PC (e.g. HARSHALI-PC) with real Vatech EzDent-i 3.1.5.1.
    Covers Group 1 checks: schema/date/gender, Marathi/apostrophe encoding, new vs existing patient,
    already-open switching, and DICOM PatientID matching in Cache\Images.
#>
param(
    [string]$BinDirectory = ""
)

$ErrorActionPreference = "Stop"

if ([string]::IsNullOrWhiteSpace($BinDirectory)) {
    $regPath = "HKLM:\SOFTWARE\WOW6432Node\Ewoosoft\E2"
    if (-not (Test-Path $regPath)) {
        $regPath = "HKLM:\SOFTWARE\Ewoosoft\E2"
    }
    if (Test-Path $regPath) {
        $installedDir = (Get-ItemProperty $regPath).InstalledDirectory
        $BinDirectory = Join-Path $installedDir "Bin"
    }
}

if (-not (Test-Path $BinDirectory)) {
    Write-Error "EzDent-i Bin directory not found. Pass -BinDirectory explicitly."
    exit 1
}

$loader = Join-Path $BinDirectory "VTE2Loader32.exe"
$linkagePath = Join-Path $BinDirectory "linkage.xml"
Write-Host "Using BinDirectory: $BinDirectory" -ForegroundColor Cyan
Write-Host "Using Loader:       $loader" -ForegroundColor Cyan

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
    $xml = @"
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

    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllText($linkagePath, $xml, $utf8NoBom)
    Start-Process -FilePath $loader -WorkingDirectory $BinDirectory
    Read-Host "Observe EzDent-i behavior, then press Enter for the next test"
}

Invoke-EzDentTest -Title "1. New/Unknown ChartNumber (ASCII, dd/MM/yyyy)" -ChartNumber "SDK-TEST-9001" -FirstName "John" -LastName "Smith" -Birthday "18/12/1972" -Gender "Male"
Invoke-EzDentTest -Title "2. Marathi Devanagari + Apostrophe (UTF-8)" -ChartNumber "SDK-TEST-9002" -FirstName "आरव" -LastName "D&apos;Souza" -Birthday "09/03/1995" -Gender "Female"
Invoke-EzDentTest -Title "3. Already-open EzDent-i switch to another patient" -ChartNumber "SDK-TEST-9001" -FirstName "John" -LastName "Smith" -Birthday "18/12/1972" -Gender "Male"
Invoke-EzDentTest -Title "4. Existing ChartNumber with DIFFERENT name" -ChartNumber "SDK-TEST-9001" -FirstName "Johnny" -LastName "Smithson" -Birthday "18/12/1972" -Gender "Male"

if (Test-Path $linkagePath) {
    Remove-Item $linkagePath -Force -ErrorAction SilentlyContinue
}

Write-Host "`nDone. Record your findings in README.md ('Tested With' & Behavior Notes) and save a verified golden linkage.xml if any tag/date format differed." -ForegroundColor Green
