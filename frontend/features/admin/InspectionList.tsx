"use client";

import Link from "next/link";
import type { InspectionListItem } from "@/lib/api/types";
import { formatDateJa, formatDateTimeJa } from "@/lib/format";
import { StatusBadge } from "@/components/StatusBadge";

/** 点検一覧の行（実施状況・承認待ち・未実施で共通）。 */
export function InspectionList({
  items,
  hrefFor,
  busy,
  show = "default",
}: {
  items: InspectionListItem[];
  hrefFor: (item: InspectionListItem) => string | null;
  busy?: boolean;
  show?: "default" | "completed" | "assignee";
}) {
  return (
    <ul className="panel divide-y divide-line" aria-busy={busy}>
      {items.map((item) => {
        const href = hrefFor(item);
        const body = (
          <div className="grid gap-x-4 gap-y-1 px-4 py-3 sm:grid-cols-[8rem_minmax(0,1fr)_auto] sm:items-center">
            <span className="text-sm tabular-nums">{formatDateJa(item.scheduledDate)}</span>
            <span className="min-w-0">
              <span className="font-bold tabular-nums">{item.equipmentCode}</span> {item.equipmentName}
              <span className="block text-sm text-ink-muted">
                {item.factorySiteName} {item.locationName}・{item.templateName}（第{item.templateVersion}版）
              </span>
              <span className="block text-sm text-ink-muted">
                担当 {item.assignedOperatorName}
                {show === "completed" && item.completedAtUtc && `・完了 ${formatDateTimeJa(item.completedAtUtc)}`}
                {show === "default" && item.reviewedAtUtc && `・確認 ${formatDateTimeJa(item.reviewedAtUtc)}`}
              </span>
            </span>
            <span className="flex flex-wrap items-center gap-2">
              {item.abnormalCount > 0 && (
                <span className="chip status-returned">
                  <span aria-hidden>▲</span>異常 {item.abnormalCount}
                </span>
              )}
              <StatusBadge status={item.status} />
            </span>
          </div>
        );
        return (
          <li key={item.scheduleId}>
            {href ? (
              <Link href={href} className="block hover:bg-steel">
                {body}
              </Link>
            ) : (
              body
            )}
          </li>
        );
      })}
    </ul>
  );
}
