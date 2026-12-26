param(
    [string]$Version = '1.5.0',
    [string]$Runtime = 'win-x64'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'PCFishAutoFarmer.csproj'
$dist = Join-Path $root 'dist'
$publish = Join-Path $dist "PCFishAutoFarmer-v$Version-$Runtime"
$zip = Join-Path $dist "PCFishAutoFarmer-v$Version-$Runtime.zip"

if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }
New-Item -ItemType Directory -Force -Path $publish | Out-Null

dotnet publish $project -c Release -r $Runtime --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=none `
    -p:Version=$Version `
    -o $publish
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }

Copy-Item (Join-Path $root 'README.md') $publish -Force
Copy-Item (Join-Path $root 'LICENSE') $publish -Force
$helper = Join-Path $root 'helper\PCFishFrida.exe'
if (-not (Test-Path $helper)) { throw "Missing bundled helper: $helper" }
if (-not (Test-Path (Join-Path $publish 'PCFishFrida.exe'))) {
    Copy-Item $helper (Join-Path $publish 'PCFishFrida.exe') -Force
}
Get-ChildItem $publish -Filter '*.pdb' | Remove-Item -Force

if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path (Join-Path $publish '*') -DestinationPath $zip -CompressionLevel Optimal
Write-Host "Release archive: $zip"
