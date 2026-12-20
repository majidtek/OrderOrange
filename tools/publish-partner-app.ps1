<#
.SYNOPSIS
  Publishes a new OrderOrange Partner app (OrderOrange.PartnerApp) build: copies the Android APK
  or the Windows setup (or zip) into the prod and staging till folders and rewrites the
  platform's manifest (partner-android.json / partner-windows.json: file, version, sha256,
  notes), so partner Settings offers the download and installed apps see the update
  (api/till/partner/{android|windows}/version|download).

.DESCRIPTION
  Before anything is copied the build's own version stamp is read and compared with -Version.
  The app decides "is there an update?" by comparing the server's number with the number
  stamped into it (ApplicationDisplayVersion in OrderOrange.PartnerApp.csproj). A build
  published under a different number asks for an update forever: the Windows setup published
  as 1.2.32 on 2026-12-07 was stamped 1.2.31. Such a build is refused here.

.EXAMPLE
  powershell -File tools/publish-partner-app.ps1 -Platform android -File C:\Windows\Temp\com.orderorange.partner-Signed.apk -Version 1.2.33 -Notes "..."
  powershell -File tools/publish-partner-app.ps1 -Platform windows -File C:\Windows\Temp\OrderOrangePartner-Setup.exe -Version 1.2.33 -Notes "..." -StagingOnly
  powershell -File tools/publish-partner-app.ps1 -Platform windows -File C:\Windows\Temp\OrderOrangePartner-Setup.exe -Version 1.2.33 -CheckOnly
#>
param(
    [Parameter(Mandatory)] [ValidateSet('android', 'windows')] [string] $Platform,
    [Parameter(Mandatory)] [string] $File,
    [Parameter(Mandatory)] [string] $Version,
    [string] $Notes = '',
    [switch] $StagingOnly,
    # Only read the build's stamp and compare it with -Version; publish nothing.
    [switch] $CheckOnly
)

$ErrorActionPreference = 'Stop'
if (-not (Test-Path $File)) { throw "File not found: $File" }
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "Version must look like 1.2.3 (got '$Version')" }
if (-not $CheckOnly -and [string]::IsNullOrWhiteSpace($Notes)) { throw "-Notes is required when publishing" }
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

# ---------- the version the build itself carries ----------

function Read-ZipEntry([string] $zipPath, [string] $entryName) {
    $zip = [IO.Compression.ZipFile]::OpenRead($zipPath)
    try {
        $entry = $zip.Entries | Where-Object { $_.FullName -eq $entryName -or $_.Name -eq $entryName } | Select-Object -First 1
        if (-not $entry) { return $null }
        $ms = New-Object IO.MemoryStream
        $s = $entry.Open()
        try { $s.CopyTo($ms) } finally { $s.Dispose() }
        return , $ms.ToArray()
    }
    finally { $zip.Dispose() }
}

# The Windows setup is a small launcher followed by a plain zip of the app folder. Returns the
# path of a file that IS that zip (the file itself when it already is one), and whether it is a copy.
function Get-PayloadZip([string] $path) {
    $fs = [IO.File]::OpenRead($path)
    try {
        $tailLen = [int][Math]::Min(66000, $fs.Length)
        $tail = New-Object byte[] $tailLen
        [void]$fs.Seek(-$tailLen, 'End')
        [void]$fs.Read($tail, 0, $tailLen)
        $at = -1
        for ($i = $tailLen - 22; $i -ge 0; $i--) {
            if ($tail[$i] -eq 0x50 -and $tail[$i + 1] -eq 0x4B -and $tail[$i + 2] -eq 5 -and $tail[$i + 3] -eq 6) { $at = $i; break }
        }
        if ($at -lt 0) { throw "No zip payload found in $path" }
        $cdSize = [BitConverter]::ToUInt32($tail, $at + 12)
        $cdOffset = [BitConverter]::ToUInt32($tail, $at + 16)
        $start = ($fs.Length - $tailLen + $at) - $cdSize - $cdOffset
        if ($start -lt 0) { throw "Zip payload in $path is damaged" }
        if ($start -eq 0) { return @{ Path = $path; Temp = $false } }
        $tmp = Join-Path ([IO.Path]::GetTempPath()) ("oo-payload-" + [Guid]::NewGuid().ToString('N') + ".zip")
        $out = [IO.File]::Create($tmp)
        try { [void]$fs.Seek($start, 'Begin'); $fs.CopyTo($out) } finally { $out.Dispose() }
        return @{ Path = $tmp; Temp = $true }
    }
    finally { $fs.Dispose() }
}

