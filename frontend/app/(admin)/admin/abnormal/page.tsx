"use client";

import { keepPreviousData, useQuery } from "@tanstack/react-query";
import Link from "next/link";
import { useState } from "react";
import { inspectionApi } from "@/lib/api/endpoints";
import type { AbnormalResult } from "@/lib/api/types";
import { formatDateJa, formatNumber } from "@/lib/format";
import { PageHeader } from "@/components/PageHeader";
import { Pagination } from "@/components/Pagination";
import { EmptyState, ErrorState, LoadingState } from "@/components/StateViews";
import { StatusBadge } from "@/components/StatusBadge";
import { emptyWorklistFilter, toWorklistQuery, WorklistFilters } from "@/features/admin/WorklistFilters";

/** 異常一覧（ADM-204 / WEB-ADM-005）。項目単位。 */
export default function AbnormalPage() {
  const [filter, setFilter] = useState(emptyWorklistFilter);
  const [page, setPage] = useState(1);
  const query = { ...toWorklistQuery(filter), page, pageSize: 5 };
  const { data, error, isPending, isFetching, refetch } = useQuery({
    queryKey: ["inspections", "abnormal", query],
    queryFn: () => inspectionApi.abnormal(query),
    placeholderData: keepPreviousData,
  });

  return (
    <div className="space-y-5">
      <PageHeader title="異常" description="完了以降の点検で異常と判定された項目です（実施中の下書きは含みません）。" />
      <WorklistFilters
        value={filter}
        onChange={(v) => {
          setFilter(v);
          setPage(1);
        }}
      />
      {isPending ? (
        <LoadingState />
      ) : error ? (
        <ErrorState error={error} onRetry={() => refetch()} />
      ) : data.items.length === 0 ? (
        <div className="panel">
          <EmptyState title="条件に合う異常はありません" />
        </div>
      ) : (
        <>
          <ul className="panel divide-y divide-line" aria-busy={isFetching}>
            {data.items.map((a) => (
              <li key={a.resultId}>
                <Link href={`/admin/inspections/${a.inspectionId}`} className="grid grid-cols-[auto_minmax(0,1fr)] gap-x-3 px-4 py-3 hover:bg-steel">
                  <span aria-hidden className="pt-0.5 font-bold text-danger">
                    ▲
                  </span>
                  <span className="min-w-0">
                    <span className="flex flex-wrap items-baseline gap-x-3">
                      <span>
                        <span className="font-bold tabular-nums">{a.equipmentCode}</span> {a.equipmentName}
                      </span>
                      <span className="font-bold">{a.itemName}</span>
                      <span className="font-bold text-danger">{abnormalText(a)}</span>
                    </span>
                    <span className="mt-1 flex flex-wrap items-center gap-2 text-sm text-ink-muted">
                      {formatDateJa(a.scheduledDate)}・{a.factorySiteName} {a.locationName}・{a.performedByOperatorName ?? "—"}
                      {a.photoCount > 0 && <span>・写真 {a.photoCount}枚</span>}
                      <StatusBadge status={a.status} />
                    </span>
                    {a.comment && <span className="mt-1 block text-sm">コメント：{a.comment}</span>}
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

function abnormalText(a: AbnormalResult) {
  if (a.inputType === "Numeric") {
    const range =
      a.minimumValue !== null && a.maximumValue !== null
        ? `基準 ${formatNumber(a.minimumValue)}～${formatNumber(a.maximumValue)}`
        : a.minimumValue !== null
          ? `基準 ${formatNumber(a.minimumValue)} 以上`
          : `基準 ${formatNumber(a.maximumValue)} 以下`;
    return `${formatNumber(a.numericValue, a.unit)}（${range}）`;
  }
  return a.inputType === "DoneNotDone" ? "未実施" : "異常";
}
