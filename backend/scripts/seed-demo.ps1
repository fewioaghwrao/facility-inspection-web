# 架空のデモデータ（工場・設備・テンプレート・予定・ユーザー）を投入する。何度実行しても重複しない
. "$PSScriptRoot/_common.ps1"
$env:ASPNETCORE_ENVIRONMENT = 'Development'
Invoke-Checked { dotnet run --project $ApiProject --launch-profile http -- --seed-demo }
Write-Host 'デモユーザー: admin（Admin1234!）/ inspector1～3（Inspector1234!）。値は appsettings.Development.json の DemoSeed'
Write-Host '既存のDBにはユーザー以外を追加しません。入れ直すときは scripts/db-reset.ps1 を実行してください。'
