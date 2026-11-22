using System.Net;
using System.Net.Http.Headers;
using FacilityInspection.Application.Common;
using FacilityInspection.Application.Inspections;
using FacilityInspection.Application.Masters.Equipments;
using FacilityInspection.Application.Masters.FactorySites;
using FacilityInspection.Application.Masters.Locations;
using FacilityInspection.Application.Masters.Operators;
using FacilityInspection.Application.Masters.Templates;
using FacilityInspection.Application.Photos;
using FacilityInspection.Application.Schedules;
using FacilityInspection.Domain.Inspections;
using FacilityInspection.Infrastructure.Persistence;
using FacilityInspection.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static FacilityInspection.IntegrationTests.ApiSession;

namespace FacilityInspection.IntegrationTests;

/// <summary>写真（API-07・API-08・API-09・AC-11）。</summary>
[Collection(ApiCollection.Name)]
public sealed class PhotoApiTests(ApiFixture api)
{
    // 3x2 の実画像
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAMAAAACCAIAAAASFvFNAAAAFElEQVR4XmM8wcXFAAZMEIqBgQEAEHIA4I25BfcAAAAASUVORK5CYII=");

    private static readonly byte[] Webp = Convert.FromBase64String(
        "UklGRjwAAABXRUJQVlA4IDAAAADQAQCdASoDAAIAAUAmJaACdLoB+AADsAD+9hNf/izkYjs83/4E78Cd+BO/8AAAAAA=");

