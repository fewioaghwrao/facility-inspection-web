namespace FacilityInspection.Application.Abstractions;

/// <summary>バックアップ処理（運用スクリプト）が書き出したマニフェストを読む。実行・復元の機能は持たない（WEB-ADM-014）。</summary>
public interface IBackupStatusReader
{
    /// <summary>新しい順に最大 <paramref name="max"/> 件。</summary>
    Task<IReadOnlyList<BackupManifest>> ReadRecentAsync(int max, CancellationToken cancellationToken = default);
}

/// <summary>
/// バックアップセット1回分の記録。ファイル名のみを持ち、サーバー上の絶対パスは含めない。
/// DB ダンプと写真を同じ BackupSetId でまとめる（詳細設計書 9.3 / 14.4）。
/// </summary>
public sealed record BackupManifest(
    string BackupSetId,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset? FinishedAtUtc,
    bool Succeeded,
    string? DatabaseFile,
    long? DatabaseBytes,
    string? DatabaseSha256,
    int? PhotoCount,
    long? PhotoBytes,
    string? PhotoArchiveFile,
    long? PhotoArchiveBytes,
    string? PhotoArchiveSha256,
    string? Message);
