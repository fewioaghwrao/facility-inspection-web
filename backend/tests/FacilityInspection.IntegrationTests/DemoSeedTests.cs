using System.Net;
using FacilityInspection.Domain.Inspections;
using FacilityInspection.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FacilityInspection.IntegrationTests;

/// <summary>
/// デモデータ（ApiFixture が起動時に投入）が実際の DB・写真ストレージ・認証で使える状態か。
/// 他のテストもデータを追加するため、件数は「以上」で確認する。
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class DemoSeedTests(ApiFixture api)
{
    [Fact]
    public async Task Seed_covers_every_inspection_state_and_masters()
    {
        await using var scope = api.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<InspectionDbContext>();

        Assert.True(await db.FactorySites.CountAsync(s => s.Code.StartsWith("DEMO-")) >= 2);
        Assert.True(await db.Equipments.CountAsync() >= 10);
        Assert.True(await db.InspectionTemplates.CountAsync(t => t.PublishedAtUtc != null && t.IsActive) >= 5);

        var statuses = await db.Inspections.Select(i => i.Status).Distinct().ToListAsync();
        // 未実施・実施中・完了・差戻し・承認済みがすべてある
        Assert.Equal(Enum.GetValues<InspectionStatus>().Length, statuses.Count);

        Assert.True(await db.InspectionResults.AnyAsync(r => r.IsAbnormal));
        Assert.True(await db.InspectionSchedules.AnyAsync(s => s.IsCancelled));
    }

    [Fact]
    public async Task Seeded_photos_are_stored_and_served()
    {
        Guid photoId;
        long fileSize;
        await using (var scope = api.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<InspectionDbContext>();
            var photos = await db.InspectionPhotos.Where(p => p.OriginalFileName!.EndsWith(".jpg")).ToListAsync();
            Assert.NotEmpty(photos);
            Assert.All(photos, p => Assert.Equal(PhotoStorageState.Ready, p.StorageState));
            (photoId, fileSize) = (photos[0].Id, photos[0].FileSize);
        }

        var admin = await api.LoginAsync("admin");
        var response = await admin.GetAsync($"/api/v1/photos/{photoId}/content");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/jpeg", response.Content.Headers.ContentType!.MediaType);
        Assert.Equal(fileSize, (await response.Content.ReadAsByteArrayAsync()).LongLength);
    }

    [Fact]
    public async Task Demo_users_log_in_with_role_passwords_and_inactive_user_cannot()
    {
        await api.LoginAsync("admin", ApiFixture.ManagerPassword);
        await api.LoginAsync("inspector3", ApiFixture.InspectorPassword);

        var inactive = await api.Anonymous().PostAsync(
            "/api/v1/auth/login", new { loginId = "inspector9", password = ApiFixture.InspectorPassword });
        Assert.Equal(HttpStatusCode.Unauthorized, inactive.StatusCode);
    }
}
