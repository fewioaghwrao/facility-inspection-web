using FacilityInspection.Application.Inspections;

namespace FacilityInspection.Application.Dashboard;

/// <summary>管理者ダッシュボード（WEB-ADM-001 / DEC-09）。取消済みの予定は集計しない。</summary>
/// <param name="Date">集計対象の業務日（Asia/Tokyo）。</param>
/// <param name="OverdueNotStarted">対象日より前の予定で未実施のまま（実績欠損を含む）。</param>
/// <param name="OverdueInProgress">対象日より前の予定で実施中のまま。</param>
/// <param name="ApprovalPending">承認待ち（Completed）の総数。</param>
/// <param name="AwaitingRework">差戻し中（Returned）の総数。</param>
public sealed record DashboardDto(
    DateOnly Date,
    DaySummary Today,
    int OverdueNotStarted,
    int OverdueInProgress,
    int ApprovalPending,
    int AwaitingRework,
    AbnormalSummary Abnormal,
    IReadOnlyList<TrendDay> Trend,
    IReadOnlyList<InspectionListItemDto> PendingApprovals,
    IReadOnlyList<AbnormalResultDto> RecentAbnormal,
    DateTimeOffset GeneratedAtUtc);

/// <param name="ProgressRate">実施済み（Completed + Approved）÷ 予定数。予定が0件なら null。</param>
public sealed record DaySummary(
    int Total,
    int NotStarted,
    int InProgress,
    int Completed,
    int Returned,
    int Approved,
    decimal? ProgressRate);

/// <summary>直近の異常（完了以降の点検の結果単位）。</summary>
public sealed record AbnormalSummary(DateOnly From, DateOnly To, int ResultCount, int InspectionCount);

/// <param name="Done">実施済み（Completed + Approved）。</param>
public sealed record TrendDay(DateOnly Date, int Total, int Done);

public sealed class DashboardQuery
{
    /// <summary>対象日（省略時は業務日の今日）。</summary>
    public DateOnly? Date { get; init; }

    /// <summary>異常集計の日数（既定30日、1～90）。</summary>
    public int AbnormalDays { get; init; } = 30;

    /// <summary>推移グラフの日数（既定7日、1～31）。</summary>
    public int TrendDays { get; init; } = 7;
}
