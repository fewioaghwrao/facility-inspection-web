# ローカル環境のバックアップ（DB ダンプ＋写真＋マニフェスト）。詳細設計書 9.3 / 14.4
# 出力：backend/.local-backups/{BackupSetId}/
#   db.dump              pg_dump（custom 形式）
#   photos-manifest.csv  DB 上の Ready 写真（storage_key, file_size, sha256）
#   photos.zip           マニフェストに載った写真ファイル
#   manifest.json        結果（API の GET /api/v1/operations/backups が読む）
# 本番（VPS）では同じ形式のマニフェストを出すシェルスクリプトを用意し、VPS 外へ転送・暗号化すること。
. "$PSScriptRoot/_common.ps1"

$container = 'facility-inspection-db'
$backupRoot = Join-Path $BackendDir '.local-backups'
$photoActive = Join-Path $BackendDir '.local-storage/photos/active'
$setId = [DateTime]::UtcNow.ToString('yyyyMMddTHHmmssZ')
$dir = Join-Path $backupRoot $setId
New-Item -ItemType Directory -Force -Path $dir | Out-Null

$manifest = [ordered]@{
    backupSetId        = $setId
    startedAtUtc       = [DateTime]::UtcNow.ToString('o')
    finishedAtUtc      = $null
    succeeded          = $false
    databaseFile       = $null
    databaseBytes      = $null
    databaseSha256     = $null
    photoCount         = $null
    photoBytes         = $null
    photoArchiveFile   = $null
    photoArchiveBytes  = $null
    photoArchiveSha256 = $null
    message            = $null
}

function Get-Sha256([string]$path) { (Get-FileHash -Algorithm SHA256 -Path $path).Hash.ToLowerInvariant() }

try {
    # 1) DB ダンプ（オンラインでも整合したスナップショットになる）
    Write-Host '1/3 pg_dump...'
    Invoke-Checked { docker exec $container pg_dump -U postgres -d facility_inspection_db -Fc -f /tmp/fi-backup.dump }
    $dbFile = Join-Path $dir 'db.dump'
    Invoke-Checked { docker cp "${container}:/tmp/fi-backup.dump" $dbFile }
    docker exec $container rm -f /tmp/fi-backup.dump | Out-Null
    $manifest.databaseFile = 'db.dump'
    $manifest.databaseBytes = (Get-Item $dbFile).Length
    $manifest.databaseSha256 = Get-Sha256 $dbFile

    # 2) 写真マニフェスト（DB と写真の整合点を記録する）
    Write-Host '2/3 photo manifest...'
    $sql = "SELECT storage_key, file_size, content_hash_sha256 FROM inspection_photos WHERE storage_state = 'Ready' ORDER BY storage_key"
    $rows = @(docker exec $container psql -U postgres -d facility_inspection_db -At -F ',' -c $sql)
    if ($LASTEXITCODE -ne 0) { throw '写真マニフェストの取得に失敗しました。' }
    $rows = @($rows | Where-Object { $_ -and $_.Trim() })
    $csvPath = Join-Path $dir 'photos-manifest.csv'
    $utf8 = New-Object System.Text.UTF8Encoding $false
    [System.IO.File]::WriteAllLines($csvPath, [string[]](@('storage_key,file_size,sha256') + $rows), $utf8)

    # 3) 写真ファイル（マニフェストに載ったものを検証してから固める）
    Write-Host "3/3 photos ($($rows.Count))..."
    $staging = Join-Path $dir '_photos'
    New-Item -ItemType Directory -Force -Path $staging | Out-Null
    $missing = @()
    [long]$total = 0
    foreach ($row in $rows) {
        $key, $size, $hash = $row.Split(',')
        $src = Join-Path $photoActive $key
        if (-not (Test-Path $src) -or (Get-Sha256 $src) -ne $hash) {
            $missing += $key
            continue
        }
        Copy-Item $src (Join-Path $staging $key)
        $total += [long]$size
    }
    if ($missing.Count -gt 0) {
        throw "写真ファイルが欠損・不一致です（$($missing.Count)件、例：$($missing[0])）。"
    }
    $manifest.photoCount = $rows.Count
    $manifest.photoBytes = $total
    if ($rows.Count -gt 0) {
        $zip = Join-Path $dir 'photos.zip'
        Compress-Archive -Path (Join-Path $staging '*') -DestinationPath $zip
        $manifest.photoArchiveFile = 'photos.zip'
        $manifest.photoArchiveBytes = (Get-Item $zip).Length
        $manifest.photoArchiveSha256 = Get-Sha256 $zip
    }
    Remove-Item -Recurse -Force $staging

    $manifest.succeeded = $true
    Write-Host "OK: $dir"
}
catch {
    $manifest.message = $_.Exception.Message
    Write-Warning "バックアップに失敗しました: $($manifest.message)"
}
finally {
    $manifest.finishedAtUtc = [DateTime]::UtcNow.ToString('o')
    $json = $manifest | ConvertTo-Json -Depth 3
    [System.IO.File]::WriteAllText((Join-Path $dir 'manifest.json'), $json, (New-Object System.Text.UTF8Encoding $false))
}

if (-not $manifest.succeeded) { exit 1 }
