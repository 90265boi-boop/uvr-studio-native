# Builds the portable zip and the .exe setup installer for a release.
# Usage (from repo root):  powershell -ExecutionPolicy Bypass -File native\tools\build-release.ps1
$ErrorActionPreference = "Stop"

$toolDir = $PSScriptRoot
$root = (Resolve-Path (Join-Path $toolDir "..\..")).Path
Push-Location $root
try {
    $appInfo = Get-Content "native\UvrNative.Core\AppInfo.cs" -Raw
    if ($appInfo -notmatch 'Version\s*=\s*"([0-9]+\.[0-9]+\.[0-9]+)"') { throw "Cannot read AppInfo.Version" }
    $version = $Matches[1]
    Write-Host "Building UVR Studio $version"

    $stage = Join-Path $root "dist\_stage"
    $portable = Join-Path $stage "portable"
    if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
    New-Item -ItemType Directory -Force (Join-Path $portable "models") | Out-Null

    dotnet publish "native\UvrNative.App\UvrNative.App.csproj" -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
        -o (Join-Path $stage "app")
    if ($LASTEXITCODE -ne 0) { throw "App publish failed" }

    Copy-Item (Join-Path $stage "app\UvrNative.App.exe") (Join-Path $portable "UVR Studio.exe")
    Copy-Item "README.md", "LICENSE", "THIRD-PARTY-NOTICES.md" $portable
    Copy-Item "native\models\README.md" (Join-Path $portable "models\README.md")

    $zip = Join-Path $root "dist\UVR-Studio-portable-win64.zip"
    if (Test-Path $zip) { Remove-Item $zip -Force }
    Compress-Archive -Path (Join-Path $portable "*") -DestinationPath $zip -CompressionLevel Optimal

    # Payload embedded in the setup installer (same layout as the portable folder).
    $payload = Join-Path $root "native\UvrStudio.Setup\payload.zip"
    if (Test-Path $payload) { Remove-Item $payload -Force }
    Compress-Archive -Path (Join-Path $portable "*") -DestinationPath $payload -CompressionLevel Optimal

    $setupOut = Join-Path $stage "setup"
    dotnet publish "native\UvrStudio.Setup\UvrStudio.Setup.csproj" -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
        -p:AssemblyName="UVR-Studio-Setup-$version" -o $setupOut
    if ($LASTEXITCODE -ne 0) { throw "Setup publish failed" }

    $setupExe = Join-Path $root "dist\UVR-Studio-Setup-$version.exe"
    Copy-Item (Join-Path $setupOut "UVR-Studio-Setup-$version.exe") $setupExe -Force
    Write-Host "Built:"
    Write-Host "  $zip"
    Write-Host "  $setupExe"
}
finally {
    Pop-Location
}
