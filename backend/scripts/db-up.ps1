# ローカル PostgreSQL（Docker）を起動し、healthy になるまで待つ
. "$PSScriptRoot/_common.ps1"

Invoke-Checked { docker compose -f $ComposeFile up -d }

Write-Host 'PostgreSQL の起動を待っています...'
for ($i = 0; $i -lt 60; $i++) {
    $status = docker inspect --format '{{.State.Health.Status}}' facility-inspection-db 2>$null
    if ($status -eq 'healthy') {
        Write-Host "OK: 127.0.0.1:$DbPort / facility_inspection_db"
        exit 0
    }
    Start-Sleep -Seconds 2
}
throw 'PostgreSQL が healthy になりませんでした。docker compose -f deploy/local/compose.yaml logs db を確認してください。'
