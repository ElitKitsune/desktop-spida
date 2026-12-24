# Builds and publishes DesktopSpider.exe into DesktopSpider\dist\
# Everything (SDK, NuGet cache, obj/bin, output) stays inside this directory.
param([switch]$RestoreOnly, [switch]$BuildOnly)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$env:DOTNET_CLI_HOME = Join-Path $root '.tools\home'
$env:NUGET_PACKAGES = Join-Path $root '.tools\nuget-packages'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = '0'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = '0'
$dotnet = Join-Path $root '.tools\dotnet\dotnet.exe'
if (-not (Test-Path $dotnet)) { $dotnet = 'dotnet' }
$proj = Join-Path $root 'DesktopSpider.csproj'

if (-not (Test-Path (Join-Path $root 'Assets\spider.ico'))) {
    & (Join-Path $root 'tools\make-icon.ps1')
}

& $dotnet restore $proj -r win-x64
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
if ($RestoreOnly) { exit 0 }

if ($BuildOnly) {
    & $dotnet build $proj -c Release -r win-x64 --no-restore
    exit $LASTEXITCODE
}

$dist = Join-Path $root 'dist'
& $dotnet publish $proj -c Release -r win-x64 --self-contained true --no-restore `
    -p:PublishSingleFile=true -o $dist
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Get-ChildItem $dist | Where-Object { $_.Name -ne 'DesktopSpider.exe' } | Remove-Item -Force -Recurse
Get-Item (Join-Path $dist 'DesktopSpider.exe') | Select-Object FullName, Length
