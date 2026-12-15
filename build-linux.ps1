# Builds installer\ambient-typer_<version>_amd64.deb: Ambient Typer for Ubuntu (and other Debian-based distributions),
# self-contained so no .NET install is needed. Publishes on Windows, then packages with dpkg-deb inside WSL.
#
#   powershell -ExecutionPolicy Bypass -File .\build-linux.ps1 [-Distro Ubuntu-24.04]

param([string]$Distro = "")

$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

$version = ([xml](Get-Content Directory.Build.props)).Project.PropertyGroup.Version
$publish = Join-Path $env:TEMP "ambient-typer-linux-publish"
if (Test-Path $publish) { Remove-Item -Recurse -Force $publish }

Write-Host "Publishing the Linux app ($version, linux-x64, self-contained)..."
dotnet publish linux\AmbientTyper.Linux.csproj -c Release -r linux-x64 --self-contained true -p:DebugType=none -o $publish
if ($LASTEXITCODE -ne 0) { throw "Linux build failed" }

New-Item -ItemType Directory -Force installer | Out-Null
function ConvertTo-WslPath([string]$path) {
    $full = (Resolve-Path $path).Path
    "/mnt/" + $full.Substring(0, 1).ToLower() + ($full.Substring(2) -replace "\\", "/")
}
$wslArgs = @()
if ($Distro) { $wslArgs += @("-d", $Distro) }
$script = ConvertTo-WslPath "linux\packaging\build-deb.sh"

Write-Host "Packaging the .deb in WSL..."
& wsl @wslArgs -- bash $script (ConvertTo-WslPath $publish) $version (ConvertTo-WslPath "installer")
if ($LASTEXITCODE -ne 0) { throw "Packaging failed" }
Remove-Item -Recurse -Force $publish

$deb = "installer\ambient-typer_${version}_amd64.deb"
Write-Host ("Done: {0} ({1:N1} MB)" -f $deb, ((Get-Item $deb).Length / 1MB))
