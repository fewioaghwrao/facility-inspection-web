// バックエンド（ASP.NET Core）の DTO に対応する型。列挙型は文字列名で受け渡す（詳細設計書 3.2）。
// 将来は /openapi/v1.json から生成に置き換える。

export type Role = "Inspector" | "MaintenanceManager";

export type InspectionStatus = "NotStarted" | "InProgress" | "Completed" | "Returned" | "Approved";

export type InputType = "NormalAbnormal" | "DoneNotDone" | "Numeric" | "Text";

export type EquipmentType = "AirCompressor" | "CoolingWaterPump" | "Ventilation" | "DustCollector" | "Other";

export type PhotoStorageState = "Staging" | "Ready" | "PendingDelete";

/** YYYY-MM-DD（業務日・Asia/Tokyo） */
export type DateString = string;

/** ISO 8601（UTC） */
export type UtcString = string;

export interface Me {
  operatorId: string;
  loginId: string;
  displayName: string;
  role: Role | null;
}

export interface Paged<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  sort: string;
}

export interface ScheduleCalendarDay {
  date: DateString;
  total: number;
  notStarted: number;
  inProgress: number;
  completed: number;
  returned: number;
  approved: number;
}

export interface Schedule {
  id: string;
  scheduledDate: DateString;
  equipmentId: string;
  equipmentCode: string;
  equipmentName: string;
  equipmentType: EquipmentType;
  locationId: string;
  locationName: string;
  factorySiteId: string;
  factorySiteName: string;
  inspectionTemplateId: string;
  templateCode: string;
  templateName: string;
  templateVersion: number;
  assignedOperatorId: string;
  assignedOperatorName: string;
  notes: string | null;
  isCancelled: boolean;
  inspectionId: string | null;
  inspectionStatus: InspectionStatus;
  inspectionRevision: number | null;
  createdAtUtc: UtcString;
  updatedAtUtc: UtcString | null;
}

export interface InspectionPhoto {
  id: string;
  caption: string | null;
  contentType: string;
  fileSize: number;
  displayOrder: number;
  capturedAtUtc: UtcString;
  contentUrl: string;
}

export interface InspectionResult {
  id: string;
  templateItemId: string;
  displayOrder: number;
  itemName: string;
  inputType: InputType;
  unit: string | null;
  minimumValue: number | null;
  maximumValue: number | null;
  isRequired: boolean;
  checkValue: boolean | null;
  numericValue: number | null;
  textValue: string | null;
  isAbnormal: boolean;
  comment: string | null;
  photos: InspectionPhoto[];
}

export interface InspectionDetail {
  id: string;
  scheduleId: string;
  scheduledDate: DateString;
  isScheduleCancelled: boolean;
  equipmentId: string;
  equipmentCode: string;
  equipmentName: string;
  equipmentType: EquipmentType;
  locationName: string;
  factorySiteName: string;
  inspectionTemplateId: string;
  templateCode: string;
  templateName: string;
  templateVersion: number;
  assignedOperatorId: string;
  assignedOperatorName: string;
  performedByOperatorId: string | null;
  performedByOperatorName: string | null;
  status: InspectionStatus;
  revision: number;
  startedAtUtc: UtcString | null;
  completedAtUtc: UtcString | null;
  reviewedAtUtc: UtcString | null;
  returnReason: string | null;
  abnormalCount: number;
  results: InspectionResult[];
}

export interface InspectionListItem {
  inspectionId: string | null;
  scheduleId: string;
  scheduledDate: DateString;
  equipmentId: string;
  equipmentCode: string;
  equipmentName: string;
  locationName: string;
  factorySiteName: string;
  templateName: string;
  templateVersion: number;
  assignedOperatorId: string;
  assignedOperatorName: string;
  performedByOperatorName: string | null;
  status: InspectionStatus;
  revision: number | null;
  startedAtUtc: UtcString | null;
  completedAtUtc: UtcString | null;
  reviewedAtUtc: UtcString | null;
  abnormalCount: number;
}

export interface AbnormalResult {
  resultId: string;
  inspectionId: string;
  scheduledDate: DateString;
  equipmentId: string;
  equipmentCode: string;
  equipmentName: string;
  locationName: string;
  factorySiteName: string;
  itemName: string;
  inputType: InputType;
  checkValue: boolean | null;
  numericValue: number | null;
  unit: string | null;
  minimumValue: number | null;
  maximumValue: number | null;
  comment: string | null;
  status: InspectionStatus;
  performedByOperatorName: string | null;
  completedAtUtc: UtcString | null;
  photoCount: number;
}

export interface InspectionState {
  inspectionId: string;
  status: InspectionStatus;
  revision: number;
  savedAtUtc: UtcString;
}

export interface PhotoUploaded {
  photoId: string;
  inspectionId: string;
  inspectionResultId: string;
  revision: number;
  storageState: PhotoStorageState;
  contentType: string;
  fileSize: number;
  width: number;
  height: number;
  contentUrl: string;
}

export interface PhotoDeleted {
  photoId: string;
  inspectionId: string;
  revision: number;
}

export interface DraftItem {
  templateItemId: string;
  checkValue: boolean | null;
  numericValue: number | null;
  textValue: string | null;
  comment: string | null;
}

