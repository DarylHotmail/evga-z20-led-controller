param(
    [string]$SignCertThumbprint = "",
    [string]$SignPfxPath = "",
    [string]$SignPfxPassword = "",
    [string]$TimestampUrl = "http://timestamp.digicert.com",
    [switch]$SkipInstaller,
    [switch]$InstallerOnly
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

function Find-SignTool {
    $cmd = Get-Command signtool.exe -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }

    $kitsRoot = 'C:\Program Files (x86)\Windows Kits\10\bin'
    if (Test-Path $kitsRoot) {
        $found = Get-ChildItem -Path $kitsRoot -Recurse -Filter 'signtool.exe' -ErrorAction SilentlyContinue |
            Where-Object { $_.Directory.Name -eq 'x64' } |
            Sort-Object FullName -Descending |
            Select-Object -First 1
        if ($found) { return $found.FullName }
    }
    return $null
}

function Invoke-CodeSign {
    param([Parameter(Mandatory)][string]$FilePath)

    if ([string]::IsNullOrWhiteSpace($SignCertThumbprint) -and [string]::IsNullOrWhiteSpace($SignPfxPath)) {
        return
    }

    $signTool = Find-SignTool
    if (-not $signTool) {
        throw "signtool.exe not found. Install Windows SDK Signing Tools or add signtool.exe to PATH."
    }

    Write-Host "Signing $FilePath..." -ForegroundColor Yellow
    if (-not [string]::IsNullOrWhiteSpace($SignCertThumbprint)) {
        & $signTool sign /sha1 $SignCertThumbprint /fd SHA256 /tr $TimestampUrl /td SHA256 $FilePath
    }
    else {
        if (-not (Test-Path $SignPfxPath)) {
            throw "PFX certificate file not found: $SignPfxPath"
        }
        if ([string]::IsNullOrEmpty($SignPfxPassword)) {
            & $signTool sign /f $SignPfxPath /fd SHA256 /tr $TimestampUrl /td SHA256 $FilePath
        }
        else {
            & $signTool sign /f $SignPfxPath /p $SignPfxPassword /fd SHA256 /tr $TimestampUrl /td SHA256 $FilePath
        }
    }
    if ($LASTEXITCODE -ne 0) { throw "signtool sign failed with exit code $LASTEXITCODE" }

    & $signTool verify /pa $FilePath
    if ($LASTEXITCODE -ne 0) { throw "signtool verify failed with exit code $LASTEXITCODE" }
}

$portableExe = Join-Path $root 'publish-single\EvgaZ20Controller.exe'
$installerExe = Join-Path $root 'dist\EVGA-Z20-Controller-Setup.exe'

if (-not $InstallerOnly) {
    Write-Host "1/3 Publishing EvgaZ20Controller (single-file win-x64)..." -ForegroundColor Cyan
    dotnet publish "$root\EvgaZ20Controller.csproj" `
        -c Release -r win-x64 --self-contained false `
        -p:PublishSingleFile=true -p:DebugType=none -p:DebugSymbols=false `
        -o "$root\publish-single"
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    Invoke-CodeSign -FilePath $portableExe
}

if (-not $SkipInstaller) {
    if (-not (Test-Path $portableExe)) {
        throw "Expected portable app not found at $portableExe. Run without -InstallerOnly first."
    }

    Write-Host "2/3 Packaging installer payload..." -ForegroundColor Cyan
    $payloadDir = "$root\InstallerProject\Payload"
    New-Item -ItemType Directory -Force -Path $payloadDir | Out-Null
    Compress-Archive `
        -Path $portableExe, "$root\Assets\app.ico" `
        -DestinationPath "$payloadDir\app-payload.zip" `
        -Force

    Write-Host "3/3 Publishing EVGA-Z20-Controller-Setup.exe..." -ForegroundColor Cyan
    dotnet publish "$root\InstallerProject\EvgaZ20Setup.csproj" `
        -c Release -r win-x64 --self-contained false `
        -p:PublishSingleFile=true -p:DebugType=none -p:DebugSymbols=false `
        -o "$root\dist"
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    Invoke-CodeSign -FilePath $installerExe

    $hashLines = @()
    foreach ($f in @($installerExe, $portableExe)) {
        if (Test-Path $f) {
            $h = (Get-FileHash -Path $f -Algorithm SHA256).Hash.ToLowerInvariant()
            $hashLines += "$h  $([System.IO.Path]::GetFileName($f))"
        }
    }
    $sumsPath = Join-Path $root 'dist\SHA256SUMS.txt'
    $hashLines | Set-Content -Path $sumsPath -Encoding UTF8
}

Write-Host "`nDone! Outputs:" -ForegroundColor Green
if (Test-Path $portableExe) { Write-Host "  Portable App : $portableExe" }
if (Test-Path $installerExe) { Write-Host "  Installer    : $installerExe" }
if (Test-Path (Join-Path $root 'dist\SHA256SUMS.txt')) { Write-Host "  Checksums    : $(Join-Path $root 'dist\SHA256SUMS.txt')" }
