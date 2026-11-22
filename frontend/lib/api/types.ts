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
