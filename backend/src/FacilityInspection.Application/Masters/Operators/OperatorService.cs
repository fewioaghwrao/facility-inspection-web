using FacilityInspection.Application.Abstractions;
using FacilityInspection.Application.Common;
using FacilityInspection.Domain.AuditLogs;
using FacilityInspection.Domain.Inspections;
using FacilityInspection.Domain.Operators;
using Microsoft.EntityFrameworkCore;

namespace FacilityInspection.Application.Masters.Operators;

/// <summary>
/// 担当者管理（WEB-ADM-012）。Identity ユーザーと Operator を1つのユースケースで変更する（詳細設計書 6.9）。
/// </summary>
public sealed class OperatorService(
    IAppDbContext db,
    IIdentityService identity,
    IOperatorReadService reader,
    IClock clock,
    ICurrentUser currentUser,
    IAuditWriter audit)
{
    public Task<PagedResult<OperatorDto>> SearchAsync(OperatorQuery query, CancellationToken ct)
    {
        currentUser.EnsureManager();
        var page = query.ToPageRequest(OperatorSorts.Allowed, OperatorSorts.Default);
        return reader.SearchAsync(query, page, ct);
    }

    public async Task<OperatorDto> GetAsync(Guid id, CancellationToken ct)
    {
        currentUser.EnsureManager();
        return await reader.GetAsync(id, ct) ?? throw new NotFoundException("担当者");
    }

    public async Task<OperatorDto> CreateAsync(CreateOperatorRequest request, CancellationToken ct)
    {
        currentUser.EnsureManager();
        var loginId = (request.LoginId ?? string.Empty).Trim();
        var roleName = ToRoleName(request.Role);
        if (await identity.LoginIdExistsAsync(loginId, ct))
        {
            throw new ConflictException(MasterErrorCodes.LoginIdExists, $"ログインID {loginId} は既に使われています。");
        }

        // Identity ユーザーと Operator を同一トランザクションで作成する
        await using var tx = await db.BeginTransactionAsync(ct);
        var authUserId = await identity.CreateUserAsync(loginId, request.Password, roleName, ct);
        var op = new Operator(Guid.CreateVersion7(), authUserId, request.DisplayName, clock.UtcNow);
        db.Operators.Add(op);
        audit.Add(AuditActionType.Create, AuditEntityType.Operator, op.Id, after: new { LoginId = loginId, op.DisplayName, Role = roleName, op.IsActive });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return await GetAsync(op.Id, ct);
    }

    public async Task<OperatorDto> UpdateAsync(Guid id, UpdateOperatorRequest request, CancellationToken ct)
    {
        currentUser.EnsureManager();
        var newRole = ToRoleName(request.Role);

        await using var tx = await db.BeginTransactionAsync(ct);
        var op = await FindAsync(id, ct);
        var currentRole = await identity.GetRoleAsync(op.AuthUserId, ct);
        var before = new { op.DisplayName, Role = currentRole };

        if (currentRole != newRole)
        {
            if (currentRole == RoleNames.MaintenanceManager && op.IsActive)
            {
                await EnsureAnotherActiveManagerAsync(op.Id, ct);
            }

            if (currentRole == RoleNames.Inspector)
            {
                await EnsureNoOpenInspectionsAsync(op.Id, ct);
            }
        }

        op.Rename(request.DisplayName, clock.UtcNow);
        await db.SaveChangesAsync(ct);
        if (currentRole != newRole)
        {
            await identity.ChangeRoleAsync(op.AuthUserId, newRole, ct);
        }

        audit.Add(AuditActionType.Update, AuditEntityType.Operator, op.Id, before, new { op.DisplayName, Role = newRole });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<OperatorDto> SetActiveAsync(Guid id, SetActiveRequest request, CancellationToken ct)
    {
        currentUser.EnsureManager();
        await using var tx = await db.BeginTransactionAsync(ct);
        var op = await FindAsync(id, ct);
        if (op.IsActive == request.IsActive)
        {
            return await GetAsync(id, ct);
        }

        if (!request.IsActive)
        {
            if (op.Id == currentUser.OperatorId)
            {
                throw new ConflictException(MasterErrorCodes.CannotDeactivateSelf, "自分自身は無効化できません。");
            }

            if (await identity.GetRoleAsync(op.AuthUserId, ct) == RoleNames.MaintenanceManager)
            {
                await EnsureAnotherActiveManagerAsync(op.Id, ct);
            }

            op.Deactivate(clock.UtcNow);
            await db.SaveChangesAsync(ct);
            // 既存の Cookie も無効にする（毎リクエストの有効状態確認に加えて）
            await identity.InvalidateSessionsAsync(op.AuthUserId, ct);
        }
        else
        {
            op.Activate(clock.UtcNow);
        }

        audit.Add(AuditActionType.Update, AuditEntityType.Operator, op.Id, new { IsActive = !request.IsActive }, new { request.IsActive });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task ResetPasswordAsync(Guid id, ResetPasswordRequest request, CancellationToken ct)
    {
        currentUser.EnsureManager();
        await using var tx = await db.BeginTransactionAsync(ct);
        var op = await FindAsync(id, ct);
        await identity.ResetPasswordAsync(op.AuthUserId, request.NewPassword, ct);
        // パスワード本文は記録しない
        audit.Add(AuditActionType.Update, AuditEntityType.Operator, op.Id, after: new { PasswordReset = true });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    /// <summary>有効な MaintenanceManager を0名にしない。advisory lock で同時実行を直列化する。</summary>
    private async Task EnsureAnotherActiveManagerAsync(Guid operatorId, CancellationToken ct)
    {
        await db.AcquireTransactionLockAsync(AppLock.ManagerRoster, ct);
        if (await reader.CountActiveInRoleAsync(RoleNames.MaintenanceManager, operatorId, ct) == 0)
        {
            throw new ConflictException(MasterErrorCodes.LastManager, "有効な保全管理者が0名になるため変更できません。");
        }
    }

    /// <summary>未完了の割当（取消されていない予定で、未実施・実施中・差戻し）がある Inspector はロール変更できない。</summary>
    private async Task EnsureNoOpenInspectionsAsync(Guid operatorId, CancellationToken ct)
    {
        var hasOpen = await (
            from s in db.InspectionSchedules
            where s.AssignedOperatorId == operatorId && !s.IsCancelled
            join i in db.Inspections on s.Id equals i.InspectionScheduleId into gj
            from i in gj.DefaultIfEmpty()
            where i == null
                || i.Status == InspectionStatus.NotStarted
                || i.Status == InspectionStatus.InProgress
                || i.Status == InspectionStatus.Returned
            select s.Id).AnyAsync(ct);
        if (hasOpen)
        {
            throw new ConflictException(
                MasterErrorCodes.OperatorHasOpenInspections,
                "未完了の点検が割り当てられているため、ロールを変更できません。先に予定の担当者を変更してください。");
        }
    }

    private async Task<Operator> FindAsync(Guid id, CancellationToken ct)
        => await db.Operators.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("担当者");

    private static string ToRoleName(OperatorRole role) => role switch
    {
        OperatorRole.Inspector => RoleNames.Inspector,
        OperatorRole.MaintenanceManager => RoleNames.MaintenanceManager,
        _ => throw new RequestValidationException("ロールが不正です。", new Dictionary<string, string[]> { ["role"] = ["ロールが不正です。"] }),
    };
}
