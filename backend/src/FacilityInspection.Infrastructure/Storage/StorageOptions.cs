namespace FacilityInspection.Infrastructure.Storage;

/// <summary>設定キー Storage:*（詳細設計書 14.3）。</summary>
public sealed class StorageOptions
{
    public const string SectionName = "Storage";

    /// <summary>写真ルート。staging / active / trash を作る。相対パスは ContentRoot 基準。Web 公開ディレクトリに置かないこと。</summary>
    public string RootPath { get; set; } = "/srv/facility-inspection/photos";

    public long MaxUploadBytes { get; set; } = 10 * 1024 * 1024;

    public long MaxPixels { get; set; } = 40_000_000;

    public int MaxDimension { get; set; } = 12_000;

    public int MaxPhotosPerResult { get; set; } = 10;

    /// <summary>整理ジョブを動かすか（テストでは false にして直接呼ぶ）。</summary>
    public bool ReconcileEnabled { get; set; } = true;

    public int ReconcileIntervalSeconds { get; set; } = 300;

    /// <summary>未参照の staging ファイルを退避するまでの時間（要件定義書 5.4：1時間）。</summary>
    public int StagingRetentionMinutes { get; set; } = 60;

    /// <summary>DB が Staging のまま残った写真を確定し直すまでの猶予。</summary>
    public int StagingGraceMinutes { get; set; } = 2;

    /// <summary>trash の物理削除までの日数（要件定義書 5.4：30日）。</summary>
    public int TrashRetentionDays { get; set; } = 30;
}
