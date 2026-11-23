import { apiRequest, resetCsrfToken } from "./client";
import type {
  AbnormalResult,
  AuditActionType,
  AuditEntityType,
  AuditLog,
  Dashboard,
  Equipment,
  EquipmentStatus,
  EquipmentType,
  FactorySite,
  Location,
  Operator,
  Role,
  TemplateDetail,
  TemplateItemInput,
  TemplateSummary,
  DateString,
  DraftItem,
  InspectionDetail,
  InspectionListItem,
  InspectionState,
  InspectionStatus,
  Me,
  Paged,
  PhotoDeleted,
  PhotoUploaded,
  Schedule,
  ScheduleCalendarDay,
} from "./types";

// ---- 認証 ----
export const authApi = {
  me: () => apiRequest<Me>("/auth/me"),
  async login(loginId: string, password: string) {
    resetCsrfToken();
    const me = await apiRequest<Me>("/auth/login", { method: "POST", body: { loginId, password } });
    resetCsrfToken(); // トークンはユーザーに紐づくので取り直す
    return me;
  },
  async logout() {
    try {
      await apiRequest<void>("/auth/logout", { method: "POST" });
    } finally {
      resetCsrfToken();
    }
  },
};

// ---- 予定 ----
export interface ScheduleSearch {
  assignedOperatorId?: string;
  equipmentId?: string;
  includeCancelled?: boolean;
  from?: DateString;
  to?: DateString;
  status?: InspectionStatus;
  page?: number;
  pageSize?: number;
  sort?: "dateAsc" | "dateDesc" | "equipment" | "operator";
}

export interface ScheduleInput {
  scheduledDate: DateString;
  equipmentId: string;
  inspectionTemplateId: string;
  assignedOperatorId: string;
  notes: string | null;
}

export const scheduleApi = {
  calendar: (from: DateString, to: DateString, assignedOperatorId?: string) =>
    apiRequest<ScheduleCalendarDay[]>("/schedules/calendar", { query: { from, to, assignedOperatorId } }),
  create: (input: ScheduleInput) => apiRequest<Schedule>("/schedules", { method: "POST", body: input }),
  update: (id: string, input: ScheduleInput) => apiRequest<Schedule>(`/schedules/${id}`, { method: "PUT", body: input }),
  cancel: (id: string, reason: string | null) => apiRequest<Schedule>(`/schedules/${id}/cancel`, { method: "POST", body: { reason } }),
  search: (q: ScheduleSearch) => apiRequest<Paged<Schedule>>("/schedules", { query: { ...q } }),
  /** 開始・再開。返り値は点検詳細。 */
  start: (scheduleId: string, expectedRevision: number | null) =>
    apiRequest<InspectionDetail>(`/schedules/${scheduleId}/start`, { method: "POST", body: { expectedRevision } }),
};

// ---- 点検 ----
export interface InspectionSearch {
  status?: InspectionStatus;
  factorySiteId?: string;
  equipmentId?: string;
  assignedOperatorId?: string;
  includeCancelled?: boolean;
  from?: DateString;
  to?: DateString;
  page?: number;
  pageSize?: number;
  sort?: "dateDesc" | "dateAsc" | "completedAsc" | "equipment";
}

export const inspectionApi = {
  search: (q: InspectionSearch) => apiRequest<Paged<InspectionListItem>>("/inspections", { query: { ...q } }),
  get: (id: string) => apiRequest<InspectionDetail>(`/inspections/${id}`),
  saveDraft: (id: string, expectedRevision: number, items: DraftItem[]) =>
    apiRequest<InspectionState>(`/inspections/${id}/draft`, { method: "PUT", body: { expectedRevision, items } }),
  complete: (id: string, expectedRevision: number) =>
    apiRequest<InspectionState>(`/inspections/${id}/complete`, { method: "POST", body: { expectedRevision } }),
  /** 誤って開始した点検を未実施に戻す（未入力・写真なし・初回開始のみ） */
  cancelStart: (id: string, expectedRevision: number) =>
    apiRequest<InspectionState>(`/inspections/${id}/cancel-start`, { method: "POST", body: { expectedRevision } }),
  approve: (id: string, expectedRevision: number) =>
    apiRequest<InspectionState>(`/inspections/${id}/approve`, { method: "POST", body: { expectedRevision } }),
  returnForCorrection: (id: string, expectedRevision: number, reason: string) =>
    apiRequest<InspectionState>(`/inspections/${id}/return`, { method: "POST", body: { expectedRevision, reason } }),
  notStarted: (q: WorklistSearch) => apiRequest<Paged<InspectionListItem>>("/inspections/not-started", { query: { ...q } }),
  approvalPending: (q: WorklistSearch) => apiRequest<Paged<InspectionListItem>>("/inspections/approval-pending", { query: { ...q } }),
  abnormal: (q: WorklistSearch) => apiRequest<Paged<AbnormalResult>>("/inspections/abnormal", { query: { ...q } }),
};

export interface WorklistSearch {
  from?: DateString;
  to?: DateString;
  factorySiteId?: string;
  equipmentId?: string;
  page?: number;
  pageSize?: number;
  sort?: string;
}

