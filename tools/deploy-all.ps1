# Deploys the API, the partner, admin and customer hosts (WebAssembly portals) and the delivery site from the D:\OrderOrange checkout.
#   The delivery site has no staging copy: it is deployed on -Target production only.
#   -Target staging     : publish what changed since the last build into D:\OrderOrange\_all_build (-Force: everything), deploy to staging, smoke-test
#   -Target production  : deploy the SAME build to production (backup first), smoke-test
# appsettings.json files are never overwritten (they live only on the server).
#   -SkipApi            : leave the running API alone (a portal-only change must not cost the tills a two-minute API restart)
param([Parameter(Mandatory)][ValidateSet('staging', 'production')][string]$Target, [switch]$Force, [switch]$SkipApi)

$ErrorActionPreference = 'Continue'
$dotnet = 'C:\Program Files\dotnet\dotnet.exe'
$appcmd = "$env:windir\System32\inetsrv\appcmd.exe"
$build = 'D:\OrderOrange\_all_build'
$stamp = Get-Date -Format 'yyyyMMdd-HHmm'
Set-Location D:\OrderOrange

if ($Target -eq 'staging') {
    # Only what changed since the last staging build is published again (Majed 2026-10-23: a
    # full run of five WebAssembly publishes took fifteen minutes on this server). Each output
    # keeps the commit it was built from; a project is rebuilt when any of the source folders
    # it depends on differs from that commit, when its output is missing, or with -Force.
    $head = (git rev-parse HEAD).Trim()
    $parts = @(
        @{ Name = 'api';      Project = 'OrderOrange.ApiServer\OrderOrange.ApiServer.csproj';     Check = 'OrderOrange.ApiServer.exe';   Deps = @('OrderOrange.ApiServer', 'OrderOrange.Shared') },
        @{ Name = 'partner';  Project = 'OrderOrange.PartnerHost\OrderOrange.PartnerHost.csproj'; Check = 'OrderOrange.PartnerHost.dll'; Deps = @('OrderOrange.PartnerHost', 'OrderOrange.RestaurantWeb', 'OrderOrange.ClientCore', 'OrderOrange.Shared') },
        @{ Name = 'admin';    Project = 'OrderOrange.AdminHost\OrderOrange.AdminHost.csproj';     Check = 'OrderOrange.AdminHost.dll';   Deps = @('OrderOrange.AdminHost', 'OrderOrange.AdminWeb', 'OrderOrange.ClientCore', 'OrderOrange.Shared') },
        @{ Name = 'client';   Project = 'OrderOrange.ClientWeb\OrderOrange.ClientWeb.csproj';     Check = 'OrderOrange.ClientWeb.dll';   Deps = @('OrderOrange.ClientWeb', 'OrderOrange.ClientCore.Server', 'OrderOrange.ClientCore', 'OrderOrange.Shared') },
        @{ Name = 'delivery'; Project = 'OrderOrange.DeliveryWeb\OrderOrange.DeliveryWeb.csproj'; Check = 'OrderOrange.DeliveryWeb.dll'; Deps = @('OrderOrange.DeliveryWeb', 'OrderOrange.ClientCore.Server', 'OrderOrange.ClientCore', 'OrderOrange.Shared') }
    )
    foreach ($part in $parts) {
        $out = Join-Path $build $part.Name
        $stampFile = Join-Path $build "$($part.Name).commit"
        $built = if (Test-Path $stampFile) { (Get-Content $stampFile -Raw).Trim() } else { '' }
        $why = $null
        if ($Force) { $why = 'forced' }
        elseif (-not (Test-Path (Join-Path $out $part.Check))) { $why = 'no previous build' }
        elseif (-not $built) { $why = 'no record of the previous build' }
        else {
            git diff --quiet $built $head -- $part.Deps 2>$null
            if ($LASTEXITCODE -ne 0) { $why = "changed since $($built.Substring(0, 7))" }
        }
        if (-not $why) { Write-Output "$($part.Name): unchanged since $($built.Substring(0, 7)), kept"; continue }
        Write-Output "$($part.Name): publishing ($why)"
        Remove-Item $out -Recurse -Force -ErrorAction SilentlyContinue
        Remove-Item $stampFile -Force -ErrorAction SilentlyContinue
        & $dotnet publish $part.Project -c Release -o $out -nologo -v q 2>&1 | Select-String ' error |Build succeeded' | Select-Object -First 5
        if (-not (Test-Path (Join-Path $out $part.Check))) { Write-Output "$($part.Name.ToUpper()) PUBLISH FAILED"; exit 1 }
        [IO.File]::WriteAllText($stampFile, $head + "`n")
    }
    Write-Output "built $(git log --oneline -1)"
}
elseif (-not (Test-Path "$build\api\OrderOrange.ApiServer.exe")) { Write-Output 'NO STAGING BUILD TO PROMOTE'; exit 1 }

