using FacilityInspection.Application.Abstractions;
using FacilityInspection.Domain.AuditLogs;
using FacilityInspection.Domain.Inspections;
using FacilityInspection.Domain.Operators;
using FacilityInspection.Infrastructure.Identity;
using FacilityInspection.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FacilityInspection.Infrastructure.Seed;

/// <summary>デモユーザーの初期パスワード（ロール別）。ローカル専用の値を appsettings.Development.json で渡す。</summary>
public sealed record DemoSeedPasswords(string Manager, string Inspector);

/// <summary>
/// 架空の工場・設備・ユーザーと、約6週間分の点検データ・サンプル写真を投入する。
/// 通常起動では実行せず、`--seed-demo` で明示実行する（要件定義書 4.4）。
/// ユーザーは無ければ作る。工場が1件でもあれば、それ以外の投入はスキップする（何度実行しても重複しない）。
/// 内容は <see cref="DemoDataBuilder"/> が組み立て、ここでは DB・写真ストレージへの保存だけを行う。
/// </summary>
public sealed class DemoDataSeeder(
    InspectionDbContext db,
    UserManager<ApplicationUser> userManager,
    RoleManager<IdentityRole<Guid>> roleManager,
    IPhotoStore photoStore,
    IClock clock,
    IAuditWriter audit,
    ILogger<DemoDataSeeder> logger)
{
    /// <summary>埋め込みリソースのサンプル写真（Seed/SamplePhotos/*.jpg）の名前の接頭辞。</summary>
    private const string SamplePhotoPrefix = "SamplePhotos/";

    public async Task SeedAsync(DemoSeedPasswords passwords, CancellationToken ct = default)
    {
        await EnsureRolesAsync();

        var now = clock.UtcNow;
        var manager = await EnsureUserAsync("admin", "保全 管理者", RoleNames.MaintenanceManager, passwords.Manager);
        var inspector1 = await EnsureUserAsync("inspector1", "点検 太郎", RoleNames.Inspector, passwords.Inspector);
        var inspector2 = await EnsureUserAsync("inspector2", "点検 花子", RoleNames.Inspector, passwords.Inspector);
        var inspector3 = await EnsureUserAsync("inspector3", "点検 次郎", RoleNames.Inspector, passwords.Inspector);

        // 無効な担当者の表示確認用（ログインできない）
        var retired = await EnsureUserAsync("inspector9", "点検 三郎（異動）", RoleNames.Inspector, passwords.Inspector);

        if (await db.FactorySites.AnyAsync(ct))
        {
            logger.LogInformation("マスタデータが既に存在するため、工場・設備・点検データの投入をスキップしました。");
            return;
        }

        if (retired.IsActive)
        {
            retired.Deactivate(now);
        }

        // 担当者画面の「最終ログイン」に値が出るように
        manager.RecordLogin(now.AddMinutes(-30));
        inspector1.RecordLogin(now.AddMinutes(-15));
        inspector2.RecordLogin(now.AddHours(-2));
        inspector3.RecordLogin(now.AddDays(-1));

        var data = DemoDataBuilder.Build(
            clock.TodayInBusinessZone,
            now,
            new DemoOperators(manager.Id, inspector1.Id, inspector2.Id, inspector3.Id));

        db.AddRange(data.Sites);
        db.AddRange(data.Locations);
        db.AddRange(data.Equipments);
        db.AddRange(data.Templates);
        db.AddRange(data.Schedules);
        db.AddRange(data.Inspections);
        db.AddRange(data.AuditLogs);
        await AddPhotosAsync(data.Photos, ct);

        audit.Add(AuditActionType.Create, AuditEntityType.System, null,
            after: new { seed = "demo", equipments = data.Equipments.Count, inspections = data.Inspections.Count, photos = data.Photos.Count },
            operatorId: manager.Id);
        await db.SaveChangesAsync(ct);

        logger.LogInformation(
            "デモデータを投入しました（設備 {Equipments} 台、点検 {Inspections} 件、写真 {Photos} 枚）。",
            data.Equipments.Count,
            data.Inspections.Count,
            data.Photos.Count);
    }

    /// <summary>
    /// サンプル写真を通常のアップロードと同じ手順（staging に保存 → active へ確定）でストレージに置き、メタデータを追加する。
    /// DB の保存に失敗した場合、確定済みのファイルは写真の整理ジョブが孤立ファイルとして片付ける。
    /// </summary>
    private async Task AddPhotosAsync(IReadOnlyList<DemoPhotoPlan> plans, CancellationToken ct)
    {
        var assembly = typeof(DemoDataSeeder).Assembly;
        foreach (var plan in plans)
        {
            await using var resource = assembly.GetManifestResourceStream(SamplePhotoPrefix + plan.SampleFileName)
                ?? throw new InvalidOperationException($"サンプル写真 {plan.SampleFileName} が埋め込まれていません。");
            var staged = await photoStore.SaveToStagingAsync(resource, long.MaxValue, ct);
            var photo = new InspectionPhoto(
                plan.PhotoId,
                plan.InspectionId,
                plan.ResultId,
                staged.StorageKey,
                plan.SampleFileName,
                "image/jpeg",
                staged.FileSize,
                staged.Sha256Hex,
                plan.Caption,
                displayOrder: 0,
                plan.CapturedAtUtc,
                plan.CapturedAtUtc);
            await photoStore.PromoteAsync(staged.StorageKey, ct);
            photo.MarkReady(plan.CapturedAtUtc);
            db.InspectionPhotos.Add(photo);
        }
    }

    private async Task EnsureRolesAsync()
    {
        foreach (var role in RoleNames.All)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                ThrowIfFailed(await roleManager.CreateAsync(new IdentityRole<Guid>(role) { Id = NewId() }), role);
            }
        }
    }

    private async Task<Operator> EnsureUserAsync(string loginId, string displayName, string role, string password)
    {
        var user = await userManager.FindByNameAsync(loginId);
        if (user is null)
        {
            user = new ApplicationUser { Id = NewId(), UserName = loginId };
            ThrowIfFailed(await userManager.CreateAsync(user, password), loginId);
            ThrowIfFailed(await userManager.AddToRoleAsync(user, role), loginId);
        }

        var op = await db.Operators.SingleOrDefaultAsync(o => o.AuthUserId == user.Id);
        if (op is null)
        {
            op = new Operator(NewId(), user.Id, displayName, clock.UtcNow);
            db.Operators.Add(op);
            await db.SaveChangesAsync();
        }

        return op;
    }

    private static Guid NewId() => Guid.CreateVersion7();

    private static void ThrowIfFailed(IdentityResult result, string target)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"{target} の作成に失敗しました: " + string.Join(", ", result.Errors.Select(e => e.Description)));
        }
    }
}