function Get-StampedVersion([string] $platform, [string] $path) {
    $latin = [Text.Encoding]::GetEncoding(28591)
    if ($platform -eq 'android') {
        # versionName sits in the binary manifest's string pool, as UTF-16 or UTF-8.
        $bytes = Read-ZipEntry $path 'AndroidManifest.xml'
        if (-not $bytes) { throw "No AndroidManifest.xml in $path - not an APK?" }
        $found = @()
        foreach ($text in @([Text.Encoding]::Unicode.GetString($bytes), $latin.GetString($bytes))) {
            $found += [regex]::Matches($text, '(?<![\d.])\d+\.\d+\.\d+(?![\d.])') | ForEach-Object { $_.Value }
        }
        return ($found | Select-Object -Unique)
    }
    $payload = Get-PayloadZip $path
    try {
        $dll = Read-ZipEntry $payload.Path 'OrderOrange.PartnerApp.dll'
        if (-not $dll) { throw "No OrderOrange.PartnerApp.dll inside $path" }
        # MAUI writes ApplicationDisplayVersion.ApplicationVersion into the assembly as metadata;
        # AppInfo.Current.VersionString (what the update check reads) is that value.
        $m = [regex]::Match($latin.GetString($dll), 'Microsoft\.Maui\.ApplicationModel\.AppInfo\.Version[^\d]{1,4}(\d+\.\d+\.\d+)')
        if (-not $m.Success) { throw "OrderOrange.PartnerApp.dll in $path carries no AppInfo version" }
        return @($m.Groups[1].Value)
    }
    finally { if ($payload.Temp) { Remove-Item $payload.Path -Force -ErrorAction SilentlyContinue } }
}

$stamped = @(Get-StampedVersion $Platform $File)
if ($stamped -notcontains $Version) {
    throw ("REFUSED: this $Platform build is stamped '" + ($stamped -join "', '") + "' but is being published as $Version. " +
           "The app would ask for an update forever. Set ApplicationDisplayVersion to $Version in " +
           "OrderOrange.PartnerApp/OrderOrange.PartnerApp.csproj (and raise ApplicationVersion), commit, rebuild, and publish that build.")
}
Write-Host "stamp OK: the $Platform build carries version $Version"
if ($CheckOnly) { return }

# ---------- publish ----------

$name = if ($Platform -eq 'android') { "OrderOrangePartner-android-$Version.apk" }
        elseif ([IO.Path]::GetExtension($File) -ieq '.exe') { "OrderOrangePartner-Setup-$Version.exe" }
        else { "OrderOrangePartner-windows-$Version.zip" }
$manifest = "partner-$Platform.json"
$hash = (Get-FileHash -Algorithm SHA256 $File).Hash
$json = [ordered]@{ file = $name; version = $Version; sha256 = $hash; notes = $Notes } | ConvertTo-Json
$targets = @('D:\OrderOrange\staging\publish-api\till')
if (-not $StagingOnly) { $targets += 'D:\OrderOrange\publish-api\till' }

foreach ($dir in $targets) {
    if (-not (Test-Path $dir)) { throw "Till folder missing: $dir" }
    Copy-Item $File (Join-Path $dir $name) -Force
    $check = (Get-FileHash -Algorithm SHA256 (Join-Path $dir $name)).Hash
    if ($check -ne $hash) { throw "Copy to $dir is corrupt (sha256 mismatch)" }
    [IO.File]::WriteAllText((Join-Path $dir $manifest), $json + "`n", (New-Object Text.UTF8Encoding $false))
    Write-Host "published $name ($([math]::Round((Get-Item $File).Length / 1MB, 1)) MB) to $dir"
}

# The API serves the folder straight from disk; no restart needed. Confirm what the world sees.
# (Staging is asked on the loopback: its public port is not reachable from this server itself.)
[Net.ServicePointManager]::ServerCertificateValidationCallback = { $true }
$hosts = @('https://127.0.0.1:8620')
if (-not $StagingOnly) { $hosts += 'https://api.orderorange.com' }
foreach ($h in $hosts) {
    try {
        $v = Invoke-RestMethod "$h/api/till/partner/$Platform/version" -TimeoutSec 20
        Write-Host "$h -> $Platform version $($v.version) file $($v.file)"
    }
    catch { Write-Warning "$h did not answer: $($_.Exception.Message)" }
}
