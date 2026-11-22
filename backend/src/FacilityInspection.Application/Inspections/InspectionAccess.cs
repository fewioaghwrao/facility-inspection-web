using FacilityInspection.Application.Abstractions;
using FacilityInspection.Application.Common;
using FacilityInspection.Domain.Inspections;
using FacilityInspection.Domain.Operators;
using Microsoft.EntityFrameworkCore;

namespace FacilityInspection.Application.Inspections;

/// <summary>点検・写真のユースケースで共通の認可（基本設計書 5.2 AssignedInspection / PhotoReadPermission）。</summary>
internal static class InspectionAccess
{
    /// <summary>開始・下書き・完了・写真の追加削除は割当本人（Inspector）のみ。Manager の代理実施は初期対象外（要件定義書 7章）。</summary>
    public static Guid RequireInspector(ICurrentUser currentUser)
        => currentUser.IsInRole(RoleNames.Inspector) && currentUser.OperatorId is { } operatorId
            ? operatorId
            : throw new ForbiddenException();

    /// <summary>
    /// 担当本人の点検を結果つき（変更追跡あり）で読み込む。担当外・取消済み予定・別の実施者は存在を秘匿して 404。
    /// </summary>
    public static async Task<Inspection> LoadOwnForUpdateAsync(IAppDbContext db, Guid inspectionId, Guid operatorId, CancellationToken ct)
    {
        var owned = await (
            from i in db.Inspections.AsNoTracking()
            join s in db.InspectionSchedules.AsNoTracking() on i.InspectionScheduleId equals s.Id
            where i.Id == inspectionId && s.AssignedOperatorId == operatorId && !s.IsCancelled
            select i.Id).AnyAsync(ct);
        if (!owned)
        {
            throw new NotFoundException("点検");
        }

        var inspection = await db.Inspections.Include(i => i.Results).SingleAsync(i => i.Id == inspectionId, ct);
        if (inspection.PerformedByOperatorId is { } performer && performer != operatorId)
        {
            throw new NotFoundException("点検");
        }

        return inspection;
    }

    /// <summary>閲覧権限：Manager は全件、Inspector は自分に割り当てられた予定の点検のみ。</summary>
    public static async Task<bool> CanReadAsync(IAppDbContext db, ICurrentUser currentUser, Guid inspectionId, CancellationToken ct)
    {
        if (currentUser.IsInRole(RoleNames.MaintenanceManager))
        {
            return true;
        }

        if (!currentUser.IsInRole(RoleNames.Inspector) || currentUser.OperatorId is not { } operatorId)
        {
            return false;
        }

        return await (
            from i in db.Inspections.AsNoTracking()
            join s in db.InspectionSchedules.AsNoTracking() on i.InspectionScheduleId equals s.Id
            where i.Id == inspectionId && s.AssignedOperatorId == operatorId
            select i.Id).AnyAsync(ct);
    }
}
