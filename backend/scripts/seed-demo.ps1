# 架空のデモデータ（工場・設備・テンプレート・予定・ユーザー）を投入する。何度実行しても重複しない
. "$PSScriptRoot/_common.ps1"
$env:ASPNETCORE_ENVIRONMENT = 'Development'
Invoke-Checked { dotnet run --project $ApiProject --launch-profile http -- --seed-demo }
Write-Host 'デモユーザー: admin / inspector1 / inspector2（パスワードは appsettings.Development.json の DemoSeed:Password）'
