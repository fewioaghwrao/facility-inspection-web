using FacilityInspection.Application.Abstractions;
using FacilityInspection.Application.Common;
using FacilityInspection.Application.Inspections;
using FacilityInspection.Domain.AuditLogs;
using FacilityInspection.Domain.Inspections;
using Microsoft.EntityFrameworkCore;

namespace FacilityInspection.Application.Photos;

/// <summary>
/// 点検写真（詳細設計書 9章）。保存は「staging 保存 → 検証 → DB メタ登録（Staging）→ active へ確定 → Ready」。
/// ファイルと DB は単一トランザクションにできないため、途中で失敗した分は整理ジョブ（PhotoMaintenance）が回復する。
/// 追加・削除は点検の Revision を進め、古い Revision での操作は 409 stale_revision。
/// </summary>
public sealed class PhotoService(
    IAppDbContext db,
    IPhotoStore store,
    PhotoPolicy policy,
    IClock clock,
    ICurrentUser currentUser,
    IAuditWriter audit)
{
    public static string ContentUrl(Guid photoId) => $"/api/v1/photos/{photoId}/content";

    /// <summary>項目別の写真登録（POST /inspections/{id}/results/{resultId}/photos）。割当本人・実施中のみ。</summary>
    public async Task<PhotoUploadedResponse> UploadAsync(Guid inspectionId, Guid resultId, PhotoUploadCommand command, CancellationToken ct)
    {
        var operatorId = InspectionAccess.RequireInspector(currentUser);
        var inspection = await InspectionAccess.LoadOwnForUpdateAsync(db, inspectionId, operatorId, ct);
        inspection.EnsureRevision(command.ExpectedRevision);
        if (!inspection.IsEditable)
        {
            throw new Domain.Common.InvalidStateTransitionException("実施中の点検にのみ写真を追加できます。");
        }

        if (inspection.Results.All(r => r.Id != resultId))
        {
            throw new NotFoundException("点検項目");
        }

        var activeCount = await db.InspectionPhotos.CountAsync(
            p => p.InspectionResultId == resultId && p.StorageState != PhotoStorageState.PendingDelete, ct);
        if (activeCount >= policy.MaxPhotosPerResult)
        {
            throw new RequestValidationException(
                $"1項目に登録できる写真は{policy.MaxPhotosPerResult}枚までです。", code: PhotoErrorCodes.PhotoLimitExceeded);
        }

        // 1) staging に保存（サイズ上限・ハッシュ計算）
        var staged = await store.SaveToStagingAsync(command.Content, policy.MaxUploadBytes, ct);
        PhotoUploadedResponse? response = null;
        try
        {
            // 2) 実体の検査：形式・寸法・画素数・拡張子の整合
            ImageInfo info;
            await using (var read = store.OpenStaging(staged.StorageKey))
            {
                info = ImageInspector.Inspect(read)
                    ?? throw Invalid("JPEG / PNG / WebP の画像ファイルを選択してください。");
            }

            if (info.Width > policy.MaxDimension || info.Height > policy.MaxDimension
                || (long)info.Width * info.Height > policy.MaxPixels)
            {
                throw Invalid($"画像が大きすぎます（縦横{policy.MaxDimension}px・{policy.MaxPixels / 1_000_000}メガピクセル以内）。");
            }

            var fileName = SanitizeFileName(command.FileName);
            var extension = fileName is null ? null : Path.GetExtension(fileName).ToLowerInvariant();
            if (!string.IsNullOrEmpty(extension) && !info.Extensions.Contains(extension))
            {
                throw Invalid("ファイルの拡張子と画像の形式が一致しません。");
            }

            // 二重送信の検出（同じ項目に同じ内容の写真）
            if (await db.InspectionPhotos.AnyAsync(
                    p => p.InspectionResultId == resultId && p.ContentHashSha256 == staged.Sha256Hex && p.StorageState != PhotoStorageState.PendingDelete,
                    ct))
            {
                throw new ConflictException(PhotoErrorCodes.PhotoDuplicate, "同じ写真が既に登録されています。");
            }

            // 3) DB メタデータ（Staging）＋ Revision ＋ 監査を1回で保存
            var now = clock.UtcNow;
            var nextOrder = await db.InspectionPhotos
                .Where(p => p.InspectionResultId == resultId)
                .Select(p => (int?)p.DisplayOrder)
                .MaxAsync(ct) ?? -1;
            var photo = new InspectionPhoto(
                Guid.CreateVersion7(),
                inspection.Id,
                resultId,
                staged.StorageKey,
                fileName,
                info.ContentType,
                staged.FileSize,
                staged.Sha256Hex,
                command.Caption,
                nextOrder + 1,
                command.CapturedAtUtc ?? now,
                now);
            db.InspectionPhotos.Add(photo);
            inspection.TouchForChildChange(now);
            audit.Add(AuditActionType.PhotoAdded, AuditEntityType.InspectionPhoto, photo.Id,
                after: new { InspectionId = inspection.Id, InspectionResultId = resultId, photo.ContentType, photo.FileSize, inspection.Revision });
            await db.SaveChangesAsync(ct);

            response = new PhotoUploadedResponse(
                photo.Id, inspection.Id, resultId, inspection.Revision, photo.StorageState,
                photo.ContentType, photo.FileSize, info.Width, info.Height, ContentUrl(photo.Id));

            // 4) active へ確定 → Ready。失敗しても DB には Staging として残り、整理ジョブが確定させる
            try
            {
                await store.PromoteAsync(staged.StorageKey, ct);
                photo.MarkReady(clock.UtcNow);
                await db.SaveChangesAsync(ct);
                response = response with { StorageState = photo.StorageState };
            }
            catch (IOException)
            {
                // 応答は Staging（画面は「処理中」表示）。完了操作は Ready になるまで 409 photos_not_ready
            }

            return response;
        }
        catch when (response is null)
        {
            // DB 登録前に失敗したファイルは残さない
            store.DiscardStaging(staged.StorageKey);
            throw;
        }
    }

    /// <summary>写真の削除（DELETE /photos/{id}）。PendingDelete にして画面から外し、ファイルは trash へ退避する。</summary>
    public async Task<PhotoDeletedResponse> DeleteAsync(Guid photoId, long expectedRevision, CancellationToken ct)
    {
        var operatorId = InspectionAccess.RequireInspector(currentUser);
        var photo = await db.InspectionPhotos.SingleOrDefaultAsync(p => p.Id == photoId && p.StorageState != PhotoStorageState.PendingDelete, ct)
            ?? throw new NotFoundException("写真");
        var inspection = await InspectionAccess.LoadOwnForUpdateAsync(db, photo.InspectionId, operatorId, ct);
        inspection.EnsureRevision(expectedRevision);

        var now = clock.UtcNow;
        inspection.TouchForChildChange(now);
        photo.MarkPendingDelete(now);
        audit.Add(AuditActionType.PhotoDeleted, AuditEntityType.InspectionPhoto, photo.Id,
            before: new { photo.InspectionId, photo.InspectionResultId }, after: new { inspection.Revision });
        await db.SaveChangesAsync(ct);

        try
        {
            await store.MoveToTrashAsync(photo.StorageKey, ct);
        }
        catch (IOException)
        {
            // 退避に失敗しても DB は PendingDelete（非表示）。整理ジョブが再試行する
        }

        return new PhotoDeletedResponse(photo.Id, inspection.Id, inspection.Revision);
    }

    /// <summary>写真の取得（GET /photos/{id}/content）。親の点検を閲覧できる人だけ。Ready 以外・権限外は 404。</summary>
    public async Task<PhotoContent> OpenAsync(Guid photoId, CancellationToken ct)
    {
        var photo = await db.InspectionPhotos.AsNoTracking()
            .SingleOrDefaultAsync(p => p.Id == photoId && p.StorageState == PhotoStorageState.Ready, ct)
            ?? throw new NotFoundException("写真");
        if (!await InspectionAccess.CanReadAsync(db, currentUser, photo.InspectionId, ct))
        {
            throw new NotFoundException("写真");
        }

        // ファイル欠損時に空画像の正常応答は返さない（詳細設計書 8.3）
        var stream = store.OpenActive(photo.StorageKey) ?? throw new NotFoundException("写真");
        return new PhotoContent(stream, photo.ContentType, photo.FileSize, photo.ContentHashSha256);
    }

    /// <summary>表示専用の元ファイル名。ディレクトリ部分・制御文字を除去する。</summary>
    internal static string? SanitizeFileName(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return null;
        }

        var name = fileName.Replace('\\', '/');
        name = name[(name.LastIndexOf('/') + 1)..];
        name = new string(name.Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (name.Length == 0)
        {
            return null;
        }

        return name.Length <= Domain.Inspections.InspectionPhoto.OriginalFileNameMaxLength
            ? name
            : name[^Domain.Inspections.InspectionPhoto.OriginalFileNameMaxLength..];
    }

    private static RequestValidationException Invalid(string message)
        => new(message, new Dictionary<string, string[]> { ["file"] = [message] }, PhotoErrorCodes.PhotoInvalid);
}
