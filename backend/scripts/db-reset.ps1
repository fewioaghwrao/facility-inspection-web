# ローカル DB をボリュームごと削除して作り直す（データはすべて消える）
param([switch]$Force)
. "$PSScriptRoot/_common.ps1"

if (-not $Force) {
    $answer = Read-Host 'ローカルDBのデータをすべて削除します。よろしいですか？ (y/N)'
    if ($answer -ne 'y') { Write-Host '中止しました。'; exit 0 }
}

Invoke-Checked { docker compose -f $ComposeFile down -v }
& "$PSScriptRoot/db-up.ps1"
& "$PSScriptRoot/db-update.ps1"
& "$PSScriptRoot/seed-demo.ps1"
