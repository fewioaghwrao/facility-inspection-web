using System.Text.Json;
using FacilityInspection.Application.Abstractions;
using FacilityInspection.Application.Common;
using FacilityInspection.Domain.AuditLogs;
using Microsoft.EntityFrameworkCore;

namespace FacilityInspection.Application.AuditLogs;

/// <summary>
/// 監査ログの検索（読み取り専用）。アプリには更新・削除の手段を用意せず、
/// DB でもアプリ用ロールから UPDATE / DELETE 権限を外している（詳細設計書 3.3）。
/// </summary>
public sealed class AuditLogService(IAppDbContext db, IClock clock, ICurrentUser currentUser)
{
    private static readonly Dictionary<string, Func<IQueryable<Row>, IOrderedQueryable<Row>>> Sorts = new()
    {
        ["occurredDesc"] = q => q.OrderByDescending(x => x.Log.OccurredAtUtc).ThenByDescending(x => x.Log.Id),
        ["occurredAsc"] = q => q.OrderBy(x => x.Log.OccurredAtUtc).ThenBy(x => x.Log.Id),
    };

    public async Task<PagedResult<AuditLogDto>> SearchAsync(AuditLogQuery query, CancellationToken ct)
    {
        currentUser.EnsureManager();
        var page = query.ToPageRequest(Sorts.Keys.ToHashSet(), "occurredDesc");
        if (query.From is { } f && query.To is { } t && t < f)
        {
            throw new RequestValidationException("to は from 以降の日付を指定してください。");
        }

        var q = from a in db.AuditLogs.AsNoTracking()
                select new Row
                {
                    Log = a,
                    OperatorName = db.Operators.Where(o => o.Id == a.OperatorId).Select(o => o.DisplayName).FirstOrDefault(),
                };

        if (query.From is { } from)
        {
            var fromUtc = clock.BusinessDayStartUtc(from);
            q = q.Where(x => x.Log.OccurredAtUtc >= fromUtc);
        }

        if (query.To is { } to)
        {
            var toUtc = clock.BusinessDayStartUtc(to.AddDays(1));
            q = q.Where(x => x.Log.OccurredAtUtc < toUtc);
        }

        if (query.OperatorId is { } operatorId)
        {
            q = q.Where(x => x.Log.OperatorId == operatorId);
        }

        if (query.ActionType is { } action)
        {
            q = q.Where(x => x.Log.ActionType == action);
        }

        if (query.EntityType is { } entityType)
        {
            q = q.Where(x => x.Log.EntityType == entityType);
        }

        if (query.EntityId is { } entityId)
        {
            q = q.Where(x => x.Log.EntityId == entityId);
        }

        if (query.Succeeded is { } succeeded)
        {
            q = q.Where(x => x.Log.Succeeded == succeeded);
        }

        var rows = await q.ApplySort(page.Sort!, Sorts).ToPagedResultAsync(page, ct);
        return new PagedResult<AuditLogDto>(
            rows.Items.Select(ToDto).ToList(), rows.Page, rows.PageSize, rows.TotalCount, rows.Sort);
    }

    private static AuditLogDto ToDto(Row x) => new(
        x.Log.Id,
        x.Log.OccurredAtUtc,
        x.Log.OperatorId,
        x.OperatorName,
        x.Log.ActionType,
        x.Log.EntityType,
        x.Log.EntityId,
        ParseJson(x.Log.BeforeValue),
        ParseJson(x.Log.AfterValue),
        x.Log.Reason,
        x.Log.Succeeded,
        x.Log.CorrelationId);

    private static JsonElement? ParseJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.Clone();
    }

    private sealed class Row
    {
        public required AuditLog Log { get; init; }

        public string? OperatorName { get; init; }
    }
}
