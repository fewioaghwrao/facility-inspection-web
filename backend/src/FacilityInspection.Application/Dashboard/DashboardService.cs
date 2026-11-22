using FacilityInspection.Application.Abstractions;
using FacilityInspection.Application.Common;
using FacilityInspection.Application.Inspections;
using FacilityInspection.Domain.Inspections;
using Microsoft.EntityFrameworkCore;

namespace FacilityInspection.Application.Dashboard;

/// <summary>
/// 管理者ダッシュボードの集計。件数は DB 側で数え、日別の内訳だけ短い期間の行をメモリで集計する。
/// 状態の定義は一覧 API（未実施＝実績なし or NotStarted など）と揃える。
/// </summary>
public sealed class DashboardService(
    IAppDbContext db,
    InspectionQueryService inspections,
    IClock clock,
    ICurrentUser currentUser)
{
    private const int ListSize = 5;

    public async Task<DashboardDto> GetAsync(DashboardQuery query, CancellationToken ct)
    {
        currentUser.EnsureManager();
        if (query.AbnormalDays is < 1 or > 90 || query.TrendDays is < 1 or > 31)
        {
            throw new RequestValidationException("abnormalDays は1～90、trendDays は1～31で指定してください。");
        }

        var date = query.Date ?? clock.TodayInBusinessZone;
        var trendFrom = date.AddDays(1 - query.TrendDays);
        var abnormalFrom = date.AddDays(1 - query.AbnormalDays);

        var active = from s in db.InspectionSchedules.AsNoTracking()
                     where !s.IsCancelled
                     join i in db.Inspections.AsNoTracking() on s.Id equals i.InspectionScheduleId into gj
                     from i in gj.DefaultIfEmpty()
                     select new { s.ScheduledDate, Status = i == null ? InspectionStatus.NotStarted : i.Status };

        // 推移（対象日を含む）と当日の内訳
        var trendRows = await active
            .Where(x => x.ScheduledDate >= trendFrom && x.ScheduledDate <= date)
            .ToListAsync(ct);
        var todayRows = trendRows.Where(x => x.ScheduledDate == date).Select(x => x.Status).ToList();
        var trend = Enumerable.Range(0, query.TrendDays)
            .Select(offset => trendFrom.AddDays(offset))
            .Select(d =>
            {
                var rows = trendRows.Where(x => x.ScheduledDate == d).ToList();
                return new TrendDay(d, rows.Count, rows.Count(x => IsDone(x.Status)));
            })
            .ToList();

        var overdueNotStarted = await active.CountAsync(x => x.ScheduledDate < date && x.Status == InspectionStatus.NotStarted, ct);
        var overdueInProgress = await active.CountAsync(x => x.ScheduledDate < date && x.Status == InspectionStatus.InProgress, ct);
        var approvalPending = await active.CountAsync(x => x.Status == InspectionStatus.Completed, ct);
        var awaitingRework = await active.CountAsync(x => x.Status == InspectionStatus.Returned, ct);

        var abnormal = from r in db.InspectionResults.AsNoTracking()
                       join i in db.Inspections.AsNoTracking() on r.InspectionId equals i.Id
                       join s in db.InspectionSchedules.AsNoTracking() on i.InspectionScheduleId equals s.Id
                       where r.IsAbnormal && !s.IsCancelled
                           && s.ScheduledDate >= abnormalFrom && s.ScheduledDate <= date
                           && (i.Status == InspectionStatus.Completed || i.Status == InspectionStatus.Returned || i.Status == InspectionStatus.Approved)
                       select r.InspectionId;
        var abnormalResults = await abnormal.CountAsync(ct);
        var abnormalInspections = await abnormal.Distinct().CountAsync(ct);

        var pending = await inspections.GetApprovalPendingAsync(new InspectionWorklistQuery { PageSize = ListSize }, ct);
        var recentAbnormal = await inspections.GetAbnormalAsync(
            new InspectionWorklistQuery { PageSize = ListSize, From = abnormalFrom, To = date }, ct);

        var total = todayRows.Count;
        var done = todayRows.Count(IsDone);
        return new DashboardDto(
            date,
            new DaySummary(
                total,
                todayRows.Count(s => s == InspectionStatus.NotStarted),
                todayRows.Count(s => s == InspectionStatus.InProgress),
                todayRows.Count(s => s == InspectionStatus.Completed),
                todayRows.Count(s => s == InspectionStatus.Returned),
                todayRows.Count(s => s == InspectionStatus.Approved),
                total == 0 ? null : Math.Round((decimal)done / total, 4)),
            overdueNotStarted,
            overdueInProgress,
            approvalPending,
            awaitingRework,
            new AbnormalSummary(abnormalFrom, date, abnormalResults, abnormalInspections),
            trend,
            pending.Items,
            recentAbnormal.Items,
            clock.UtcNow);
    }

    private static bool IsDone(InspectionStatus status) => status is InspectionStatus.Completed or InspectionStatus.Approved;
}
