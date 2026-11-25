# ローカル DB をボリュームごと削除して作り直す（データと写真はすべて消える）
param([switch]$Force)
. "$PSScriptRoot/_common.ps1"

if (-not $Force) {
    $answer = Read-Host 'ローカルDBのデータと写真（.local-storage/photos）をすべて削除します。よろしいですか？ (y/N)'
    if ($answer -ne 'y') { Write-Host '中止しました。'; exit 0 }
}

Invoke-Checked { docker compose -f $ComposeFile down -v }

# DB から参照されなくなる写真ファイルも消す（デモデータの写真は seed で入れ直す）
$photoRoot = Join-Path $BackendDir '.local-storage/photos'
if (Test-Path $photoRoot) {
    Remove-Item -Recurse -Force $photoRoot
    Write-Host "写真を削除しました: $photoRoot"
}

& "$PSScriptRoot/db-up.ps1"
& "$PSScriptRoot/db-update.ps1"
& "$PSScriptRoot/seed-demo.ps1"
