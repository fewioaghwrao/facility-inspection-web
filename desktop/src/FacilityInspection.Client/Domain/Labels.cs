using FacilityInspection.Client.Api;

namespace FacilityInspection.Client.Domain;

/// <summary>状態の文言と記号（詳細設計書 11.3）。色だけで区別しないよう、記号も併記する。</summary>
public sealed record StatusMeta(string Label, string Mark);

/// <summary>表示用の文言（frontend/lib/labels.ts・status.ts・equipment.ts の移植）。</summary>
public static class Labels
{
    public static readonly IReadOnlyList<InspectionStatus> InspectionStatuses = Enum.GetValues<InspectionStatus>();
    public static readonly IReadOnlyList<EquipmentType> EquipmentTypes = Enum.GetValues<EquipmentType>();
    public static readonly IReadOnlyList<EquipmentStatus> EquipmentStatuses = Enum.GetValues<EquipmentStatus>();
    public static readonly IReadOnlyList<InputType> InputTypes = Enum.GetValues<InputType>();
    public static readonly IReadOnlyList<AuditActionType> AuditActions = Enum.GetValues<AuditActionType>();
    public static readonly IReadOnlyList<AuditEntityType> AuditEntities = Enum.GetValues<AuditEntityType>();

    public static StatusMeta Status(InspectionStatus s) => s switch
    {
        InspectionStatus.NotStarted => new("未実施", "○"),
        InspectionStatus.InProgress => new("実施中", "◐"),
        InspectionStatus.Completed => new("完了・承認待ち", "●"),
        InspectionStatus.Returned => new("差戻し", "↺"),
        InspectionStatus.Approved => new("承認済み", "✓"),
        _ => new(s.ToString(), ""),
    };

    /// <summary>担当者が開始・再開できる状態</summary>
    public static bool CanStart(InspectionStatus s) => s is InspectionStatus.NotStarted or InspectionStatus.Returned or InspectionStatus.InProgress;

    public static string Role(Role? r) => r switch
    {
        Api.Role.Inspector => "点検担当者",
        Api.Role.MaintenanceManager => "保全管理者",
        _ => "ロールなし",
    };

    /// <summary>
    /// 設備種別。識別帯の色は JIS Z 9102（配管系の識別表示）にならう（色は UI 側で持つ）。色だけで判断させないよう種別名を必ず併記する。
    /// </summary>
    public static string EquipmentType(EquipmentType t) => t switch
    {
        Api.EquipmentType.AirCompressor => "エアコンプレッサー",
        Api.EquipmentType.CoolingWaterPump => "冷却水ポンプ",
        Api.EquipmentType.Ventilation => "換気設備",
        Api.EquipmentType.DustCollector => "集塵機",
        _ => "その他",
    };

    public static string EquipmentStatus(EquipmentStatus s) => s switch
    {
        Api.EquipmentStatus.InService => "稼働中",
        Api.EquipmentStatus.UnderMaintenance => "整備中",
        Api.EquipmentStatus.Suspended => "停止",
        Api.EquipmentStatus.Retired => "廃止",
        _ => s.ToString(),
    };

    public static string InputType(InputType t) => t switch
    {
        Api.InputType.NormalAbnormal => "正常／異常",
        Api.InputType.DoneNotDone => "実施／未実施",
        Api.InputType.Numeric => "数値",
        Api.InputType.Text => "テキスト",
        _ => t.ToString(),
    };

    public static string AuditAction(AuditActionType a) => a switch
    {
        AuditActionType.Create => "登録",
        AuditActionType.Update => "更新",
        AuditActionType.Delete => "削除",
        AuditActionType.Cancel => "取消",
        AuditActionType.InspectionStart => "点検開始",
        AuditActionType.InspectionComplete => "点検完了",
        AuditActionType.DraftSave => "下書き保存",
        AuditActionType.PhotoAdded => "写真追加",
        AuditActionType.PhotoDeleted => "写真削除",
        AuditActionType.InspectionResume => "点検再開",
        AuditActionType.InspectionStartCancel => "開始取消",
        AuditActionType.Approve => "承認",
        AuditActionType.ReturnForCorrection => "差戻し",
        AuditActionType.Login => "ログイン",
        AuditActionType.Logout => "ログアウト",
        AuditActionType.LoginFailed => "ログイン失敗",
        AuditActionType.Backup => "バックアップ",
        AuditActionType.Restore => "復元",
        _ => a.ToString(),
    };

    public static string AuditEntity(AuditEntityType e) => e switch
    {
        AuditEntityType.Inspection => "点検",
        AuditEntityType.InspectionSchedule => "点検予定",
        AuditEntityType.Equipment => "設備",
        AuditEntityType.InspectionTemplate => "点検票",
        AuditEntityType.Operator => "担当者",
        AuditEntityType.InspectionPhoto => "写真",
        AuditEntityType.FactorySite => "工場",
        AuditEntityType.Location => "設置場所",
        AuditEntityType.Database => "データベース",
        AuditEntityType.System => "システム",
        _ => e.ToString(),
    };

    /// <summary>結果値の表示（管理者の閲覧用）。</summary>
    public static string ResultValue(InspectionResult r) => r.InputType switch
    {
        Api.InputType.NormalAbnormal => r.CheckValue is null ? "未入力" : r.CheckValue.Value ? "正常" : "異常",
        Api.InputType.DoneNotDone => r.CheckValue is null ? "未入力" : r.CheckValue.Value ? "実施" : "未実施",
        Api.InputType.Numeric => r.NumericValue is null ? "未入力" : Format.Number(r.NumericValue, r.Unit),
        _ => r.TextValue ?? "未入力",
    };

    /// <summary>異常一覧・ダッシュボードの異常値の短い表示。</summary>
    public static string AbnormalValue(AbnormalResult a, bool withRange)
    {
        if (a.InputType == Api.InputType.Numeric)
        {
            var value = Format.Number(a.NumericValue, a.Unit);
            if (!withRange)
            {
                return value;
            }

            var range = a.MinimumValue is not null && a.MaximumValue is not null
                ? $"基準 {Format.Number(a.MinimumValue)}～{Format.Number(a.MaximumValue)}"
                : a.MinimumValue is not null
                    ? $"基準 {Format.Number(a.MinimumValue)} 以上"
                    : $"基準 {Format.Number(a.MaximumValue)} 以下";
            return $"{value}（{range}）";
        }

        return a.InputType == Api.InputType.DoneNotDone ? "未実施" : "異常";
    }
}
