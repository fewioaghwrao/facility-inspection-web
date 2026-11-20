# 起動中の API に対して、CSRF→ログイン→me→ログアウト の一連を確認する
param(
    [string]$BaseUrl = 'http://localhost:5080',
    [string]$LoginId = 'admin',
    [string]$Password = 'demo-pass-2026'
)
$ErrorActionPreference = 'Stop'
$session = New-Object Microsoft.PowerShell.Commands.WebRequestSession

function Get-Csrf {
    (Invoke-RestMethod "$BaseUrl/api/v1/auth/csrf" -WebSession $session).token
}

Write-Host '1) /health/ready'
Invoke-RestMethod "$BaseUrl/health/ready" | Out-Host

Write-Host '2) 未ログインで /auth/me → 401 になること'
try {
    Invoke-RestMethod "$BaseUrl/api/v1/auth/me" -WebSession $session | Out-Null
    throw '401 になりませんでした'
} catch {
    if ($_.Exception.Response.StatusCode.value__ -ne 401) { throw }
    Write-Host '   401 OK'
}

Write-Host '3) CSRF トークンなしのログイン → 400 になること'
try {
    Invoke-RestMethod "$BaseUrl/api/v1/auth/login" -Method Post -WebSession $session `
        -ContentType 'application/json' -Body (@{ loginId = $LoginId; password = $Password } | ConvertTo-Json) | Out-Null
    throw '400 になりませんでした'
} catch {
    if ($_.Exception.Response.StatusCode.value__ -ne 400) { throw }
    Write-Host '   400 OK'
}

Write-Host '4) ログイン'
$token = Get-Csrf
Invoke-RestMethod "$BaseUrl/api/v1/auth/login" -Method Post -WebSession $session `
    -Headers @{ 'X-CSRF-TOKEN' = $token } -ContentType 'application/json' `
    -Body (@{ loginId = $LoginId; password = $Password } | ConvertTo-Json) | Out-Host

Write-Host '5) /auth/me'
Invoke-RestMethod "$BaseUrl/api/v1/auth/me" -WebSession $session | Out-Host

Write-Host '6) ログアウト（ログイン後は CSRF トークンを取り直す）'
$token = Get-Csrf
Invoke-RestMethod "$BaseUrl/api/v1/auth/logout" -Method Post -WebSession $session -Headers @{ 'X-CSRF-TOKEN' = $token } | Out-Null
Write-Host '完了'
