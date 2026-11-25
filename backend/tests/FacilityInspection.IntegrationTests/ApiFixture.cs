using FacilityInspection.Infrastructure.Persistence;
using FacilityInspection.Infrastructure.Seed;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;

namespace FacilityInspection.IntegrationTests;

/// <summary>
/// PostgreSQL 16 コンテナに Migration を適用し、デモデータ投入済みの API を立ち上げる（テストクラス間で共有）。
/// </summary>
public sealed class ApiFixture : IAsyncLifetime
{
    public const string ManagerPassword = "Admin1234!";

    public const string InspectorPassword = "Inspector1234!";

    private readonly PostgreSqlContainer _db = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .Build();

    private readonly string _keyDir = Path.Combine(Path.GetTempPath(), "fi-it-keys-" + Guid.NewGuid().ToString("N"));

    /// <summary>写真ストレージのルート（staging / active / trash）。</summary>
    public string PhotoRoot { get; } = Path.Combine(Path.GetTempPath(), "fi-it-photos-" + Guid.NewGuid().ToString("N"));

    /// <summary>バックアップマニフェストの置き場。</summary>
    public string BackupRoot { get; } = Path.Combine(Path.GetTempPath(), "fi-it-backups-" + Guid.NewGuid().ToString("N"));

    public WebApplicationFactory<Program> Factory { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await _db.StartAsync();
        var connectionString = _db.GetConnectionString();

        Factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing");
            // Program.cs は Build 前に設定を読むため UseSetting で渡す
            b.UseSetting("ConnectionStrings:FacilityDb", connectionString);
            b.UseSetting("Authentication:RequireSecureCookie", "false");
            b.UseSetting("RateLimiting:LoginPermitPerMinute", "1000");
            b.UseSetting("DataProtection:KeyRingPath", _keyDir);
            b.UseSetting("Storage:RootPath", PhotoRoot);
            // 整理ジョブはテストから直接呼ぶ
            b.UseSetting("Storage:ReconcileEnabled", "false");
            b.UseSetting("Storage:StagingGraceMinutes", "0");
            b.UseSetting("Backup:RootPath", BackupRoot);
        });

        await using var scope = Factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<InspectionDbContext>().Database.MigrateAsync();
        await scope.ServiceProvider.GetRequiredService<DemoDataSeeder>().SeedAsync(new DemoSeedPasswords(ManagerPassword, InspectorPassword));
    }

    public async Task DisposeAsync()
    {
        await Factory.DisposeAsync();
        await _db.DisposeAsync();
        foreach (var dir in new[] { _keyDir, PhotoRoot, BackupRoot })
        {
            try
            {
                Directory.Delete(dir, recursive: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    /// <summary>デモユーザーでログインする。パスワードを省略するとロール別のデモ用パスワードを使う。</summary>
    public async Task<ApiSession> LoginAsync(string loginId, string? password = null)
    {
        password ??= loginId == "admin" ? ManagerPassword : InspectorPassword;
        var session = Anonymous();
        var response = await session.PostAsync("/api/v1/auth/login", new { loginId, password });
        response.EnsureSuccessStatusCode();
        return session;
    }

    public ApiSession Anonymous()
        => new(Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true, AllowAutoRedirect = false }));
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFixture>
{
    public const string Name = "api";
}
