# EF Core Migration を追加する（例：./db-add-migration.ps1 InitialCreate）
param(
    [Parameter(Mandatory = $true)][string]$Name
)
. "$PSScriptRoot/_common.ps1"
Set-MigratorConnection

Push-Location $BackendDir
try {
    Invoke-Checked { dotnet tool restore }
    Invoke-Checked {
        dotnet ef migrations add $Name `
            --project $InfraProject `
            --startup-project $ApiProject `
            --output-dir Persistence/Migrations
    }
} finally {
    Pop-Location
}
