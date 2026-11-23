using FacilityInspection.Application.Abstractions;
using FacilityInspection.Application.Common;
using FacilityInspection.Application.Photos;
using FacilityInspection.Domain.AuditLogs;
using FacilityInspection.Domain.Inspections;
using FacilityInspection.Domain.Operators;
using Microsoft.EntityFrameworkCore;

namespace FacilityInspection.Application.Inspections;

/// <summary>
/// 点検の状態を変えるユースケース（詳細設計書 6.3～6.6）。
/// すべて「認可 → Revision 照合 → ドメイン操作 → 監査ログ → 1回の SaveChanges」で、状態遷移・データ・監査を同一トランザクションに保つ。
/// 同時更新は Inspection.Revision（ConcurrencyToken）で検出し 409 stale_revision になる。
/// </summary>
public sealed class InspectionService(
    IAppDbContext db,
    InspectionQueryService queries,
    IClock clock,
    ICurrentUser currentUser,
    IAuditWriter audit)
{
    /// <summary>開始・再開（POST /schedules/{scheduleId}/start）。割当本人のみ。</summary>
    public async Task<InspectionDetailDto> StartAsync(Guid scheduleId, StartInspectionRequest request, CancellationToken ct)
    {
        var operatorId = RequireInspector();
        var schedule = await db.InspectionSchedules.AsNoTracking().SingleOrDefaultAsync(s => s.Id == scheduleId, ct);
        if (schedule is null || schedule.AssignedOperatorId != operatorId)
        {
            throw new NotFoundException("点検予定");
        }

        if (schedule.IsCancelled)
        {
            throw new ConflictException(InspectionErrorCodes.ScheduleCancelled, "取消済みの予定は開始できません。");
        }

        var inspection = await db.Inspections.Include(i => i.Results).SingleOrDefaultAsync(i => i.InspectionScheduleId == scheduleId, ct);
        var now = clock.UtcNow;
        if (inspection is null)
        {
            // 移行データで実績が欠損している場合のみ。同時開始は ux_inspections_schedule で1件に制限される
            inspection = new Inspection(Guid.CreateVersion7(), scheduleId, now);
            db.Inspections.Add(inspection);
        }
        else if (inspection.Status is InspectionStatus.NotStarted or InspectionStatus.Returned)
        {
            if (request.ExpectedRevision is not { } expected)
            {
                throw new RequestValidationException(
                    "expectedRevision を指定してください。",
                    new Dictionary<string, string[]> { ["expectedRevision"] = ["開始時は必須です。"] });
            }

            inspection.EnsureRevision(expected);
        }

        var wasReturned = inspection.Status == InspectionStatus.Returned;
        var template = await db.InspectionTemplates.AsNoTracking().Include(t => t.Items)
            .SingleAsync(t => t.Id == schedule.InspectionTemplateId, ct);

        // InProgress（同じ実施者）の場合は変更なしで現在の内容を返す（再開）
        if (inspection.StartOrResume(operatorId, template.Items, Guid.CreateVersion7, now))
        {
            audit.Add(
                wasReturned ? AuditActionType.InspectionResume : AuditActionType.InspectionStart,
                AuditEntityType.Inspection,
                inspection.Id,
                after: new { inspection.Status, inspection.Revision, ResultCount = inspection.Results.Count });
            await db.SaveChangesAsync(ct);
        }

        return await queries.GetDetailAsync(inspection.Id, ct);
    }

    /// <summary>
    /// 開始の取消（POST /inspections/{id}/cancel-start）。割当本人のみ。
    /// 誤って開始した点検を未実施に戻す。入力・写真がある場合、差戻し後の再開の場合は 409。
    /// </summary>
    public async Task<InspectionStateResponse> CancelStartAsync(Guid inspectionId, RevisionRequest request, CancellationToken ct)
    {
        var inspection = await LoadOwnAsync(inspectionId, ct);
        inspection.EnsureRevision(request.ExpectedRevision);

        // 削除待ちを含め写真の記録がある点検は戻さない（写真は結果に紐づくため）
        if (await db.InspectionPhotos.AnyAsync(p => p.InspectionId == inspection.Id, ct))
        {
            throw new ConflictException(ErrorCodes.InvalidTransition, "写真を登録したことがあるため開始を取り消せません。");
        }

        var now = clock.UtcNow;
        var removed = inspection.CancelStart(now);
        db.InspectionResults.RemoveRange(removed);
        audit.Add(AuditActionType.InspectionStartCancel, AuditEntityType.Inspection, inspection.Id,
            new { Status = InspectionStatus.InProgress }, new { inspection.Status, inspection.Revision });
        await db.SaveChangesAsync(ct);
        return State(inspection, now);
    }

    /// <summary>下書き保存（PUT /inspections/{id}/draft）。必須未入力でも保存できる。</summary>
    public async Task<InspectionStateResponse> SaveDraftAsync(Guid inspectionId, SaveDraftRequest request, CancellationToken ct)
    {
        var inspection = await LoadOwnAsync(inspectionId, ct);
        inspection.EnsureRevision(request.ExpectedRevision);

        var now = clock.UtcNow;
        var inputs = (request.Items ?? [])
            .Select(i => new ResultInput(i.TemplateItemId, i.CheckValue, i.NumericValue, i.TextValue, i.Comment))
            .ToList();
        inspection.SaveDraft(inputs, now);

        // 入力値そのものは監査に残さない（項目数と Revision のみ：詳細設計書 12章）
        audit.Add(AuditActionType.DraftSave, AuditEntityType.Inspection, inspection.Id,
            after: new { inspection.Revision, ItemCount = inputs.Count, inspection.AbnormalCount });
        await db.SaveChangesAsync(ct);
        return State(inspection, now);
    }

    /// <summary>完了（POST /inspections/{id}/complete）。保存済みの結果で必須入力・項目の一致を検証する。</summary>
    public async Task<InspectionStateResponse> CompleteAsync(Guid inspectionId, RevisionRequest request, CancellationToken ct)
    {
        var inspection = await LoadOwnAsync(inspectionId, ct);
        inspection.EnsureRevision(request.ExpectedRevision);

        var schedule = await db.InspectionSchedules.AsNoTracking().SingleAsync(s => s.Id == inspection.InspectionScheduleId, ct);
        var template = await db.InspectionTemplates.AsNoTracking().Include(t => t.Items)
            .SingleAsync(t => t.Id == schedule.InspectionTemplateId, ct);

        // 写真がすべて確定（Ready）していること（詳細設計書 6.5 の 5）
        if (await db.InspectionPhotos.AnyAsync(p => p.InspectionId == inspection.Id && p.StorageState == PhotoStorageState.Staging, ct))
        {
            throw new ConflictException(PhotoErrorCodes.PhotosNotReady, "保存処理中の写真があります。しばらく待ってから再度完了してください。");
        }

        var now = clock.UtcNow;
        inspection.Complete(template.Items, now);
        audit.Add(AuditActionType.InspectionComplete, AuditEntityType.Inspection, inspection.Id,
            after: new { inspection.Status, inspection.Revision, ResultCount = inspection.Results.Count, inspection.AbnormalCount });
        await db.SaveChangesAsync(ct);
        return State(inspection, now);
    }

    /// <summary>承認（POST /inspections/{id}/approve）。Manager のみ、Completed → Approved。</summary>
    public async Task<InspectionStateResponse> ApproveAsync(Guid inspectionId, RevisionRequest request, CancellationToken ct)
    {
        currentUser.EnsureManager();
        var inspection = await LoadForReviewAsync(inspectionId, ct);
        inspection.EnsureRevision(request.ExpectedRevision);

        var now = clock.UtcNow;
        inspection.Approve(now);
        audit.Add(AuditActionType.Approve, AuditEntityType.Inspection, inspection.Id,
            new { Status = InspectionStatus.Completed }, new { inspection.Status, inspection.Revision });
        await db.SaveChangesAsync(ct);
        return State(inspection, now);
    }

    /// <summary>差戻し（POST /inspections/{id}/return）。Manager のみ、理由は1～500文字。</summary>
    public async Task<InspectionStateResponse> ReturnAsync(Guid inspectionId, ReturnInspectionRequest request, CancellationToken ct)
    {
        currentUser.EnsureManager();
        var inspection = await LoadForReviewAsync(inspectionId, ct);
        inspection.EnsureRevision(request.ExpectedRevision);

        var now = clock.UtcNow;
        inspection.Return(request.Reason, now);
        audit.Add(AuditActionType.ReturnForCorrection, AuditEntityType.Inspection, inspection.Id,
            new { Status = InspectionStatus.Completed }, new { inspection.Status, inspection.Revision }, reason: inspection.ReturnReason);
        await db.SaveChangesAsync(ct);
        return State(inspection, now);
    }

    private Task<Inspection> LoadOwnAsync(Guid inspectionId, CancellationToken ct)
        => InspectionAccess.LoadOwnForUpdateAsync(db, inspectionId, RequireInspector(), ct);

    private async Task<Inspection> LoadForReviewAsync(Guid inspectionId, CancellationToken ct)
        => await db.Inspections.Include(i => i.Results).SingleOrDefaultAsync(i => i.Id == inspectionId, ct)
            ?? throw new NotFoundException("点検");

    private Guid RequireInspector() => InspectionAccess.RequireInspector(currentUser);

    private static InspectionStateResponse State(Inspection i, DateTimeOffset now) => new(i.Id, i.Status, i.Revision, now);
}
