"use client";

import { useQuery } from "@tanstack/react-query";
import { auditApi } from "@/lib/api/endpoints";
import { formatDateTimeJa } from "@/lib/format";
import { auditActionLabels } from "@/lib/labels";
import { ErrorState, LoadingState } from "@/components/StateViews";

/** 対象（点検など）の操作履歴を古い順に出す。 */
export function AuditTrail({ entityId, title = "操作履歴" }: { entityId: string; title?: string }) {
  const { data, error, isPending, refetch } = useQuery({
    queryKey: ["audit", "entity", entityId],
    queryFn: () => auditApi.search({ entityId, sort: "occurredAsc", pageSize: 100 }),
  });
  return (
    <section className="panel" aria-labelledby={`trail-${entityId}`}>
      <h2 id={`trail-${entityId}`} className="border-b border-line px-4 py-3 font-bold">
        {title}
      </h2>
      {isPending ? (
        <LoadingState />
      ) : error ? (
        <div className="p-4">
          <ErrorState error={error} onRetry={() => refetch()} />
        </div>
      ) : data.items.length === 0 ? (
        <p className="px-4 py-4 text-ink-muted">記録はありません。</p>
      ) : (
        <ol className="divide-y divide-line">
          {data.items.map((log) => (
            <li key={log.id} className="grid grid-cols-[7.5rem_minmax(0,1fr)] gap-x-3 px-4 py-2 text-sm">
              <span className="tabular-nums text-ink-muted">{formatDateTimeJa(log.occurredAtUtc)}</span>
              <span>
                <span className="font-bold">{auditActionLabels[log.actionType]}</span>
                <span className="ml-2 text-ink-muted">{log.operatorName ?? "—"}</span>
                {log.reason && <span className="block whitespace-pre-wrap">理由：{log.reason}</span>}
              </span>
            </li>
          ))}
        </ol>
      )}
    </section>
  );
}
