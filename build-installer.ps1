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
$setup = Join-Path $PSScriptRoot "installer\AmbientTyper-Setup.exe"
# Delete rather than overwrite, then tell Explorer the file changed: otherwise it can keep showing the icon
# cached from an earlier build at the same path.
if (Test-Path $setup) { Remove-Item $setup -Force }
Copy-Item (Join-Path $out "AmbientTyper.exe") $setup
Remove-Item -Recurse -Force $out
Add-Type -Namespace Shell -Name Notify -MemberDefinition '[DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern void SHChangeNotify(int e, int f, string a, IntPtr b);'
[Shell.Notify]::SHChangeNotify(0x2000, 0x0005, $setup, [IntPtr]::Zero) # SHCNE_UPDATEITEM, SHCNF_PATHW

$size = (Get-Item "installer\AmbientTyper-Setup.exe").Length / 1MB
Write-Host ("Done: installer\AmbientTyper-Setup.exe ({0:N1} MB)" -f $size)
