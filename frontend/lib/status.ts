import type { InspectionStatus } from "./api/types";

/** 状態の文言（詳細設計書 11.3）。色だけで区別しないよう、記号も併記する。 */
export const statusMeta: Record<InspectionStatus, { label: string; mark: string; tone: string }> = {
  NotStarted: { label: "未実施", mark: "○", tone: "status-not-started" },
  InProgress: { label: "実施中", mark: "◐", tone: "status-in-progress" },
  Completed: { label: "完了・承認待ち", mark: "●", tone: "status-completed" },
  Returned: { label: "差戻し", mark: "↺", tone: "status-returned" },
  Approved: { label: "承認済み", mark: "✓", tone: "status-approved" },
};

export const inspectionStatuses: InspectionStatus[] = ["NotStarted", "InProgress", "Completed", "Returned", "Approved"];

/** 担当者が開始・再開できる状態 */
export function canStart(status: InspectionStatus) {
  return status === "NotStarted" || status === "Returned" || status === "InProgress";
}
