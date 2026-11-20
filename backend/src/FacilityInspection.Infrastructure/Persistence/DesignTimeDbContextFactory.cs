using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace FacilityInspection.Infrastructure.Persistence;

/// <summary>
/// dotnet ef 用。Migration は DDL 権限を持つ facility_migrator で実行する（詳細設計書 5.2）。
/// 接続文字列は環境変数 FACILITY_MIGRATOR_CONNECTION で上書きできる。既定値はローカル Docker 用。
/// </summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<InspectionDbContext>
{
    public const string EnvironmentVariable = "FACILITY_MIGRATOR_CONNECTION";

    private const string LocalDefault =
        "Host=localhost;Port=15432;Database=facility_inspection_db;Username=facility_migrator;Password=migrator_local_only";

    public InspectionDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvironmentVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            connectionString = LocalDefault;
        }

        var options = new DbContextOptionsBuilder<InspectionDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history"))
            .Options;
        return new InspectionDbContext(options);
    }
}
