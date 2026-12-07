$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

Write-Host "1/3 Publishing EvgaZ20Controller (single-file win-x64)..." -ForegroundColor Cyan
dotnet publish "$root\EvgaZ20Controller.csproj" `
    -c Release -r win-x64 --self-contained false `
    -p:PublishSingleFile=true -p:DebugType=none -p:DebugSymbols=false `
    -o "$root\publish-single"
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "2/3 Packaging installer payload..." -ForegroundColor Cyan
$payloadDir = "$root\InstallerProject\Payload"
New-Item -ItemType Directory -Force -Path $payloadDir | Out-Null
Compress-Archive `
    -Path "$root\publish-single\EvgaZ20Controller.exe", "$root\Assets\app.ico" `
    -DestinationPath "$payloadDir\app-payload.zip" `
    -Force

Write-Host "3/3 Publishing EVGA-Z20-Controller-Setup.exe..." -ForegroundColor Cyan
dotnet publish "$root\InstallerProject\EvgaZ20Setup.csproj" `
    -c Release -r win-x64 --self-contained false `
    -p:PublishSingleFile=true -p:DebugType=none -p:DebugSymbols=false `
    -o "$root\dist"
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "`nDone! Outputs:" -ForegroundColor Green
Write-Host "  Portable App : $root\publish-single\EvgaZ20Controller.exe"
Write-Host "  Installer    : $root\dist\EVGA-Z20-Controller-Setup.exe"
