using System.Net;
using System.Text.Json;
using FacilityInspection.Application.AuditLogs;
using FacilityInspection.Application.Common;
using FacilityInspection.Application.Dashboard;
using FacilityInspection.Application.Masters.Equipments;
using FacilityInspection.Application.Masters.FactorySites;
using FacilityInspection.Application.Masters.Locations;
using FacilityInspection.Application.Masters.Operators;
using FacilityInspection.Application.Masters.Templates;
using FacilityInspection.Application.Operations;
using FacilityInspection.Application.Schedules;
using FacilityInspection.Domain.AuditLogs;
using static FacilityInspection.IntegrationTests.ApiSession;

namespace FacilityInspection.IntegrationTests;

/// <summary>ダッシュボード（WEB-ADM-001）・監査ログ（WEB-ADM-013）・バックアップ状態（WEB-ADM-014）。</summary>
[Collection(ApiCollection.Name)]
public sealed class OperationsApiTests(ApiFixture api)
{
    private static readonly DateOnly Tomorrow = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(9)).AddDays(1);

    [Fact]
    public async Task Dashboard_counts_new_schedule_and_is_manager_only()
    {
        var admin = await api.LoginAsync("admin");
        var url = $"/api/v1/dashboard?date={Tomorrow:yyyy-MM-dd}";
        var before = await admin.GetJsonAsync<DashboardDto>(url);

        var schedule = await CreateScheduleAsync(admin, Tomorrow);
        var after = await admin.GetJsonAsync<DashboardDto>(url);

        Assert.Equal(Tomorrow, after.Date);
        Assert.Equal(before.Today.Total + 1, after.Today.Total);
        Assert.Equal(before.Today.NotStarted + 1, after.Today.NotStarted);
        Assert.Equal(7, after.Trend.Count);
        Assert.Equal(after.Today.Total, after.Trend[^1].Total);
        Assert.Equal(Tomorrow.AddDays(-29), after.Abnormal.From);
        Assert.True(after.PendingApprovals.Count <= 5 && after.RecentAbnormal.Count <= 5);
        Assert.NotNull(schedule.InspectionId);

        // 予定のない日は進捗率 null
        var empty = await admin.GetJsonAsync<DashboardDto>("/api/v1/dashboard?date=2099-01-01");
        Assert.Equal(0, empty.Today.Total);
        Assert.Null(empty.Today.ProgressRate);

        await AssertProblemAsync(await admin.GetAsync("/api/v1/dashboard?trendDays=0"), HttpStatusCode.UnprocessableEntity, "validation_failed");
        var inspector = await api.LoginAsync("inspector1");
        await AssertProblemAsync(await inspector.GetAsync("/api/v1/dashboard"), HttpStatusCode.Forbidden, "forbidden");
    }

    [Fact]
    public async Task Audit_logs_can_be_searched_by_entity_action_and_result()
    {
        // ログイン失敗（利用者不明）を1件発生させる
        var failed = await api.Anonymous().PostAsync("/api/v1/auth/login", new { loginId = "no-such-user-" + Guid.NewGuid().ToString("N")[..6], password = "x" });
        Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);

        var admin = await api.LoginAsync("admin");
        var schedule = await CreateScheduleAsync(admin, Tomorrow.AddDays(2));
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(9));

        var byEntity = await admin.GetJsonAsync<PagedResult<AuditLogDto>>($"/api/v1/audit-logs?entityId={schedule.Id}");
        var created = Assert.Single(byEntity.Items);
        Assert.Equal(AuditActionType.Create, created.ActionType);
        Assert.Equal(AuditEntityType.InspectionSchedule, created.EntityType);
        Assert.Equal(10, byEntity.PageSize);
        Assert.False(string.IsNullOrEmpty(created.OperatorName));
        Assert.Equal(schedule.ScheduledDate.ToString("yyyy-MM-dd"), created.After!.Value.GetProperty("scheduledDate").GetString());

        var loginFailures = await admin.GetJsonAsync<PagedResult<AuditLogDto>>(
            $"/api/v1/audit-logs?actionType=LoginFailed&succeeded=false&from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}");
        Assert.True(loginFailures.TotalCount >= 1);
        Assert.All(loginFailures.Items, x => Assert.False(x.Succeeded));

        // 監査ログにパスワードが含まれない
        var recent = await admin.GetJsonAsync<PagedResult<AuditLogDto>>("/api/v1/audit-logs?pageSize=100");
        Assert.DoesNotContain(recent.Items, x => JsonSerializer.Serialize(x, Json).Contains(ApiFixture.ManagerPassword, StringComparison.Ordinal));
        Assert.DoesNotContain(recent.Items, x => JsonSerializer.Serialize(x, Json).Contains(ApiFixture.InspectorPassword, StringComparison.Ordinal));

        await AssertProblemAsync(await admin.GetAsync("/api/v1/audit-logs?sort=bogus"), HttpStatusCode.UnprocessableEntity, "validation_failed");
        var inspector = await api.LoginAsync("inspector1");
        await AssertProblemAsync(await inspector.GetAsync("/api/v1/audit-logs"), HttpStatusCode.Forbidden, "forbidden");
    }

    [Fact]
    public async Task Backup_status_reflects_manifests()
    {
        var admin = await api.LoginAsync("admin");

        // 記録なし
        foreach (var dir in Directory.Exists(api.BackupRoot) ? Directory.GetDirectories(api.BackupRoot) : [])
        {
            Directory.Delete(dir, recursive: true);
        }

        Assert.Equal(BackupHealth.None, (await admin.GetJsonAsync<BackupStatusDto>("/api/v1/operations/backups")).Status);

        await WriteManifestAsync("20261101T000000Z", DateTimeOffset.UtcNow.AddHours(-50), succeeded: true);
        var stale = await admin.GetJsonAsync<BackupStatusDto>("/api/v1/operations/backups");
        Assert.Equal(BackupHealth.Stale, stale.Status);

        await WriteManifestAsync("20261102T000000Z", DateTimeOffset.UtcNow.AddHours(-1), succeeded: true);
        var ok = await admin.GetJsonAsync<BackupStatusDto>("/api/v1/operations/backups");
        Assert.Equal(BackupHealth.Ok, ok.Status);
        Assert.Equal(2, ok.Recent.Count);
        Assert.Equal("20261102T000000Z", ok.Recent[0].BackupSetId);

        await WriteManifestAsync("20261103T000000Z", DateTimeOffset.UtcNow.AddMinutes(-5), succeeded: false);
        var failed = await admin.GetJsonAsync<BackupStatusDto>("/api/v1/operations/backups");
        Assert.Equal(BackupHealth.Failed, failed.Status);
        Assert.False(failed.LastAttemptSucceeded);
        Assert.NotNull(failed.LastSuccessAtUtc);

        // 壊れたマニフェストは無視される
        Directory.CreateDirectory(Path.Combine(api.BackupRoot, "broken"));
        await File.WriteAllTextAsync(Path.Combine(api.BackupRoot, "broken", "manifest.json"), "{ not json");
        Assert.Equal(3, (await admin.GetJsonAsync<BackupStatusDto>("/api/v1/operations/backups")).Recent.Count);

        var inspector = await api.LoginAsync("inspector1");
        await AssertProblemAsync(await inspector.GetAsync("/api/v1/operations/backups"), HttpStatusCode.Forbidden, "forbidden");
    }

    private async Task WriteManifestAsync(string setId, DateTimeOffset startedAt, bool succeeded)
    {
        var dir = Path.Combine(api.BackupRoot, setId);
        Directory.CreateDirectory(dir);
        var manifest = new
        {
            backupSetId = setId,
            startedAtUtc = startedAt,
            finishedAtUtc = startedAt.AddMinutes(1),
            succeeded,
            databaseFile = "db.dump",
            databaseBytes = 1024,
            databaseSha256 = new string('a', 64),
            photoCount = 0,
            photoBytes = 0,
            message = succeeded ? null : "pg_dump failed",
        };
        await File.WriteAllTextAsync(Path.Combine(dir, "manifest.json"), JsonSerializer.Serialize(manifest));
    }

    private static async Task<ScheduleDto> CreateScheduleAsync(ApiSession admin, DateOnly date)
    {
        var suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var site = await ReadAsync<FactorySiteDto>(
            await admin.PostAsync("/api/v1/factory-sites", new { code = "O-" + suffix, name = "運用テスト工場" }), HttpStatusCode.Created);
        var location = await ReadAsync<LocationDto>(
            await admin.PostAsync("/api/v1/locations", new { factorySiteId = site.Id, code = "L1", name = "機械室" }), HttpStatusCode.Created);
        var equipment = await ReadAsync<EquipmentDto>(
            await admin.PostAsync("/api/v1/equipments", new { locationId = location.Id, equipmentCode = "OAC-" + suffix, name = "運用テスト設備", equipmentType = "AirCompressor" }),
            HttpStatusCode.Created);
        var template = Assert.Single((await admin.GetJsonAsync<PagedResult<TemplateSummaryDto>>(
            "/api/v1/templates?templateCode=AIR-COMPRESSOR-DAILY&activeOnly=true")).Items);
        var assignee = Assert.Single((await admin.GetJsonAsync<PagedResult<OperatorDto>>(
            "/api/v1/operators?q=inspector2&role=Inspector")).Items);
        return await ReadAsync<ScheduleDto>(
            await admin.PostAsync("/api/v1/schedules", new
            {
                scheduledDate = date.ToString("yyyy-MM-dd"),
                equipmentId = equipment.Id,
                inspectionTemplateId = template.Id,
                assignedOperatorId = assignee.Id,
            }),
            HttpStatusCode.Created);
    }
}
