import { apiRequest, resetCsrfToken } from "./client";
import type {
  Dashboard,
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
  from?: DateString;
  to?: DateString;
  status?: InspectionStatus;
  page?: number;
  pageSize?: number;
  sort?: "dateAsc" | "dateDesc" | "equipment" | "operator";
}

export const scheduleApi = {
  calendar: (from: DateString, to: DateString) =>
    apiRequest<ScheduleCalendarDay[]>("/schedules/calendar", { query: { from, to } }),
  search: (q: ScheduleSearch) => apiRequest<Paged<Schedule>>("/schedules", { query: { ...q } }),
  /** 開始・再開。返り値は点検詳細。 */
  start: (scheduleId: string, expectedRevision: number | null) =>
    apiRequest<InspectionDetail>(`/schedules/${scheduleId}/start`, { method: "POST", body: { expectedRevision } }),
};

// ---- 点検 ----
export interface InspectionSearch {
  status?: InspectionStatus;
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
};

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
