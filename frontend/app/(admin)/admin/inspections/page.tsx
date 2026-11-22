"use client";

import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { inspectionApi } from "@/lib/api/endpoints";
import type { InspectionStatus } from "@/lib/api/types";
import { inspectionStatuses, statusMeta } from "@/lib/status";
import { PageHeader } from "@/components/PageHeader";
import { Pagination } from "@/components/Pagination";
import { EmptyState, ErrorState, LoadingState } from "@/components/StateViews";
import { InspectionList } from "@/features/admin/InspectionList";
import { emptyWorklistFilter, toWorklistQuery, WorklistFilters } from "@/features/admin/WorklistFilters";

/** 点検実施状況（ADM-202 / WEB-ADM-002） */
export default function AdminInspectionsPage() {
  const [filter, setFilter] = useState(emptyWorklistFilter);
  const [status, setStatus] = useState<InspectionStatus | "">("");
  const [page, setPage] = useState(1);
  const query = { ...toWorklistQuery(filter), status: status || undefined, page, pageSize: 5, sort: "dateDesc" as const };
  const { data, error, isPending, isFetching, refetch } = useQuery({
    queryKey: ["inspections", "all", query],
    queryFn: () => inspectionApi.search(query),
    placeholderData: keepPreviousData,
  });

  return (
    <div className="space-y-5">
      <PageHeader title="点検実施状況" description="すべての点検の状態を確認します。行を選ぶと結果を表示します。" />
      <WorklistFilters
        value={filter}
        onChange={(v) => {
          setFilter(v);
          setPage(1);
        }}
      >
        <div>
          <label htmlFor="f-status" className="label">
            状態
          </label>
          <select
            id="f-status"
            className="field"
            value={status}
            onChange={(e) => {
              setStatus(e.target.value as InspectionStatus | "");
              setPage(1);
            }}
          >
            <option value="">すべて</option>
            {inspectionStatuses.map((s) => (
              <option key={s} value={s}>
                {statusMeta[s].label}
              </option>
            ))}
          </select>
        </div>
      </WorklistFilters>
      {isPending ? (
        <LoadingState />
      ) : error ? (
        <ErrorState error={error} onRetry={() => refetch()} />
      ) : data.items.length === 0 ? (
        <div className="panel">
          <EmptyState title="条件に合う点検はありません" />
        </div>
      ) : (
        <>
          <InspectionList items={data.items} busy={isFetching} hrefFor={(i) => (i.inspectionId ? `/admin/inspections/${i.inspectionId}` : null)} />
          <Pagination page={data.page} pageSize={data.pageSize} totalCount={data.totalCount} onChange={setPage} disabled={isFetching} />
        </>
      )}
    </div>
  );
}
