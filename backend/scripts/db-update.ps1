# Migration を facility_migrator（DDL 権限）で適用し、アプリ用ロールの権限を絞る
. "$PSScriptRoot/_common.ps1"
Set-MigratorConnection

Push-Location $BackendDir
try {
    Invoke-Checked { dotnet tool restore }
    Invoke-Checked {
        dotnet ef database update `
            --project $InfraProject `
            --startup-project $ApiProject
    }
} finally {
    Pop-Location
}

# 監査ログはアプリから更新・削除させない／Migration 履歴はアプリから書き換えさせない（詳細設計書 3.3 / 5.2）
$sql = @'
REVOKE UPDATE, DELETE ON audit_logs FROM facility_app;
REVOKE INSERT, UPDATE, DELETE ON __ef_migrations_history FROM facility_app;
'@
Invoke-Checked { $sql | docker exec -i facility-inspection-db psql -v ON_ERROR_STOP=1 -U postgres -d facility_inspection_db }
Write-Host 'Migration を適用しました。'
