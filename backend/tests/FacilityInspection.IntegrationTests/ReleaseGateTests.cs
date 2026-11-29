using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using FacilityInspection.Application.Common;
using FacilityInspection.Application.Inspections;
using FacilityInspection.Application.Photos;
using FacilityInspection.Domain.Inspections;
using FacilityInspection.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using static FacilityInspection.IntegrationTests.ApiSession;

namespace FacilityInspection.IntegrationTests;

/// <summary>
/// VPS 公開前の必須ゲート（詳細設計書 15.5）のうち、DB 制約・トランザクション・Cookie 期限の確認。
/// DB-04 / DB-05：アプリの検証をすり抜けても DB の UNIQUE が二重作成を止める。
/// DB-07：完了の直前に別端末が写真を追加したら、古い Revision の完了は拒否される。
/// DB-08：監査ログが書けなければ業務の変更も残らない。
/// API-04：期限切れの Cookie では操作できない。
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class ReleaseGateTests(ApiFixture api)
{
    // 3x2 の実画像（PhotoApiTests と同じ）
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAMAAAACCAIAAAASFvFNAAAAFElEQVR4XmM8wcXFAAZMEIqBgQEAEHIA4I25BfcAAAAASUVORK5CYII=");

    [Fact] // DB-04：1つの予定に点検（実績）は1件だけ
    public async Task Db04_a_schedule_cannot_have_two_inspections()
    {
        var admin = await api.LoginAsync("admin");
        var schedule = await TestScenario.CreateScheduleAsync(admin, TestScenario.Today.AddDays(5));

        await using var scope = api.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<InspectionDbContext>();
        db.Inspections.Add(new Inspection(Guid.CreateVersion7(), schedule.Id, DateTimeOffset.UtcNow));

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        var pg = Assert.IsType<PostgresException>(ex.InnerException);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, pg.SqlState);
        Assert.Equal("ux_inspections_schedule", pg.ConstraintName);
        Assert.Equal(1, await CountAsync(db, "SELECT count(*) FROM inspections WHERE inspection_schedule_id = @id", schedule.Id));
    }

    [Fact] // DB-05：1つの点検の同じテンプレート項目に結果は1件だけ
    public async Task Db05_an_inspection_cannot_have_two_results_for_the_same_item()
    {
        var admin = await api.LoginAsync("admin");
        var inspector = await api.LoginAsync("inspector2");
        var schedule = await TestScenario.CreateScheduleAsync(admin, TestScenario.Today.AddDays(5));
        var started = await TestScenario.StartAsync(inspector, schedule);
        var resultId = started.Results[0].Id;

        await using var scope = api.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<InspectionDbContext>();

        // 既存の結果の行を、id だけ変えてそのまま複製する（列が増えても SQL を直さなくてよい形）
        var ex = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlAsync($"""
            INSERT INTO inspection_results
            SELECT (jsonb_populate_record(r, jsonb_build_object('id', gen_random_uuid()))).*
            FROM inspection_results r
            WHERE r.id = {resultId}
            """));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, ex.SqlState);
        Assert.Equal("ux_results_inspection_item", ex.ConstraintName);
        Assert.Equal(started.Results.Count, await CountAsync(db, "SELECT count(*) FROM inspection_results WHERE inspection_id = @id", started.Id));
    }

    [Fact] // DB-07：別の端末が写真を追加したあと、古い画面のまま完了しようとすると 409。読み直せば完了できる
    public async Task Db07_completion_with_a_revision_older_than_a_photo_upload_is_rejected()
    {
        var admin = await api.LoginAsync("admin");
        var deviceA = await api.LoginAsync("inspector2");
        var deviceB = await api.LoginAsync("inspector2");
        var schedule = await TestScenario.CreateScheduleAsync(admin, TestScenario.Today.AddDays(6));
        var started = await TestScenario.StartAsync(deviceA, schedule);
        var saved = await TestScenario.FillAsync(deviceA, started);

        // 端末B：同じ点検の画面を開いて写真を追加（Revision が進む）
        var onB = await deviceB.GetJsonAsync<InspectionDetailDto>($"/api/v1/inspections/{started.Id}");
        Assert.Equal(saved.Revision, onB.Revision);
        var uploaded = await ReadAsync<PhotoUploadedResponse>(
            await deviceB.PostMultipartAsync(
                $"/api/v1/inspections/{started.Id}/results/{started.Results[0].Id}/photos", PhotoForm(onB.Revision)),
            HttpStatusCode.Created);
        Assert.Equal(saved.Revision + 1, uploaded.Revision);

        // 端末A：写真の追加を知らないまま完了 → 拒否され、点検は実施中のまま
        await AssertProblemAsync(
            await deviceA.PostAsync($"/api/v1/inspections/{started.Id}/complete", new { expectedRevision = saved.Revision }),
            HttpStatusCode.Conflict, ErrorCodes.StaleRevision);
        var current = await deviceA.GetJsonAsync<InspectionDetailDto>($"/api/v1/inspections/{started.Id}");
        Assert.Equal(InspectionStatus.InProgress, current.Status);
        Assert.Equal(uploaded.Revision, current.Revision);

        // 読み直した Revision なら完了でき、写真も残っている
        await ReadAsync<InspectionStateResponse>(
            await deviceA.PostAsync($"/api/v1/inspections/{started.Id}/complete", new { expectedRevision = current.Revision }), HttpStatusCode.OK);
        var completed = await admin.GetJsonAsync<InspectionDetailDto>($"/api/v1/inspections/{started.Id}");
        Assert.Equal(InspectionStatus.Completed, completed.Status);
        Assert.Single(completed.Results.Single(r => r.Id == started.Results[0].Id).Photos);
    }

    [Fact] // DB-08：監査ログの書き込みが失敗したら、点検の完了も取り消される（同一トランザクション）
    public async Task Db08_business_change_is_rolled_back_when_the_audit_write_fails()
    {
        var admin = await api.LoginAsync("admin");
        var inspector = await api.LoginAsync("inspector2");
        var schedule = await TestScenario.CreateScheduleAsync(admin, TestScenario.Today.AddDays(7));
        var started = await TestScenario.StartAsync(inspector, schedule);
        var saved = await TestScenario.FillAsync(inspector, started);

        await using var scope = api.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<InspectionDbContext>();
        var trigger = "test_fail_audit_" + Guid.NewGuid().ToString("N")[..8];

        // この点検の「完了」の監査ログだけを失敗させるトリガー（他のテストには影響しない）
        var targetId = started.Id.ToString();
        var actionType = ((short)Domain.AuditLogs.AuditActionType.InspectionComplete).ToString(CultureInfo.InvariantCulture);
        await db.Database.ExecuteSqlRawAsync($"""
            CREATE FUNCTION {trigger}() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
              IF NEW.entity_id = '{targetId}'::uuid AND NEW.action_type = {actionType} THEN
                RAISE EXCEPTION 'audit write failed (test)';
              END IF;
              RETURN NEW;
            END $$;
            CREATE TRIGGER {trigger} BEFORE INSERT ON audit_logs FOR EACH ROW EXECUTE FUNCTION {trigger}();
            """);
        try
        {
            var failed = await inspector.PostAsync($"/api/v1/inspections/{started.Id}/complete", new { expectedRevision = saved.Revision });
            await AssertProblemAsync(failed, HttpStatusCode.InternalServerError, ErrorCodes.InternalError);
            Assert.DoesNotContain("audit write failed", await failed.Content.ReadAsStringAsync(), StringComparison.Ordinal);

            var after = await inspector.GetJsonAsync<InspectionDetailDto>($"/api/v1/inspections/{started.Id}");
            Assert.Equal(InspectionStatus.InProgress, after.Status);
            Assert.Equal(saved.Revision, after.Revision);
            Assert.Null(after.CompletedAtUtc);
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync($"DROP TRIGGER IF EXISTS {trigger} ON audit_logs; DROP FUNCTION IF EXISTS {trigger}();");
        }

        // 監査が書ける状態に戻れば、同じ Revision で完了できる
        await ReadAsync<InspectionStateResponse>(
            await inspector.PostAsync($"/api/v1/inspections/{started.Id}/complete", new { expectedRevision = saved.Revision }), HttpStatusCode.OK);
    }

    [Fact] // API-04：Cookie の有効期限（既定 480 分）を過ぎたら、参照も更新も 401
    public async Task Api04_expired_cookie_is_rejected()
    {
        var clock = new ShiftableTimeProvider();
        await using var factory = api.Factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            services.AddSingleton<TimeProvider>(clock)));
        var expireMinutes = factory.Services.GetRequiredService<IConfiguration>().GetValue("Authentication:ExpireMinutes", 480);

        // 期限の直前はまだ使える
        var early = TestScenario.Session(factory);
        Assert.Equal(HttpStatusCode.OK, (await TestScenario.LoginAsync(early, "inspector3", ApiFixture.InspectorPassword)).StatusCode);
        clock.Offset = TimeSpan.FromMinutes(expireMinutes - 1);
        Assert.Equal(HttpStatusCode.OK, (await early.GetAsync("/api/v1/auth/me")).StatusCode);

        // 期限を過ぎると 401（スライド延長されない長さの放置）
        clock.Offset = TimeSpan.Zero;
        var late = TestScenario.Session(factory);
        Assert.Equal(HttpStatusCode.OK, (await TestScenario.LoginAsync(late, "inspector3", ApiFixture.InspectorPassword)).StatusCode);
        clock.Offset = TimeSpan.FromMinutes(expireMinutes + 1);
        await AssertProblemAsync(await late.GetAsync("/api/v1/auth/me"), HttpStatusCode.Unauthorized, ErrorCodes.Unauthenticated);
        await AssertProblemAsync(
            await late.PutAsync("/api/v1/inspections/00000000-0000-0000-0000-000000000000/draft", new { expectedRevision = 1, items = Array.Empty<object>() }),
            HttpStatusCode.Unauthorized, ErrorCodes.Unauthenticated);
    }

    private static MultipartFormDataContent PhotoForm(long expectedRevision)
    {
        var file = new ByteArrayContent(Png);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        return new MultipartFormDataContent
        {
            { file, "file", "別端末.png" },
            { new StringContent(expectedRevision.ToString(CultureInfo.InvariantCulture)), "expectedRevision" },
        };
    }

    private static async Task<long> CountAsync(InspectionDbContext db, string sql, Guid id)
    {
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
        {
            await connection.OpenAsync();
        }

        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("id", id);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    /// <summary>「今」を進められる時計（Cookie の期限切れを待たずに確かめるため）。</summary>
    private sealed class ShiftableTimeProvider : TimeProvider
    {
        public TimeSpan Offset { get; set; }

        public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + Offset;
    }
}
