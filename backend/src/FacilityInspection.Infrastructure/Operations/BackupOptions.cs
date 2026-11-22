namespace FacilityInspection.Infrastructure.Operations;

/// <summary>設定キー Backup:*。</summary>
public sealed class BackupOptions
{
    public const string SectionName = "Backup";

    /// <summary>バックアップセットの置き場（{RootPath}/{BackupSetId}/manifest.json）。相対パスは ContentRoot 基準。</summary>
    public string RootPath { get; set; } = "/srv/facility-inspection/backups";

    /// <summary>この時間を超えて成功がなければ Stale（日次バックアップ＋余裕2時間）。DEC-03 で見直す。</summary>
    public int WarnAfterHours { get; set; } = 26;

    public int MaxListed { get; set; } = 10;
}
