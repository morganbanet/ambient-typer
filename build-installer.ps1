# Builds installer\AmbientTyper-Setup.exe: a self-contained copy of Ambient Typer (no .NET install needed) that
# installs itself when run. Also refreshes the portable build in dist\.
#
#   powershell -ExecutionPolicy Bypass -File .\build-installer.ps1

$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

Write-Host "Building the portable app (dist\AmbientTyper.exe)..."
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true -o dist
if ($LASTEXITCODE -ne 0) { throw "Portable build failed" }

Write-Host "Building the installer (self-contained)..."
$out = Join-Path $env:TEMP "AmbientTyper-setup-build"
if (Test-Path $out) { Remove-Item -Recurse -Force $out }
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
    -p:DebugType=none -o $out
if ($LASTEXITCODE -ne 0) { throw "Installer build failed" }

New-Item -ItemType Directory -Force installer | Out-Null
Copy-Item (Join-Path $out "AmbientTyper.exe") "installer\AmbientTyper-Setup.exe" -Force
Remove-Item -Recurse -Force $out

$size = (Get-Item "installer\AmbientTyper-Setup.exe").Length / 1MB
Write-Host ("Done: installer\AmbientTyper-Setup.exe ({0:N1} MB)" -f $size)
