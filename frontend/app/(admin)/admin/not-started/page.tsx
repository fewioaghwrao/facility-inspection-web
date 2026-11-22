"use client";

import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { inspectionApi } from "@/lib/api/endpoints";
import { todayInBusinessZone } from "@/lib/format";
import { PageHeader } from "@/components/PageHeader";
import { Pagination } from "@/components/Pagination";
import { EmptyState, ErrorState, LoadingState } from "@/components/StateViews";
import { InspectionList } from "@/features/admin/InspectionList";
import { toWorklistQuery, WorklistFilters } from "@/features/admin/WorklistFilters";

/** 未実施一覧（ADM-205 / WEB-ADM-004）。既定は今日までの予定（期限が来ているもの）。 */
export default function NotStartedPage() {
  const [filter, setFilter] = useState(() => ({ from: "", to: todayInBusinessZone(), factorySiteId: "" }));
  const [page, setPage] = useState(1);
  const query = { ...toWorklistQuery(filter), page, pageSize: 5 };
  const { data, error, isPending, isFetching, refetch } = useQuery({
    queryKey: ["inspections", "not-started", query],
    queryFn: () => inspectionApi.notStarted(query),
    placeholderData: keepPreviousData,
  });

  return (
    <div className="space-y-5">
      <PageHeader title="未実施" description="取消されていない予定のうち、まだ開始されていない点検です。既定では今日までの予定を表示します。" />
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
          <EmptyState title="未実施の点検はありません" />
        </div>
      ) : (
        <>
          <InspectionList items={data.items} busy={isFetching} hrefFor={() => null} show="assignee" />
          <Pagination page={data.page} pageSize={data.pageSize} totalCount={data.totalCount} onChange={setPage} disabled={isFetching} />
          <p className="text-sm text-ink-muted">担当者の変更や取消は「予定管理」から行えます（開始前の予定のみ）。</p>
        </>
      )}
    </div>
  );
}
