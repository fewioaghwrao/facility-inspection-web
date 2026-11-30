using FacilityInspection.Application.Abstractions;
using FacilityInspection.Infrastructure.Identity;
using FacilityInspection.Infrastructure.Observability;
using FacilityInspection.Infrastructure.Persistence;
using FacilityInspection.Infrastructure.Seed;
using FacilityInspection.Infrastructure.Operations;
using FacilityInspection.Infrastructure.Storage;
using FacilityInspection.Application.Operations;
using Microsoft.Extensions.Logging;
using FacilityInspection.Application.Photos;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace FacilityInspection.Infrastructure;

public static class DependencyInjection
{
    public const string ConnectionStringName = "FacilityDb";

    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        var connectionString = configuration.GetConnectionString(ConnectionStringName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"ConnectionStrings:{ConnectionStringName} が設定されていません（環境変数 ConnectionStrings__{ConnectionStringName}）。");
        }

        services.AddDbContext<InspectionDbContext>(options =>
        {
            options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history"));
            if (environment.IsDevelopment())
            {
                options.EnableDetailedErrors();
            }

            // 本番では EnableSensitiveDataLogging を使わない（詳細設計書 5.2）
        });

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IClock, SystemClock>();
        services.AddScoped<IAuditWriter, AuditWriter>();
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<InspectionDbContext>());
        services.AddScoped<IIdentityService, IdentityService>();
        services.AddScoped<AuthSessionStore>();
        services.AddScoped<IOperatorReadService, OperatorReadService>();
        services.AddScoped<DemoDataSeeder>();

        // ---- 写真ストレージ（詳細設計書 9章）----
        services.Configure<StorageOptions>(configuration.GetSection(StorageOptions.SectionName));
        services.AddSingleton(sp =>
        {
            var o = sp.GetRequiredService<IOptions<StorageOptions>>().Value;
            var root = Path.IsPathRooted(o.RootPath) ? o.RootPath : Path.Combine(environment.ContentRootPath, o.RootPath);
            return new LocalPhotoStore(root, sp.GetRequiredService<TimeProvider>());
        });
        services.AddSingleton<IPhotoStore>(sp => sp.GetRequiredService<LocalPhotoStore>());
        services.AddSingleton(sp =>
        {
            var o = sp.GetRequiredService<IOptions<StorageOptions>>().Value;
            return new PhotoPolicy
            {
                MaxUploadBytes = o.MaxUploadBytes,
                MaxPixels = o.MaxPixels,
                MaxDimension = o.MaxDimension,
                MaxPhotosPerResult = o.MaxPhotosPerResult,
            };
        });
        services.AddScoped<PhotoMaintenance>();

        // ---- バックアップ状態（WEB-ADM-014）----
        services.Configure<BackupOptions>(configuration.GetSection(BackupOptions.SectionName));
        services.AddSingleton<IBackupStatusReader>(sp =>
        {
            var o = sp.GetRequiredService<IOptions<BackupOptions>>().Value;
            var root = Path.IsPathRooted(o.RootPath) ? o.RootPath : Path.Combine(environment.ContentRootPath, o.RootPath);
            return new FileBackupStatusReader(root, sp.GetRequiredService<ILogger<FileBackupStatusReader>>());
        });
        services.AddSingleton(sp =>
        {
            var o = sp.GetRequiredService<IOptions<BackupOptions>>().Value;
            return new BackupPolicy { WarnAfterHours = o.WarnAfterHours, MaxListed = o.MaxListed };
        });
        services.AddHostedService<PhotoReconcileWorker>();

        services
            .AddIdentity<ApplicationUser, IdentityRole<Guid>>(options =>
            {
                options.User.RequireUniqueEmail = false;
                options.User.AllowedUserNameCharacters =
                    "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-._@";
                options.Password.RequiredLength = 10;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                options.SignIn.RequireConfirmedAccount = false;
            })
            .AddEntityFrameworkStores<InspectionDbContext>()
            .AddClaimsPrincipalFactory<AppClaimsPrincipalFactory>()
            .AddDefaultTokenProviders();

        // ロール変更・無効化が既存セッションへ反映されるまでの最大時間
        services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(1));

        return services;
    }
}
