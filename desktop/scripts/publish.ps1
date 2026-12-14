# 配布用にビルドする（Windows・PowerShell 用。.NET ランタイム同梱の自己完結形式）。
#   ./scripts/publish.ps1                → artifacts/win-x64/FacilityInspection.Desktop.exe
#   ./scripts/publish.ps1 -Rid win-arm64
# macOS / Linux 向けは scripts/publish.sh を使う（.app の作成は macOS 上で行う）。
param([string]$Rid = "win-x64")
$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root "artifacts/$Rid"
$project = Join-Path $root "src/FacilityInspection.Desktop/FacilityInspection.Desktop.csproj"

if (Test-Path $out) { Remove-Item $out -Recurse -Force }
dotnet publish $project -c Release -r $Rid --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -o $out
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Write-Host "作成しました：$out"
