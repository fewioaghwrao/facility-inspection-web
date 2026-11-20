using FacilityInspection.Application.Abstractions;
using FacilityInspection.Domain.AuditLogs;
using FacilityInspection.Domain.Equipments;
using FacilityInspection.Domain.Inspections;
using FacilityInspection.Domain.InspectionTemplates;
using FacilityInspection.Domain.Locations;
using FacilityInspection.Domain.Operators;
using FacilityInspection.Domain.Sites;
using FacilityInspection.Infrastructure.Identity;
using FacilityInspection.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FacilityInspection.Infrastructure.Seed;

/// <summary>
/// 架空の工場・設備・ユーザーを投入する。通常起動では実行せず、`--seed-demo` で明示実行する（要件定義書 4.4）。
/// 何度実行しても重複しない（既存データがあればスキップ）。
/// </summary>
public sealed class DemoDataSeeder(
    InspectionDbContext db,
    UserManager<ApplicationUser> userManager,
    RoleManager<IdentityRole<Guid>> roleManager,
    IClock clock,
    IAuditWriter audit,
    ILogger<DemoDataSeeder> logger)
{
    public async Task SeedAsync(string demoPassword, CancellationToken ct = default)
    {
        await EnsureRolesAsync();

        var manager = await EnsureUserAsync("admin", "保全 管理者（デモ）", RoleNames.MaintenanceManager, demoPassword);
        var inspector1 = await EnsureUserAsync("inspector1", "点検 太郎（デモ）", RoleNames.Inspector, demoPassword);
        var inspector2 = await EnsureUserAsync("inspector2", "点検 花子（デモ）", RoleNames.Inspector, demoPassword);

        if (await db.FactorySites.AnyAsync(ct))
        {
            logger.LogInformation("マスタデータが既に存在するため、工場・設備・予定の投入をスキップしました。");
            return;
        }

        var now = clock.UtcNow;
        var today = clock.TodayInBusinessZone;

        var site = new FactorySite(NewId(), "DEMO-F1", "デモ第1工場", "架空のデモ用工場", now);
        var utilityRoom = new Location(NewId(), site.Id, "UTIL-1F", "ユーティリティ室", "1F", null, now);
        var roof = new Location(NewId(), site.Id, "ROOF", "屋上機械置場", "R", null, now);

        var compressor = new Equipment(NewId(), utilityRoom.Id, "AC-001", "1号エアコンプレッサー", EquipmentType.AirCompressor, now);
        compressor.UpdateDetails(utilityRoom.Id, "1号エアコンプレッサー", "デモ機械工業", "DC-37", "SN-0001", new DateOnly(2020, 4, 1), null, now);
        var pump = new Equipment(NewId(), roof.Id, "CWP-001", "冷却水ポンプA", EquipmentType.CoolingWaterPump, now);

        var acTemplate = new InspectionTemplate(NewId(), "AIR-COMPRESSOR-DAILY", "エアコンプレッサー日常点検", EquipmentType.AirCompressor, 1, now);
        acTemplate.AddItem(NewId(), new ItemDefinition("外観・異音", InspectionInputType.NormalAbnormal, null, null, null, 0, true), now);
        acTemplate.AddItem(NewId(), new ItemDefinition("吐出圧力", InspectionInputType.Numeric, "MPa", 0.60m, 0.80m, 1, true), now);
        acTemplate.AddItem(NewId(), new ItemDefinition("ドレン排出", InspectionInputType.DoneNotDone, null, null, null, 2, true), now);
        acTemplate.AddItem(NewId(), new ItemDefinition("特記事項", InspectionInputType.Text, null, null, null, 3, false), now);
        acTemplate.Publish(now);
        acTemplate.Activate(now);

        var pumpTemplate = new InspectionTemplate(NewId(), "COOLING-PUMP-DAILY", "冷却水ポンプ日常点検", EquipmentType.CoolingWaterPump, 1, now);
        pumpTemplate.AddItem(NewId(), new ItemDefinition("漏水", InspectionInputType.NormalAbnormal, null, null, null, 0, true), now);
        pumpTemplate.AddItem(NewId(), new ItemDefinition("モーター温度", InspectionInputType.Numeric, "℃", null, 70m, 1, true), now);
        pumpTemplate.Publish(now);
        pumpTemplate.Activate(now);

        db.AddRange(site, utilityRoom, roof, compressor, pump, acTemplate, pumpTemplate);

        // 今日〜3日後の予定（予定作成時に NotStarted の点検実績を1件作る：要件定義書 5.1）
        for (var offset = 0; offset < 4; offset++)
        {
            var date = today.AddDays(offset);
            AddSchedule(date, compressor, acTemplate, offset % 2 == 0 ? inspector1 : inspector2, now, today);
            AddSchedule(date, pump, pumpTemplate, inspector1, now, today);
        }

        audit.Add(AuditActionType.Create, AuditEntityType.System, null, after: new { seed = "demo" }, operatorId: manager.Id);
        await db.SaveChangesAsync(ct);
        logger.LogInformation("デモデータを投入しました。");
    }

    private void AddSchedule(
        DateOnly date,
        Equipment equipment,
        InspectionTemplate template,
        Operator assignee,
        DateTimeOffset now,
        DateOnly today)
    {
        var schedule = new InspectionSchedule(NewId(), date, equipment.Id, template.Id, assignee.Id, null, today, now);
        var inspection = new Inspection(NewId(), schedule.Id, now);
        db.AddRange(schedule, inspection);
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
