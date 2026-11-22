"use client";

import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { inspectionApi } from "@/lib/api/endpoints";
import { PageHeader } from "@/components/PageHeader";
import { Pagination } from "@/components/Pagination";
import { EmptyState, ErrorState, LoadingState } from "@/components/StateViews";
import { InspectionList } from "@/features/admin/InspectionList";
import { emptyWorklistFilter, toWorklistQuery, WorklistFilters } from "@/features/admin/WorklistFilters";

/** 承認待ち一覧（ADM-206 / WEB-ADM-006）。完了の古い順。 */
export default function ApprovalsPage() {
  const [filter, setFilter] = useState(emptyWorklistFilter);
  const [page, setPage] = useState(1);
  const query = { ...toWorklistQuery(filter), page, pageSize: 5 };
  const { data, error, isPending, isFetching, refetch } = useQuery({
    queryKey: ["inspections", "approval-pending", query],
    queryFn: () => inspectionApi.approvalPending(query),
    placeholderData: keepPreviousData,
  });

  return (
    <div className="space-y-5">
      <PageHeader title="承認待ち" description="完了した点検を古い順に並べています。結果を確認して承認または差戻しを行います。" />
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
          <EmptyState title="承認待ちの点検はありません" />
        </div>
      ) : (
        <>
          <InspectionList items={data.items} busy={isFetching} show="completed" hrefFor={(i) => (i.inspectionId ? `/admin/approvals/${i.inspectionId}` : null)} />
          <Pagination page={data.page} pageSize={data.pageSize} totalCount={data.totalCount} onChange={setPage} disabled={isFetching} />
        </>
      )}
    </div>
  );
}