if ($Target -eq 'staging') {
    $apiDir = 'D:\OrderOrange\staging\publish-api'; $apiPort = 8620; $starter = 'D:\OrderOrange\staging\start-staging-api.ps1'
    $site = 'C:\inetpub\OrderOrangePartnerStaging'; $siteName = 'OrderOrangePartnerStaging'
    $adminSite = 'C:\inetpub\OrderOrangeAdminStaging'; $adminSiteName = 'OrderOrangeAdminStaging'
    $clientSite = 'C:\inetpub\OrderOrangeClientStaging'; $clientSiteName = 'OrderOrangeClientStaging'; $deliverySite = $null
    $apiUrl = 'https://orderorange.com:8600'; $partnerUrl = 'https://orderorange.com:9444'; $adminUrl = 'https://orderorange.com:9445'; $clientUrl = 'https://orderorange.com:9443'
}
else {
    $apiDir = 'D:\OrderOrange\publish-api'; $apiPort = 8520; $starter = 'D:\OrderOrange\start-api.ps1'
    $site = 'C:\inetpub\OrderOrangePartner'; $siteName = 'OrderOrangePartner'
    $adminSite = 'C:\inetpub\OrderOrangeAdmin'; $adminSiteName = 'OrderOrangeAdmin'
    $clientSite = 'C:\inetpub\OrderOrangeClient'; $clientSiteName = 'OrderOrangeClient'
    $deliverySite = 'C:\inetpub\OrderOrangeDelivery'; $deliverySiteName = 'OrderOrangeDelivery'
    $apiUrl = 'https://api.orderorange.com'; $partnerUrl = 'https://partner.orderorange.com'; $adminUrl = 'https://admin.orderorange.com'; $clientUrl = 'https://orderorange.com'; $deliveryUrl = 'https://delivery.orderorange.com'
}

# ---- API ----
if ($SkipApi) { Write-Output "$Target api left running (-SkipApi)" } else {
$exe = Join-Path $apiDir 'OrderOrange.ApiServer.exe'
robocopy $apiDir "D:\OrderOrange\_backup\$Target-api-live-$stamp" /E /XD logs till /NFL /NDL /NJH /NJS /NP | Out-Null
# The watchdog task restarts the API within seconds of a stop, and a running API locks its own
# DLLs (2026-10-25: the copy failed with robocopy 11 and staging kept the old build). Pause the
# task, stop the API and copy, retrying until the copy goes through, then hand back to the watchdog.
$task = if ($Target -eq 'staging') { 'OrderOrange Staging API watchdog' } else { 'OrderOrange API watchdog' }
Disable-ScheduledTask -TaskName $task -ErrorAction SilentlyContinue | Out-Null
try {
    $rc = 99
    for ($k = 1; $k -le 6 -and $rc -ge 8; $k++) {
        Get-Process -Name 'OrderOrange.ApiServer' -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } | ForEach-Object { Stop-Process -Id $_.Id -Force }
        Start-Sleep -Seconds 3
        robocopy "$build\api" $apiDir /E /XF appsettings.json appsettings.Development.json appsettings.Production.json /XD logs till /R:2 /W:2 /NFL /NDL /NJH /NJS /NP | Out-Null
        $rc = $LASTEXITCODE
        if ($rc -ge 8) { Write-Output "api copy attempt $k failed ($rc), retrying" }
    }
    if ($rc -ge 8) { Write-Output "API ROBOCOPY FAILED $rc" } else { Write-Output "api copied" }
}
finally {
    Enable-ScheduledTask -TaskName $task -ErrorAction SilentlyContinue | Out-Null
}
& $starter
Write-Output "$Target api restarted"
}

