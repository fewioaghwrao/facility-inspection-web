"use client";

import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { auditApi } from "@/lib/api/endpoints";
import type { AuditActionType, AuditEntityType, AuditLog } from "@/lib/api/types";
import { addDays, formatDateTimeJa, todayInBusinessZone } from "@/lib/format";
import { auditActionLabels, auditEntityLabels } from "@/lib/labels";
import { PageHeader } from "@/components/PageHeader";
import { Pagination } from "@/components/Pagination";
import { EmptyState, ErrorState, LoadingState } from "@/components/StateViews";
import { useOperatorOptions } from "@/features/admin/useSiteOptions";

/** 操作履歴（ADM-212 / WEB-ADM-013）。読み取り専用。 */
export default function AuditLogsPage() {
  const operators = useOperatorOptions();
  const [today] = useState(() => todayInBusinessZone());
  const [filter, setFilter] = useState({
    from: addDays(today, -6),
    to: today,
    operatorId: "",
    actionType: "" as AuditActionType | "",
    entityType: "" as AuditEntityType | "",
    succeeded: "" as "" | "true" | "false",
  });
  const [page, setPage] = useState(1);
  const query = {
    from: filter.from || undefined,
    to: filter.to || undefined,
    operatorId: filter.operatorId || undefined,
    actionType: filter.actionType || undefined,
    entityType: filter.entityType || undefined,
    succeeded: filter.succeeded === "" ? undefined : filter.succeeded === "true",
    page,
    pageSize: 10,
  };
  const { data, error, isPending, isFetching, refetch } = useQuery({
    queryKey: ["audit", "search", query],
    queryFn: () => auditApi.search(query),
    placeholderData: keepPreviousData,
  });
  const update = (patch: Partial<typeof filter>) => {
    setFilter((f) => ({ ...f, ...patch }));
    setPage(1);
  };

  return (
    <div className="space-y-5">
      <PageHeader title="操作履歴" description="誰が・いつ・何をしたかの記録です。記録は変更・削除できません。" />
      <form className="panel grid gap-4 p-4 sm:grid-cols-2 lg:grid-cols-3" onSubmit={(e) => e.preventDefault()} aria-label="絞り込み">
        <div>
          <label htmlFor="a-from" className="label">
            日付（から）
          </label>
          <input id="a-from" type="date" className="field" value={filter.from} onChange={(e) => update({ from: e.target.value })} />
        </div>
        <div>
          <label htmlFor="a-to" className="label">
            日付（まで）
          </label>
          <input id="a-to" type="date" className="field" value={filter.to} onChange={(e) => update({ to: e.target.value })} />
        </div>
        <div>
          <label htmlFor="a-op" className="label">
            操作者
          </label>
          <select id="a-op" className="field" value={filter.operatorId} onChange={(e) => update({ operatorId: e.target.value })}>
            <option value="">すべて</option>
            {operators.data?.items.map((o) => (
              <option key={o.id} value={o.id}>
                {o.displayName}（{o.loginId}）
              </option>
            ))}
          </select>
        </div>
        <div>
          <label htmlFor="a-action" className="label">
            操作
          </label>
          <select id="a-action" className="field" value={filter.actionType} onChange={(e) => update({ actionType: e.target.value as AuditActionType | "" })}>
            <option value="">すべて</option>
            {(Object.keys(auditActionLabels) as AuditActionType[]).map((a) => (
              <option key={a} value={a}>
                {auditActionLabels[a]}
              </option>
            ))}
          </select>
        </div>
        <div>
          <label htmlFor="a-entity" className="label">
            対象
          </label>
          <select id="a-entity" className="field" value={filter.entityType} onChange={(e) => update({ entityType: e.target.value as AuditEntityType | "" })}>
            <option value="">すべて</option>
            {(Object.keys(auditEntityLabels) as AuditEntityType[]).map((t) => (
              <option key={t} value={t}>
                {auditEntityLabels[t]}
              </option>
            ))}
          </select>
        </div>
        <div>
          <label htmlFor="a-result" className="label">
            結果
          </label>
          <select id="a-result" className="field" value={filter.succeeded} onChange={(e) => update({ succeeded: e.target.value as "" | "true" | "false" })}>
            <option value="">すべて</option>
            <option value="true">成功</option>
            <option value="false">失敗</option>
          </select>
        </div>
      </form>

      {isPending ? (
        <LoadingState />
      ) : error ? (
        <ErrorState error={error} onRetry={() => refetch()} />
      ) : data.items.length === 0 ? (
        <div className="panel">
          <EmptyState title="条件に合う記録はありません" />
        </div>
      ) : (
        <>
          <ol className="panel divide-y divide-line" aria-busy={isFetching}>
            {data.items.map((log) => (
              <LogRow key={log.id} log={log} />
            ))}
          </ol>
          <Pagination page={data.page} pageSize={data.pageSize} totalCount={data.totalCount} onChange={setPage} disabled={isFetching} />
        </>
      )}
    </div>
  );
}

function LogRow({ log }: { log: AuditLog }) {
  const hasDetail = log.before != null || log.after != null || log.reason || log.correlationId;
  return (
    <li className="px-4 py-3">
      <div className="grid gap-x-4 gap-y-1 sm:grid-cols-[8rem_minmax(0,1fr)_auto] sm:items-center">
        <span className="text-sm tabular-nums text-ink-muted">{formatDateTimeJa(log.occurredAtUtc)}</span>
        <span>
          <span className="font-bold">{auditActionLabels[log.actionType]}</span>
          <span className="ml-2">{auditEntityLabels[log.entityType]}</span>
          <span className="ml-2 text-ink-muted">{log.operatorName ?? "（操作者不明）"}</span>
          {log.reason && <span className="block text-sm whitespace-pre-wrap">理由：{log.reason}</span>}
        </span>
        <span className={`chip ${log.succeeded ? "status-approved" : "status-returned"}`}>
          <span aria-hidden>{log.succeeded ? "✓" : "✕"}</span>
          {log.succeeded ? "成功" : "失敗"}
        </span>
      </div>
      {hasDetail && (
        <details className="mt-2 sm:ml-[9rem]">
          <summary className="cursor-pointer text-sm text-primary">変更内容を見る</summary>
          <div className="mt-2 grid gap-2 md:grid-cols-2">
            <JsonBlock label="変更前" value={log.before} />
            <JsonBlock label="変更後" value={log.after} />
          </div>
          <p className="mt-1 text-xs text-ink-muted">
            対象ID {log.entityId ?? "—"}
            {log.correlationId && `・相関ID ${log.correlationId}`}
          </p>
        </details>
      )}
    </li>
  );
}

function JsonBlock({ label, value }: { label: string; value: unknown }) {
  return (
    <div>
      <p className="text-xs font-bold text-ink-muted">{label}</p>
      <pre className="mt-1 max-h-64 overflow-auto rounded-md border border-line bg-steel p-2 text-xs leading-relaxed whitespace-pre-wrap">
        {value == null ? "—" : JSON.stringify(value, null, 2)}
      </pre>
    </div>
  );
}