// ---- 写真 ----
export const photoApi = {
  upload(inspectionId: string, resultId: string, file: File, expectedRevision: number, caption?: string) {
    const form = new FormData();
    form.set("file", file, file.name);
    form.set("expectedRevision", String(expectedRevision));
    if (caption) form.set("caption", caption);
    return apiRequest<PhotoUploaded>(`/inspections/${inspectionId}/results/${resultId}/photos`, { method: "POST", form });
  },
  remove: (photoId: string, expectedRevision: number) =>
    apiRequest<PhotoDeleted>(`/photos/${photoId}`, { method: "DELETE", query: { expectedRevision } }),
};

// ---- 管理者 ----
export const dashboardApi = {
  get: (date?: DateString) => apiRequest<Dashboard>("/dashboard", { query: { date } }),
};

// ---- マスタ ----
type ListQuery = { page?: number; pageSize?: number; sort?: string; q?: string };

export const siteApi = {
  search: (q: ListQuery & { includeInactive?: boolean }) => apiRequest<Paged<FactorySite>>("/factory-sites", { query: { ...q } }),
  create: (b: { code: string; name: string; description: string | null }) =>
    apiRequest<FactorySite>("/factory-sites", { method: "POST", body: b }),
  update: (id: string, b: { name: string; description: string | null }) =>
    apiRequest<FactorySite>(`/factory-sites/${id}`, { method: "PUT", body: b }),
  setActive: (id: string, isActive: boolean) =>
    apiRequest<FactorySite>(`/factory-sites/${id}/active`, { method: "PATCH", body: { isActive } }),
};

export const locationApi = {
  search: (q: ListQuery & { factorySiteId?: string; includeInactive?: boolean }) =>
    apiRequest<Paged<Location>>("/locations", { query: { ...q } }),
  create: (b: { factorySiteId: string; code: string; name: string; floor: string | null; description: string | null }) =>
    apiRequest<Location>("/locations", { method: "POST", body: b }),
  update: (id: string, b: { name: string; floor: string | null; description: string | null }) =>
    apiRequest<Location>(`/locations/${id}`, { method: "PUT", body: b }),
  setActive: (id: string, isActive: boolean) => apiRequest<Location>(`/locations/${id}/active`, { method: "PATCH", body: { isActive } }),
};

export interface EquipmentInput {
  locationId: string;
  name: string;
  manufacturer: string | null;
  modelNumber: string | null;
  serialNumber: string | null;
  installedOn: DateString | null;
  notes: string | null;
}

export const equipmentApi = {
  search: (q: ListQuery & { factorySiteId?: string; locationId?: string; equipmentType?: EquipmentType; status?: EquipmentStatus }) =>
    apiRequest<Paged<Equipment>>("/equipments", { query: { ...q } }),
  create: (b: EquipmentInput & { equipmentCode: string; equipmentType: EquipmentType }) =>
    apiRequest<Equipment>("/equipments", { method: "POST", body: b }),
  update: (id: string, b: EquipmentInput & { status: EquipmentStatus }) =>
    apiRequest<Equipment>(`/equipments/${id}`, { method: "PUT", body: b }),
};

export const templateApi = {
  search: (q: ListQuery & { templateCode?: string; equipmentType?: EquipmentType; activeOnly?: boolean; latestOnly?: boolean }) =>
    apiRequest<Paged<TemplateSummary>>("/templates", { query: { ...q } }),
  get: (id: string) => apiRequest<TemplateDetail>(`/templates/${id}`),
  create: (b: { templateCode: string; name: string; equipmentType: EquipmentType; items: TemplateItemInput[] }) =>
    apiRequest<TemplateDetail>("/templates", { method: "POST", body: b }),
  updateDraft: (id: string, b: { name: string; items: TemplateItemInput[] }) =>
    apiRequest<TemplateDetail>(`/templates/${id}`, { method: "PUT", body: b }),
  deleteDraft: (id: string) => apiRequest<void>(`/templates/${id}`, { method: "DELETE" }),
  createNextVersion: (id: string) => apiRequest<TemplateDetail>(`/templates/${id}/versions`, { method: "POST" }),
  publish: (id: string, activate: boolean) => apiRequest<TemplateDetail>(`/templates/${id}/publish`, { method: "POST", body: { activate } }),
  setActive: (id: string, isActive: boolean) =>
    apiRequest<TemplateDetail>(`/templates/${id}/active`, { method: "PATCH", body: { isActive } }),
};

export const operatorApi = {
  search: (q: ListQuery & { role?: Role; includeInactive?: boolean }) => apiRequest<Paged<Operator>>("/operators", { query: { ...q } }),
  create: (b: { loginId: string; displayName: string; role: Role; password: string }) =>
    apiRequest<Operator>("/operators", { method: "POST", body: b }),
  update: (id: string, b: { displayName: string; role: Role }) => apiRequest<Operator>(`/operators/${id}`, { method: "PUT", body: b }),
  setActive: (id: string, isActive: boolean) => apiRequest<Operator>(`/operators/${id}/active`, { method: "PATCH", body: { isActive } }),
  resetPassword: (id: string, newPassword: string) =>
    apiRequest<void>(`/operators/${id}/password`, { method: "POST", body: { newPassword } }),
};

// ---- 監査・運用 ----
export interface AuditSearch {
  from?: DateString;
  to?: DateString;
  operatorId?: string;
  actionType?: AuditActionType;
  entityType?: AuditEntityType;
  entityId?: string;
  succeeded?: boolean;
  page?: number;
  pageSize?: number;
  sort?: "occurredDesc" | "occurredAsc";
}

export const auditApi = {
  search: (q: AuditSearch) => apiRequest<Paged<AuditLog>>("/audit-logs", { query: { ...q } }),
};
