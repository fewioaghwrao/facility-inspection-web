using FacilityInspection.Application.Abstractions;
using FacilityInspection.Application.Common;

namespace FacilityInspection.Application.Operations;

public enum BackupHealth
{
    /// <summary>直近の成功が許容時間内。</summary>
    Ok,

    /// <summary>成功はあるが許容時間を過ぎている。</summary>
    Stale,

    /// <summary>最新の実行が失敗している。</summary>
    Failed,

    /// <summary>記録がない。</summary>
    None,
}

/// <param name="WarnAfterHours">この時間を超えて成功がないと Stale（RPO の目安。DEC-03）。</param>
public sealed record BackupStatusDto(
    BackupHealth Status,
    DateTimeOffset? LastSuccessAtUtc,
    DateTimeOffset? LastAttemptAtUtc,
    bool? LastAttemptSucceeded,
    decimal? HoursSinceLastSuccess,
    int WarnAfterHours,
    IReadOnlyList<BackupManifest> Recent,
    DateTimeOffset CheckedAtUtc);

public sealed class BackupPolicy
{
    public int WarnAfterHours { get; init; } = 26;

    public int MaxListed { get; init; } = 10;
}

/// <summary>バックアップ状態の表示（GET /operations/backups）。復元は管理画面に開放しない（要件定義書 4.3）。</summary>
public sealed class BackupStatusService(IBackupStatusReader reader, BackupPolicy policy, IClock clock, ICurrentUser currentUser)
{
    public async Task<BackupStatusDto> GetAsync(CancellationToken ct)
    {
        currentUser.EnsureManager();
        var now = clock.UtcNow;
        var recent = await reader.ReadRecentAsync(policy.MaxListed, ct);

        var latest = recent.FirstOrDefault();
        var lastSuccess = recent.FirstOrDefault(m => m.Succeeded);
        var successAt = lastSuccess is null ? (DateTimeOffset?)null : lastSuccess.FinishedAtUtc ?? lastSuccess.StartedAtUtc;
        decimal? hours = successAt is { } at ? Math.Round((decimal)(now - at).TotalHours, 1) : null;

        var status = latest is null ? BackupHealth.None
            : !latest.Succeeded ? BackupHealth.Failed
            : hours > policy.WarnAfterHours ? BackupHealth.Stale
            : BackupHealth.Ok;

        return new BackupStatusDto(
            status,
            successAt,
            latest is null ? null : latest.FinishedAtUtc ?? latest.StartedAtUtc,
            latest?.Succeeded,
            hours,
            policy.WarnAfterHours,
            recent,
            now);
    }
}
