# 共通設定（他のスクリプトから dot-source する）
$ErrorActionPreference = 'Stop'
$script:BackendDir = Split-Path -Parent $PSScriptRoot
$script:RepoRoot   = Split-Path -Parent $script:BackendDir
$script:ComposeFile = Join-Path $script:RepoRoot 'deploy/local/compose.yaml'
$script:ApiProject  = Join-Path $script:BackendDir 'src/FacilityInspection.Api'
$script:InfraProject = Join-Path $script:BackendDir 'src/FacilityInspection.Infrastructure'

# deploy/local/.env があればポート・パスワードを読む
$envFile = Join-Path $script:RepoRoot 'deploy/local/.env'
$script:DbPort = 15432
$script:MigratorPassword = 'migrator_local_only'
if (Test-Path $envFile) {
    foreach ($line in Get-Content $envFile) {
        if ($line -match '^\s*FACILITY_DB_PORT\s*=\s*(.+)$') { $script:DbPort = $Matches[1].Trim() }
        if ($line -match '^\s*FACILITY_MIGRATOR_PASSWORD\s*=\s*(.+)$') { $script:MigratorPassword = $Matches[1].Trim() }
    }
}

function Set-MigratorConnection {
    if (-not $env:FACILITY_MIGRATOR_CONNECTION) {
        $env:FACILITY_MIGRATOR_CONNECTION = "Host=127.0.0.1;Port=$($script:DbPort);Database=facility_inspection_db;Username=facility_migrator;Password=$($script:MigratorPassword)"
    }
}

function Invoke-Checked([scriptblock]$Block) {
    & $Block
    if ($LASTEXITCODE -ne 0) { throw "コマンドが失敗しました (exit $LASTEXITCODE)" }
}
