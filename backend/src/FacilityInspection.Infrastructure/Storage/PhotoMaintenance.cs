using FacilityInspection.Domain.Inspections;
using FacilityInspection.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FacilityInspection.Infrastructure.Storage;

public sealed record PhotoMaintenanceReport(int Promoted, int MissingFiles, int Trashed, int OrphansTrashed, int Purged);

/// <summary>
/// 写真とDBの整合回復（詳細設計書 8.3 / 9.2）。冪等で、二重実行しても壊れない。
/// <list type="number">
/// <item>DB が Staging のまま残った写真：ファイルを active へ確定して Ready にする（欠損はログに残し、調査用にそのまま）</item>
/// <item>PendingDelete の写真：active に残っているファイルを trash へ退避</item>
/// <item>DB から参照されない staging ファイル：保持期間（1時間）を過ぎたら trash へ</item>
/// <item>trash：保持期間（30日）を過ぎたら物理削除</item>
/// </list>
/// </summary>
public sealed class PhotoMaintenance(
    InspectionDbContext db,
    LocalPhotoStore store,
    IOptions<StorageOptions> options,
    TimeProvider time,
    ILogger<PhotoMaintenance> logger)
{
    public async Task<PhotoMaintenanceReport> RunOnceAsync(CancellationToken ct = default)
    {
        var o = options.Value;
        var now = time.GetUtcNow();
        int promoted = 0, missing = 0, trashed = 0, orphans = 0, purged = 0;

        // 1) Staging のまま残ったもの
        var graceLimit = now.AddMinutes(-o.StagingGraceMinutes);
        var stuck = await db.InspectionPhotos
            .Where(p => p.StorageState == PhotoStorageState.Staging && p.CreatedAtUtc < graceLimit)
            .ToListAsync(ct);
        foreach (var photo in stuck)
        {
            if (store.ExistsStaging(photo.StorageKey) && !store.ExistsActive(photo.StorageKey))
            {
                await store.PromoteAsync(photo.StorageKey, ct);
            }

            if (store.ExistsActive(photo.StorageKey))
            {
                photo.MarkReady(now);
                promoted++;
            }
            else
            {
                missing++;
                logger.LogWarning("Photo {PhotoId} is Staging but its file is missing (key {StorageKey})", photo.Id, photo.StorageKey);
            }
        }

        await db.SaveChangesAsync(ct);

        // 2) PendingDelete のファイル退避
        var deleted = await db.InspectionPhotos.AsNoTracking()
            .Where(p => p.StorageState == PhotoStorageState.PendingDelete)
            .Select(p => p.StorageKey)
            .ToListAsync(ct);
        foreach (var key in deleted.Where(store.ExistsActive))
        {
            await store.MoveToTrashAsync(key, ct);
            trashed++;
        }

        // 3) 未参照の staging ファイル
        var stagingLimit = now.AddMinutes(-o.StagingRetentionMinutes).UtcDateTime;
        var oldStaging = LocalPhotoStore.EnumerateKeyed(store.StagingDir).Where(f => f.LastWriteTimeUtc < stagingLimit).ToList();
        if (oldStaging.Count > 0)
        {
            var names = oldStaging.Select(f => f.Name).ToList();
            var referenced = (await db.InspectionPhotos.AsNoTracking()
                    .Where(p => names.Contains(p.StorageKey))
                    .Select(p => p.StorageKey)
                    .ToListAsync(ct))
                .ToHashSet();
            foreach (var file in oldStaging.Where(f => !referenced.Contains(f.Name)))
            {
                await store.MoveToTrashAsync(file.Name, ct);
                orphans++;
            }
        }

        // 4) trash の物理削除
        var trashLimit = now.AddDays(-o.TrashRetentionDays).UtcDateTime;
        foreach (var file in LocalPhotoStore.EnumerateKeyed(store.TrashDir).Where(f => f.LastWriteTimeUtc < trashLimit))
        {
            LocalPhotoStore.TryDelete(file.FullName);
            purged++;
        }

        var report = new PhotoMaintenanceReport(promoted, missing, trashed, orphans, purged);
        if (promoted + missing + trashed + orphans + purged > 0)
        {
            logger.LogInformation("Photo maintenance: {@Report}", report);
        }

        return report;
    }
}
