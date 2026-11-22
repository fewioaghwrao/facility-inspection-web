"use client";

import { keepPreviousData, useQuery } from "@tanstack/react-query";
import Link from "next/link";
import { useState } from "react";
import { inspectionApi } from "@/lib/api/endpoints";
import type { InspectionStatus } from "@/lib/api/types";
import { formatDateJa, formatDateTimeJa } from "@/lib/format";
import { inspectionStatuses, statusMeta } from "@/lib/status";
import { Pagination } from "@/components/Pagination";
import { EmptyState, ErrorState, LoadingState } from "@/components/StateViews";
import { StatusBadge } from "@/components/StatusBadge";

/** 担当点検一覧（MEM-102 / WEB-MEM-003） */
export default function MemberInspectionsPage() {
  const [status, setStatus] = useState<InspectionStatus | "">("");
  const [from, setFrom] = useState("");
  const [to, setTo] = useState("");
  const [page, setPage] = useState(1);

  const query = { status: status || undefined, from: from || undefined, to: to || undefined, page, pageSize: 5, sort: "dateDesc" as const };
  const { data, error, isPending, isFetching, refetch } = useQuery({
    queryKey: ["inspections", "mine", query],
    queryFn: () => inspectionApi.search(query),
    placeholderData: keepPreviousData,
  });

  const resetPage = <T,>(set: (v: T) => void) => (v: T) => {
    set(v);
    setPage(1);
  };

  return (
    <div className="space-y-5">
      <h1 className="text-[1.5rem] font-bold">担当点検一覧</h1>

      <form className="panel grid gap-4 p-4 sm:grid-cols-3" onSubmit={(e) => e.preventDefault()} aria-label="絞り込み">
        <div>
          <label htmlFor="status" className="label">
            状態
          </label>
          <select id="status" className="field" value={status} onChange={(e) => resetPage(setStatus)(e.target.value as InspectionStatus | "")}>
            <option value="">すべて</option>
            {inspectionStatuses.map((s) => (
              <option key={s} value={s}>
                {statusMeta[s].label}
              </option>
            ))}
          </select>
        </div>
        <div>
          <label htmlFor="from" className="label">
            予定日（から）
          </label>
          <input id="from" type="date" className="field" value={from} onChange={(e) => resetPage(setFrom)(e.target.value)} />
        </div>
        <div>
          <label htmlFor="to" className="label">
            予定日（まで）
          </label>
          <input id="to" type="date" className="field" value={to} onChange={(e) => resetPage(setTo)(e.target.value)} />
        </div>
      </form>

      {isPending ? (
        <LoadingState />
      ) : error ? (
        <ErrorState error={error} onRetry={() => refetch()} />
      ) : data.items.length === 0 ? (
        <div className="panel">
          <EmptyState title="条件に合う点検はありません">状態や期間を変えてください。</EmptyState>
        </div>
      ) : (
        <>
          <ul className="panel divide-y divide-line" aria-busy={isFetching}>
            {data.items.map((item) => (
              <li key={item.scheduleId}>
                <Link
                  href={item.inspectionId ? `/member/inspections/${item.inspectionId}` : "/member"}
                  className="grid gap-x-4 gap-y-1 px-4 py-3 hover:bg-steel sm:grid-cols-[8rem_minmax(0,1fr)_auto] sm:items-center"
                >
                  <span className="text-sm tabular-nums">{formatDateJa(item.scheduledDate)}</span>
                  <span>
                    <span className="font-bold tabular-nums">{item.equipmentCode}</span> {item.equipmentName}
                    <span className="block text-sm text-ink-muted">
                      {item.locationName}・{item.templateName}
                      {item.completedAtUtc && `・完了 ${formatDateTimeJa(item.completedAtUtc)}`}
                    </span>
                  </span>
                  <span className="flex items-center gap-2">
                    {item.abnormalCount > 0 && <span className="chip status-returned">異常 {item.abnormalCount}</span>}
                    <StatusBadge status={item.status} />
                  </span>
                </Link>
              </li>
            ))}
          </ul>
          <Pagination page={data.page} pageSize={data.pageSize} totalCount={data.totalCount} onChange={setPage} disabled={isFetching} />
        </>
      )}
    </div>
  );
}
