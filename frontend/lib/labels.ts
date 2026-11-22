import type {
  AuditActionType,
  AuditEntityType,
  BackupHealth,
  EquipmentStatus,
  EquipmentType,
  InputType,
  Role,
} from "./api/types";

export const roleLabels: Record<Role, string> = {
  Inspector: "点検担当者",
  MaintenanceManager: "保全管理者",
};

export const equipmentStatusLabels: Record<EquipmentStatus, string> = {
  InService: "稼働中",
  UnderMaintenance: "整備中",
  Suspended: "停止",
  Retired: "廃止",
};

export const equipmentTypes: EquipmentType[] = ["AirCompressor", "CoolingWaterPump", "Ventilation", "DustCollector", "Other"];
export const equipmentStatuses: EquipmentStatus[] = ["InService", "UnderMaintenance", "Suspended", "Retired"];

export const inputTypeLabels: Record<InputType, string> = {
  NormalAbnormal: "正常／異常",
  DoneNotDone: "実施／未実施",
  Numeric: "数値",
  Text: "テキスト",
};
export const inputTypes: InputType[] = ["NormalAbnormal", "DoneNotDone", "Numeric", "Text"];

export const auditActionLabels: Record<AuditActionType, string> = {
  Create: "登録",
  Update: "更新",
  Delete: "削除",
  Cancel: "取消",
  InspectionStart: "点検開始",
  InspectionComplete: "点検完了",
  DraftSave: "下書き保存",
  PhotoAdded: "写真追加",
  PhotoDeleted: "写真削除",
  InspectionResume: "点検再開",
  Approve: "承認",
  ReturnForCorrection: "差戻し",
  Login: "ログイン",
  Logout: "ログアウト",
  LoginFailed: "ログイン失敗",
  Backup: "バックアップ",
  Restore: "復元",
};

export const auditEntityLabels: Record<AuditEntityType, string> = {
  Inspection: "点検",
  InspectionSchedule: "点検予定",
  Equipment: "設備",
  InspectionTemplate: "点検票",
  Operator: "担当者",
  InspectionPhoto: "写真",
  FactorySite: "工場",
  Location: "設置場所",
  Database: "データベース",
  System: "システム",
};

export const backupHealthMeta: Record<BackupHealth, { label: string; mark: string; tone: string; note: string }> = {
  Ok: { label: "正常", mark: "✓", tone: "status-approved", note: "直近のバックアップは成功しています。" },
  Stale: { label: "古い", mark: "!", tone: "status-in-progress", note: "最後の成功から時間が経っています。バックアップの実行を確認してください。" },
  Failed: { label: "失敗", mark: "✕", tone: "status-returned", note: "最新のバックアップが失敗しています。サーバー管理者に連絡してください。" },
  None: { label: "記録なし", mark: "－", tone: "status-not-started", note: "バックアップの記録がありません。" },
};