export interface Dashboard {
  date: DateString;
  today: {
    total: number;
    notStarted: number;
    inProgress: number;
    completed: number;
    returned: number;
    approved: number;
    progressRate: number | null;
  };
  overdueNotStarted: number;
  overdueInProgress: number;
  approvalPending: number;
  awaitingRework: number;
  abnormal: { from: DateString; to: DateString; resultCount: number; inspectionCount: number };
  trend: { date: DateString; total: number; done: number }[];
  pendingApprovals: InspectionListItem[];
  recentAbnormal: AbnormalResult[];
  generatedAtUtc: UtcString;
}

/** application/problem+json（詳細設計書 7.4） */
export interface Problem {
  status: number;
  title?: string;
  detail?: string;
  code?: string;
  traceId?: string;
  errors?: Record<string, string[]>;
}

// ---- マスタ ----
export type EquipmentStatus = "InService" | "UnderMaintenance" | "Suspended" | "Retired";

export interface FactorySite {
  id: string;
  code: string;
  name: string;
  description: string | null;
  isActive: boolean;
  createdAtUtc: UtcString;
  updatedAtUtc: UtcString | null;
}

export interface Location {
  id: string;
  factorySiteId: string;
  factorySiteCode: string;
  factorySiteName: string;
  code: string;
  name: string;
  floor: string | null;
  description: string | null;
  isActive: boolean;
  createdAtUtc: UtcString;
  updatedAtUtc: UtcString | null;
}

export interface Equipment {
  id: string;
  locationId: string;
  locationCode: string;
  locationName: string;
  factorySiteId: string;
  factorySiteCode: string;
  factorySiteName: string;
  equipmentCode: string;
  name: string;
  equipmentType: EquipmentType;
  manufacturer: string | null;
  modelNumber: string | null;
  serialNumber: string | null;
  installedOn: DateString | null;
  status: EquipmentStatus;
  notes: string | null;
  createdAtUtc: UtcString;
  updatedAtUtc: UtcString | null;
}

export interface TemplateSummary {
  id: string;
  templateCode: string;
  name: string;
  equipmentType: EquipmentType;
  version: number;
  isActive: boolean;
  isPublished: boolean;
  publishedAtUtc: UtcString | null;
  itemCount: number;
  createdAtUtc: UtcString;
  updatedAtUtc: UtcString | null;
}

export interface TemplateItem {
  id: string;
  itemName: string;
  inputType: InputType;
  unit: string | null;
  minimumValue: number | null;
  maximumValue: number | null;
  displayOrder: number;
  isRequired: boolean;
  isActive: boolean;
  description: string | null;
}

export interface TemplateDetail extends Omit<TemplateSummary, "itemCount"> {
  items: TemplateItem[];
}

export type TemplateItemInput = Omit<TemplateItem, "id">;

export interface Operator {
  id: string;
  loginId: string;
  displayName: string;
  role: Role | null;
  isActive: boolean;
  isLockedOut: boolean;
  lastLoginAtUtc: UtcString | null;
  createdAtUtc: UtcString;
  updatedAtUtc: UtcString | null;
}

// ---- 監査・運用 ----
export type AuditActionType =
  | "Create"
  | "Update"
  | "Delete"
  | "Cancel"
  | "InspectionStart"
  | "InspectionComplete"
  | "DraftSave"
  | "PhotoAdded"
  | "PhotoDeleted"
  | "InspectionResume"
  | "Approve"
  | "ReturnForCorrection"
  | "Login"
  | "Logout"
  | "LoginFailed"
  | "Backup"
  | "Restore";

export type AuditEntityType =
  | "Inspection"
  | "InspectionSchedule"
  | "Equipment"
  | "InspectionTemplate"
  | "Operator"
  | "InspectionPhoto"
  | "FactorySite"
  | "Location"
  | "Database"
  | "System";

export interface AuditLog {
  id: string;
  occurredAtUtc: UtcString;
  operatorId: string | null;
  operatorName: string | null;
  actionType: AuditActionType;
  entityType: AuditEntityType;
  entityId: string | null;
  before: unknown;
  after: unknown;
  reason: string | null;
  succeeded: boolean;
  correlationId: string | null;
}

export type BackupHealth = "Ok" | "Stale" | "Failed" | "None";

export interface BackupManifest {
  backupSetId: string;
  startedAtUtc: UtcString;
  finishedAtUtc: UtcString | null;
  succeeded: boolean;
  databaseFile: string | null;
  databaseBytes: number | null;
  databaseSha256: string | null;
  photoCount: number | null;
  photoBytes: number | null;
  photoArchiveFile: string | null;
  photoArchiveBytes: number | null;
  photoArchiveSha256: string | null;
  message: string | null;
}

export interface BackupStatus {
  status: BackupHealth;
  lastSuccessAtUtc: UtcString | null;
  lastAttemptAtUtc: UtcString | null;
  lastAttemptSucceeded: boolean | null;
  hoursSinceLastSuccess: number | null;
  warnAfterHours: number;
  recent: BackupManifest[];
  checkedAtUtc: UtcString;
}