# ---- partner + admin hosts (the app pool is whatever IIS has bound to the site) ----
Import-Module WebAdministration
function Swap($label, $from, $to, $name) {
    $pool = (Get-Website -Name $name).applicationPool
    robocopy $to "D:\OrderOrange\_backup\$name-live-$stamp" /E /XD logs /NFL /NDL /NJH /NJS /NP | Out-Null
    & $appcmd stop apppool "/apppool.name:$pool" | Out-Null
    robocopy $from $to /E /XF appsettings.json appsettings.Development.json appsettings.Production.json /XD logs /R:3 /W:2 /NFL /NDL /NJH /NJS /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { Write-Output "$label ROBOCOPY FAILED $LASTEXITCODE" }
    & $appcmd start apppool "/apppool.name:$pool" | Out-Null
    Write-Output "$Target $label swapped (pool $pool)"
}
Swap 'partner' "$build\partner" $site $siteName
Swap 'admin' "$build\admin" $adminSite $adminSiteName
Swap 'client' "$build\client" $clientSite $clientSiteName
if ($deliverySite) { Swap 'delivery' "$build\delivery" $deliverySite $deliverySiteName }

# ---- backups: keep the two newest of each site, drop the rest ----
# Every run saves the live API and sites before replacing them (about 1 GB a run). Unpruned,
# that filled D: twice (2026-11-06 and 2026-11-15, both mid-deploy). Majed 2026-11-16: "do not
# make too much backup on d". Two copies are enough to roll back the last two deploys.
$kept = 0; $dropped = 0
Get-ChildItem 'D:\OrderOrange\_backup' -Directory -ErrorAction SilentlyContinue |
    Group-Object { $_.Name -replace '-live-\d{8}-\d{4}$', '' } |
    ForEach-Object {
        $newestFirst = @($_.Group | Sort-Object Name -Descending)
        $kept += [math]::Min(2, $newestFirst.Count)
        foreach ($old in ($newestFirst | Select-Object -Skip 2)) {
            Remove-Item -LiteralPath $old.FullName -Recurse -Force -ErrorAction SilentlyContinue
            $dropped++
        }
    }
Write-Output "backups: kept $kept, removed $dropped old; D: free $([math]::Round((Get-PSDrive D).Free / 1GB, 1)) GB"

# ---- smoke ----
# Windows PowerShell 5.1 still offers TLS 1.0 by default and Cloudflare refuses it ("connection
# was closed: unexpected error on a send" on every probe) — ask for TLS 1.2 explicitly.
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
[Net.ServicePointManager]::ServerCertificateValidationCallback = { $true }
for ($i = 0; $i -lt 30; $i++) { if (Get-NetTCPConnection -LocalPort $apiPort -State Listen -ErrorAction SilentlyContinue) { break }; Start-Sleep -Seconds 2 }
Start-Sleep -Seconds 3
function Probe($label, $url) {
    try { $r = Invoke-WebRequest -UseBasicParsing $url -TimeoutSec 30; Write-Output "$label $($r.StatusCode)" }
    catch { $code = $_.Exception.Response.StatusCode.value__; Write-Output "$label $(if ($code) { $code } else { 'FAILED: ' + $_.Exception.Message })" }
}
Probe 'restaurants' "$apiUrl/api/restaurants?take=1"
Probe 'till/version (windows till)' "$apiUrl/api/till/version"
Probe 'partner/android/version (404 until published)' "$apiUrl/api/till/partner/android/version"
Probe 'partner page' "$partnerUrl/"
Probe 'admin page' "$adminUrl/"
Probe 'customer page' "$clientUrl/"
if ($deliverySite) { Probe 'delivery page' "$deliveryUrl/" }
Probe 'till/setup (windows installer, 404 until published)' "$apiUrl/api/till/setup"
try { $r = Invoke-WebRequest -UseBasicParsing "$partnerUrl/i18n/en.json" -TimeoutSec 30; Write-Output "partner i18n has papp keys: $($r.Content.Contains('papp.windows'))" } catch { Write-Output "partner i18n FAILED: $($_.Exception.Message)" }
Write-Output 'DONE'