    private static readonly DateOnly Tomorrow = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(9)).AddDays(1);

    [Fact] // AC-11 / API-08：登録・認可付き取得・削除
    public async Task Upload_read_and_delete_photo()
    {
        var ctx = await Arrange.CreateAsync(api);
        var resultId = ctx.Started.Results[0].Id;

        var uploaded = await ReadAsync<PhotoUploadedResponse>(
            await ctx.Inspector.PostMultipartAsync(ctx.UploadUrl(resultId), Form(Png, "現場.png", ctx.Started.Revision, "外観の様子")),
            HttpStatusCode.Created);
        Assert.Equal(PhotoStorageState.Ready, uploaded.StorageState);
        Assert.Equal("image/png", uploaded.ContentType);
        Assert.Equal((3, 2), (uploaded.Width, uploaded.Height));
        Assert.Equal(ctx.Started.Revision + 1, uploaded.Revision);

        // 担当者・管理者は取得でき、他の Inspector・未認証は不可
        var ownerResponse = await ctx.Inspector.GetAsync(uploaded.ContentUrl);
        Assert.Equal(HttpStatusCode.OK, ownerResponse.StatusCode);
        Assert.Equal("image/png", ownerResponse.Content.Headers.ContentType!.MediaType);
        Assert.Equal(Png, await ownerResponse.Content.ReadAsByteArrayAsync());
        Assert.Contains("nosniff", ownerResponse.Headers.GetValues("X-Content-Type-Options"));
        Assert.Equal(HttpStatusCode.OK, (await ctx.Admin.GetAsync(uploaded.ContentUrl)).StatusCode);
        var other = await api.LoginAsync("inspector1");
        await AssertProblemAsync(await other.GetAsync(uploaded.ContentUrl), HttpStatusCode.NotFound, "not_found");
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.Anonymous().GetAsync(uploaded.ContentUrl)).StatusCode);

        // 詳細に表示される（パスは返さない）
        var detail = await ctx.Inspector.GetJsonAsync<InspectionDetailDto>($"/api/v1/inspections/{ctx.Started.Id}");
        var photo = Assert.Single(detail.Results.Single(r => r.Id == resultId).Photos);
        Assert.Equal("外観の様子", photo.Caption);
        Assert.Equal(uploaded.ContentUrl, photo.ContentUrl);

        // 二重送信は 409、古い Revision は 409
        await AssertProblemAsync(
            await ctx.Inspector.PostMultipartAsync(ctx.UploadUrl(resultId), Form(Png, "現場.png", uploaded.Revision)),
            HttpStatusCode.Conflict, "photo_duplicate");
        await AssertProblemAsync(
            await ctx.Inspector.DeleteAsync($"/api/v1/photos/{uploaded.PhotoId}?expectedRevision={ctx.Started.Revision}"),
            HttpStatusCode.Conflict, "stale_revision");

        var deleted = await ReadAsync<PhotoDeletedResponse>(
            await ctx.Inspector.DeleteAsync($"/api/v1/photos/{uploaded.PhotoId}?expectedRevision={uploaded.Revision}"),
            HttpStatusCode.OK);
        Assert.Equal(uploaded.Revision + 1, deleted.Revision);
        await AssertProblemAsync(await ctx.Inspector.GetAsync(uploaded.ContentUrl), HttpStatusCode.NotFound, "not_found");
        var after = await ctx.Inspector.GetJsonAsync<InspectionDetailDto>($"/api/v1/inspections/{ctx.Started.Id}");
        Assert.Empty(after.Results.Single(r => r.Id == resultId).Photos);

        // ファイルは trash に退避されている
        await using var scope = api.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<InspectionDbContext>();
        var key = await db.InspectionPhotos.Where(p => p.Id == uploaded.PhotoId).Select(p => p.StorageKey).SingleAsync();
        Assert.True(File.Exists(Path.Combine(api.PhotoRoot, "trash", key)));
        Assert.False(File.Exists(Path.Combine(api.PhotoRoot, "active", key)));
    }

    [Fact] // API-07：画像でないファイル・拡張子不一致・権限外は拒否
    public async Task Invalid_uploads_are_rejected()
    {
        var ctx = await Arrange.CreateAsync(api);
        var resultId = ctx.Started.Results[0].Id;
        var rev = ctx.Started.Revision;

        await AssertProblemAsync(
            await ctx.Inspector.PostMultipartAsync(ctx.UploadUrl(resultId), Form("<script>alert(1)</script>"u8.ToArray(), "evil.png", rev)),
            HttpStatusCode.UnprocessableEntity, "photo_invalid");
        await AssertProblemAsync(
            await ctx.Inspector.PostMultipartAsync(ctx.UploadUrl(resultId), Form(Png, "photo.jpg", rev)),
            HttpStatusCode.UnprocessableEntity, "photo_invalid");
        await AssertProblemAsync(
            await ctx.Inspector.PostMultipartAsync(ctx.UploadUrl(resultId), Form(Png, "photo.png", rev), withCsrf: false),
            HttpStatusCode.BadRequest, "csrf_invalid");
        await AssertProblemAsync(
            await ctx.Admin.PostMultipartAsync(ctx.UploadUrl(resultId), Form(Png, "photo.png", rev)),
            HttpStatusCode.Forbidden, "forbidden");
        var other = await api.LoginAsync("inspector1");
        await AssertProblemAsync(
            await other.PostMultipartAsync(ctx.UploadUrl(resultId), Form(Png, "photo.png", rev)),
            HttpStatusCode.NotFound, "not_found");

        // 拒否したファイルは staging に残らない（Revision も進まない）
        Assert.Empty(Directory.GetFiles(Path.Combine(api.PhotoRoot, "staging")));
        var detail = await ctx.Inspector.GetJsonAsync<InspectionDetailDto>($"/api/v1/inspections/{ctx.Started.Id}");
        Assert.Equal(rev, detail.Revision);
    }

    [Fact] // 詳細設計書 6.5 の 5・8.3：未確定の写真があると完了できず、整理ジョブで回復する
    public async Task Completion_waits_for_staging_photos_and_maintenance_recovers()
    {
        var ctx = await Arrange.CreateAsync(api);
        var resultId = ctx.Started.Results[0].Id;
        var uploaded = await ReadAsync<PhotoUploadedResponse>(
            await ctx.Inspector.PostMultipartAsync(ctx.UploadUrl(resultId), Form(Webp, "photo.webp", ctx.Started.Revision)),
            HttpStatusCode.Created);
        Assert.Equal("image/webp", uploaded.ContentType);

        // ファイル確定の途中で失敗した状態を再現：DB を Staging、ファイルを staging に戻す
        string key;
        await using (var scope = api.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<InspectionDbContext>();
            key = await db.InspectionPhotos.Where(p => p.Id == uploaded.PhotoId).Select(p => p.StorageKey).SingleAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE inspection_photos SET storage_state = 'Staging' WHERE id = {uploaded.PhotoId}");
            File.Move(Path.Combine(api.PhotoRoot, "active", key), Path.Combine(api.PhotoRoot, "staging", key));
        }

        var draft = await ReadAsync<InspectionStateResponse>(
            await ctx.Inspector.PutAsync($"/api/v1/inspections/{ctx.Started.Id}/draft", ctx.FilledDraft(uploaded.Revision)), HttpStatusCode.OK);
        await AssertProblemAsync(
            await ctx.Inspector.PostAsync($"/api/v1/inspections/{ctx.Started.Id}/complete", new { expectedRevision = draft.Revision }),
            HttpStatusCode.Conflict, "photos_not_ready");
        await AssertProblemAsync(await ctx.Inspector.GetAsync(uploaded.ContentUrl), HttpStatusCode.NotFound, "not_found");

        await using (var scope = api.Factory.Services.CreateAsyncScope())
        {
            var report = await scope.ServiceProvider.GetRequiredService<PhotoMaintenance>().RunOnceAsync();
            Assert.True(report.Promoted >= 1);
        }

        Assert.True(File.Exists(Path.Combine(api.PhotoRoot, "active", key)));
        Assert.Equal(HttpStatusCode.OK, (await ctx.Inspector.GetAsync(uploaded.ContentUrl)).StatusCode);
        await ReadAsync<InspectionStateResponse>(
            await ctx.Inspector.PostAsync($"/api/v1/inspections/{ctx.Started.Id}/complete", new { expectedRevision = draft.Revision }),
            HttpStatusCode.OK);

        // 完了後は写真の追加・削除不可
        await AssertProblemAsync(
            await ctx.Inspector.PostMultipartAsync(ctx.UploadUrl(resultId), Form(Png, "late.png", draft.Revision + 1)),
            HttpStatusCode.Conflict, "invalid_transition");
    }

    [Fact] // 要件定義書 5.4：未参照 staging は1時間後に退避、trash は30日後に削除
    public async Task Maintenance_moves_orphans_and_purges_old_trash()
    {
        var staging = Path.Combine(api.PhotoRoot, "staging");
        var trash = Path.Combine(api.PhotoRoot, "trash");
        Directory.CreateDirectory(staging);
        Directory.CreateDirectory(trash);

        var orphan = Guid.NewGuid().ToString("N");
        var fresh = Guid.NewGuid().ToString("N");
        var oldTrash = Guid.NewGuid().ToString("N");
        await File.WriteAllBytesAsync(Path.Combine(staging, orphan), Png);
        File.SetLastWriteTimeUtc(Path.Combine(staging, orphan), DateTime.UtcNow.AddHours(-2));
        await File.WriteAllBytesAsync(Path.Combine(staging, fresh), Png);
        await File.WriteAllBytesAsync(Path.Combine(trash, oldTrash), Png);
        File.SetLastWriteTimeUtc(Path.Combine(trash, oldTrash), DateTime.UtcNow.AddDays(-31));

        await using var scope = api.Factory.Services.CreateAsyncScope();
        var report = await scope.ServiceProvider.GetRequiredService<PhotoMaintenance>().RunOnceAsync();

        Assert.True(report.OrphansTrashed >= 1 && report.Purged >= 1);
        Assert.False(File.Exists(Path.Combine(staging, orphan)));
        Assert.True(File.Exists(Path.Combine(trash, orphan)));
        Assert.True(File.Exists(Path.Combine(staging, fresh)));   // 1時間以内は残す
        Assert.False(File.Exists(Path.Combine(trash, oldTrash)));

        File.Delete(Path.Combine(staging, fresh));
    }

    private static MultipartFormDataContent Form(byte[] bytes, string fileName, long expectedRevision, string? caption = null)
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream"); // クライアントの型は信用されない
        var form = new MultipartFormDataContent
        {
            { file, "file", fileName },
            { new StringContent(expectedRevision.ToString(System.Globalization.CultureInfo.InvariantCulture)), "expectedRevision" },
        };
        if (caption is not null)
        {
            form.Add(new StringContent(caption), "caption");
        }

        return form;
    }

    private sealed class Arrange
    {
        public required ApiSession Admin { get; init; }

        public required ApiSession Inspector { get; init; }

        public required InspectionDetailDto Started { get; init; }

        public string UploadUrl(Guid resultId) => $"/api/v1/inspections/{Started.Id}/results/{resultId}/photos";

        public object FilledDraft(long revision) => new
        {
            expectedRevision = revision,
            items = Started.Results.Select(r => new
            {
                templateItemId = r.TemplateItemId,
                checkValue = r.InputType is Domain.InspectionTemplates.InspectionInputType.NormalAbnormal
                    or Domain.InspectionTemplates.InspectionInputType.DoneNotDone ? true : (bool?)null,
                numericValue = r.InputType == Domain.InspectionTemplates.InspectionInputType.Numeric ? 0.7m : (decimal?)null,
                textValue = (string?)null,
                comment = (string?)null,
            }).ToArray(),
        };

        public static async Task<Arrange> CreateAsync(ApiFixture api)
        {
            var admin = await api.LoginAsync("admin");
            var suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
            var site = await ReadAsync<FactorySiteDto>(
                await admin.PostAsync("/api/v1/factory-sites", new { code = "P-" + suffix, name = "写真テスト工場" }), HttpStatusCode.Created);
            var location = await ReadAsync<LocationDto>(
                await admin.PostAsync("/api/v1/locations", new { factorySiteId = site.Id, code = "L1", name = "機械室" }), HttpStatusCode.Created);
            var equipment = await ReadAsync<EquipmentDto>(
                await admin.PostAsync("/api/v1/equipments", new { locationId = location.Id, equipmentCode = "PAC-" + suffix, name = "写真テスト設備", equipmentType = "AirCompressor" }),
                HttpStatusCode.Created);
            var template = Assert.Single((await admin.GetJsonAsync<PagedResult<TemplateSummaryDto>>(
                "/api/v1/templates?templateCode=AIR-COMPRESSOR-DAILY&activeOnly=true")).Items);
            var assignee = Assert.Single((await admin.GetJsonAsync<PagedResult<OperatorDto>>(
                "/api/v1/operators?q=inspector2&role=Inspector")).Items);
            var schedule = await ReadAsync<ScheduleDto>(
                await admin.PostAsync("/api/v1/schedules", new
                {
                    scheduledDate = Tomorrow.ToString("yyyy-MM-dd"),
                    equipmentId = equipment.Id,
                    inspectionTemplateId = template.Id,
                    assignedOperatorId = assignee.Id,
                }),
                HttpStatusCode.Created);

            var inspector = await api.LoginAsync("inspector2");
            var started = await ReadAsync<InspectionDetailDto>(
                await inspector.PostAsync($"/api/v1/schedules/{schedule.Id}/start", new { expectedRevision = schedule.InspectionRevision }),
                HttpStatusCode.OK);
            return new Arrange { Admin = admin, Inspector = inspector, Started = started };
        }
    }
}
