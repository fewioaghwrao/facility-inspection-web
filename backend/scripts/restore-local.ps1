# ローカル環境の復元訓練（AC-13）：DB と写真をバックアップセットから戻し、写真の整合を検証する。
# 本番の復元は隔離環境で記録付きで行う（詳細設計書 14.4）。このスクリプトはローカル専用。
param(
    [Parameter(Mandatory = $true)][string]$BackupSetId,
    [switch]$Force
)
. "$PSScriptRoot/_common.ps1"

$container = 'facility-inspection-db'
$dir = Join-Path $BackendDir ".local-backups/$BackupSetId"
$photoActive = Join-Path $BackendDir '.local-storage/photos/active'
$manifestPath = Join-Path $dir 'manifest.json'
if (-not (Test-Path $manifestPath)) { throw "バックアップセットが見つかりません: $BackupSetId" }
$manifest = Get-Content $manifestPath -Raw | ConvertFrom-Json
if (-not $manifest.succeeded) { throw '失敗したバックアップセットは復元できません。' }

if (-not $Force) {
    $answer = Read-Host "ローカルDBと写真を $BackupSetId の状態に戻します（API は停止しておくこと）。よろしいですか？ (y/N)"
    if ($answer -ne 'y') { Write-Host '中止しました。'; exit 0 }
}

# 1) ダンプの改ざん・破損チェック
$dbFile = Join-Path $dir $manifest.databaseFile
if ((Get-FileHash -Algorithm SHA256 $dbFile).Hash.ToLowerInvariant() -ne $manifest.databaseSha256) { throw 'db.dump のハッシュが一致しません。' }

# 2) DB 復元（既存オブジェクトを削除してから戻す）
Write-Host '1/3 pg_restore...'
Invoke-Checked { docker cp $dbFile "${container}:/tmp/fi-restore.dump" }
Invoke-Checked { docker exec $container pg_restore -U postgres -d facility_inspection_db --clean --if-exists --no-owner --role=facility_migrator /tmp/fi-restore.dump }
docker exec $container rm -f /tmp/fi-restore.dump | Out-Null
# アプリ用ロールの権限を戻す（db-update.ps1 と同じ）
$grants = @'
GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO facility_app;
GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO facility_app;
REVOKE UPDATE, DELETE ON audit_logs FROM facility_app;
REVOKE INSERT, UPDATE, DELETE ON __ef_migrations_history FROM facility_app;
'@
Invoke-Checked { $grants | docker exec -i $container psql -v ON_ERROR_STOP=1 -U postgres -d facility_inspection_db }

# 3) 写真の復元
Write-Host '2/3 photos...'
New-Item -ItemType Directory -Force -Path $photoActive | Out-Null
if ($manifest.photoArchiveFile) {
    $zip = Join-Path $dir $manifest.photoArchiveFile
    if ((Get-FileHash -Algorithm SHA256 $zip).Hash.ToLowerInvariant() -ne $manifest.photoArchiveSha256) { throw 'photos.zip のハッシュが一致しません。' }
    Expand-Archive -Path $zip -DestinationPath $photoActive -Force
}

# 4) 整合検証：DB 上の Ready 写真がすべて存在し、サイズとハッシュが一致すること
Write-Host '3/3 verify...'
$sql = "SELECT storage_key, file_size, content_hash_sha256 FROM inspection_photos WHERE storage_state = 'Ready'"
$rows = @(docker exec $container psql -U postgres -d facility_inspection_db -At -F ',' -c $sql | Where-Object { $_ -and $_.Trim() })
$bad = 0
foreach ($row in $rows) {
    $key, $size, $hash = $row.Split(',')
    $path = Join-Path $photoActive $key
    if (-not (Test-Path $path) -or (Get-Item $path).Length -ne [long]$size -or (Get-FileHash -Algorithm SHA256 $path).Hash.ToLowerInvariant() -ne $hash) {
        $bad++
        Write-Warning "不一致: $key"
    }
}
$counts = docker exec $container psql -U postgres -d facility_inspection_db -At -c "SELECT (SELECT count(*) FROM inspections) || ' inspections, ' || (SELECT count(*) FROM inspection_results) || ' results, ' || (SELECT count(*) FROM audit_logs) || ' audit logs'"
Write-Host "DB: $counts / 写真: $($rows.Count) 件中 不一致 $bad 件"
if ($bad -gt 0) { exit 1 }
Write-Host '復元と検証が完了しました。API を起動してログイン・点検履歴を確認してください。'
