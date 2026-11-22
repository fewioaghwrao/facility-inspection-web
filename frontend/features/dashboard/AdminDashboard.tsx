"use client";

import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { dashboardApi } from "@/lib/api/endpoints";
import type { Dashboard, InspectionStatus } from "@/lib/api/types";
import { addDays, formatDateJa, formatDateTimeJa, formatNumber, todayInBusinessZone } from "@/lib/format";
import { statusMeta } from "@/lib/status";
import { EmptyState, ErrorState, LoadingState } from "@/components/StateViews";
import { StatusBadge } from "@/components/StatusBadge";

/** 管理者ダッシュボード（ADM-201 / WEB-ADM-001） */
export function AdminDashboard() {
  const [today] = useState(() => todayInBusinessZone());
  const [date, setDate] = useState(today);
  const { data, error, isPending, isFetching, refetch } = useQuery({
    queryKey: ["dashboard", date],
    queryFn: () => dashboardApi.get(date),
    refetchInterval: 60_000,
  });

  return (
    <div className="space-y-6">
      <div className="flex flex-wrap items-end gap-3">
        <h1 className="text-[1.5rem] font-bold">{date === today ? "今日" : formatDateJa(date)}の点検状況</h1>
        <div className="ml-auto flex items-center gap-2">
          <button type="button" className="btn" onClick={() => setDate(addDays(date, -1))} aria-label="前の日">
            ‹
          </button>
          <label className="sr-only" htmlFor="dashboard-date">
            対象日
          </label>
          <input id="dashboard-date" type="date" className="field w-auto" value={date} onChange={(e) => e.target.value && setDate(e.target.value)} />
          <button type="button" className="btn" onClick={() => setDate(addDays(date, 1))} aria-label="次の日">
            ›
          </button>
          {date !== today && (
            <button type="button" className="btn" onClick={() => setDate(today)}>
              今日
            </button>
          )}
        </div>
      </div>

      {isPending ? (
        <LoadingState />
      ) : error ? (
        <ErrorState error={error} onRetry={() => refetch()} />
      ) : (
        <DashboardBody data={data} refreshing={isFetching} />
      )}
    </div>
  );
}

const barOrder: { status: InspectionStatus; key: keyof Dashboard["today"]; fill: string }[] = [
  { status: "Approved", key: "approved", fill: "bg-safe" },
  { status: "Completed", key: "completed", fill: "bg-primary" },
  { status: "InProgress", key: "inProgress", fill: "bg-caution" },
  { status: "Returned", key: "returned", fill: "bg-danger" },
  { status: "NotStarted", key: "notStarted", fill: "bg-steel-deep" },
];

function DashboardBody({ data, refreshing }: { data: Dashboard; refreshing: boolean }) {
  const t = data.today;
  const rate = t.progressRate === null ? null : Math.round(t.progressRate * 100);
  const maxTrend = Math.max(1, ...data.trend.map((d) => d.total));

  return (
    <>
      {/* 主役：当日の進捗。1本の帯で状態の内訳を見せ、件数は凡例に文字で出す */}
      <section className="panel p-5" aria-labelledby="progress-title" aria-busy={refreshing}>
        <div className="flex flex-wrap items-baseline gap-x-4 gap-y-1">
          <h2 id="progress-title" className="font-bold">
            進捗
          </h2>
          <p className="text-[2.75rem] leading-none font-bold tabular-nums">
            {rate === null ? "—" : `${rate}%`}
          </p>
          <p className="text-ink-muted">
            予定 {t.total}件のうち 実施済み {t.completed + t.approved}件
          </p>
        </div>
        {t.total === 0 ? (
          <p className="mt-4 text-ink-muted">この日の予定はありません。</p>
        ) : (
          <>
            <div className="mt-4 flex h-6 overflow-hidden rounded-md border border-line" role="img" aria-label={barOrder.map((b) => `${statusMeta[b.status].label}${t[b.key]}件`).join("、")}>
              {barOrder.map((b) =>
                (t[b.key] as number) > 0 ? <div key={b.status} className={b.fill} style={{ width: `${((t[b.key] as number) / t.total) * 100}%` }} /> : null,
              )}
            </div>
            <ul className="mt-3 flex flex-wrap gap-x-5 gap-y-1 text-sm">
              {barOrder.map((b) => (
                <li key={b.status} className="flex items-center gap-2">
                  <span aria-hidden className={`inline-block h-3 w-3 rounded-sm border border-line ${b.fill}`} />
                  {statusMeta[b.status].label}
                  <span className="font-bold tabular-nums">{t[b.key] as number}</span>
                </li>
              ))}
            </ul>
          </>
        )}
      </section>

      <section aria-label="対応が必要なもの" className="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
        <Metric label="承認待ち" value={data.approvalPending} note="完了済みで承認を待っている点検" />
        <Metric label="期限超過の未実施" value={data.overdueNotStarted} note={`${formatDateJa(data.date, false)}より前の予定`} alert={data.overdueNotStarted > 0} />
        <Metric label="差戻し中" value={data.awaitingRework} note={`期限超過の実施中 ${data.overdueInProgress}件`} />
        <Metric
          label="異常"
          value={data.abnormal.resultCount}
          note={`${formatDateJa(data.abnormal.from, false)}～ の${data.abnormal.inspectionCount}点検`}
          alert={data.abnormal.resultCount > 0}
        />
      </section>

      <div className="grid gap-6 lg:grid-cols-2">
        <section className="panel" aria-labelledby="pending-title">
          <h2 id="pending-title" className="border-b border-line px-4 py-3 font-bold">
            承認待ち（古い順）
          </h2>
          {data.pendingApprovals.length === 0 ? (
            <EmptyState title="承認待ちの点検はありません" />
          ) : (
            <ul className="divide-y divide-line">
              {data.pendingApprovals.map((p) => (
                <li key={p.inspectionId} className="flex flex-wrap items-center gap-x-3 gap-y-1 px-4 py-3">
                  <span className="font-bold tabular-nums">{p.equipmentCode}</span>
                  <span className="min-w-0 flex-1 truncate">{p.equipmentName}</span>
                  {p.abnormalCount > 0 && <span className="chip status-returned">異常 {p.abnormalCount}</span>}
                  <span className="w-full text-sm text-ink-muted">
                    {p.performedByOperatorName}・完了 {formatDateTimeJa(p.completedAtUtc)}
                  </span>
                </li>
              ))}
            </ul>
          )}
        </section>

        <section className="panel" aria-labelledby="abnormal-title">
          <h2 id="abnormal-title" className="border-b border-line px-4 py-3 font-bold">
            最近の異常
          </h2>
          {data.recentAbnormal.length === 0 ? (
            <EmptyState title="期間内の異常はありません" />
          ) : (
            <ul className="divide-y divide-line">
              {data.recentAbnormal.map((a) => (
                <li key={a.resultId} className="grid grid-cols-[auto_1fr] gap-x-3 px-4 py-3">
                  <span aria-hidden className="pt-0.5 font-bold text-danger">
                    ▲
                  </span>
                  <div className="min-w-0">
                    <p>
                      <span className="font-bold tabular-nums">{a.equipmentCode}</span> {a.itemName}
                      <span className="ml-2 font-bold text-danger">{abnormalValue(a)}</span>
                    </p>
                    <p className="flex flex-wrap items-center gap-2 text-sm text-ink-muted">
                      {formatDateJa(a.scheduledDate)}・{a.locationName}
                      <StatusBadge status={a.status} />
                    </p>
                  </div>
                </li>
              ))}
            </ul>
          )}
        </section>
      </div>

      <section className="panel p-4" aria-labelledby="trend-title">
        <h2 id="trend-title" className="mb-3 font-bold">
          直近{data.trend.length}日の予定と実施
        </h2>
        <table className="w-full table-fixed text-center text-sm">
          <caption className="sr-only">日別の予定件数と実施済み件数</caption>
          <tbody>
            <tr className="h-28 align-bottom">
              {data.trend.map((d) => (
                <td key={d.date} className="px-1">
                  <div className="relative mx-auto h-24 w-full max-w-10" aria-hidden>
                    <div className="absolute inset-x-0 bottom-0 rounded-t-sm bg-steel-deep" style={{ height: `${(d.total / maxTrend) * 100}%` }} />
                    <div className="absolute inset-x-0 bottom-0 rounded-t-sm bg-primary" style={{ height: `${(d.done / maxTrend) * 100}%` }} />
                  </div>
                </td>
              ))}
            </tr>
            <tr>
              {data.trend.map((d) => (
                <td key={d.date} className="px-1 pt-1 tabular-nums">
                  <span className="block">{formatDateJa(d.date, false)}</span>
                  <span className="block text-ink-muted">
                    {d.done}/{d.total}
                  </span>
                </td>
              ))}
            </tr>
          </tbody>
        </table>
        <p className="mt-2 text-xs text-ink-muted">濃い部分が実施済み（完了・承認済み）、薄い部分が予定件数です。</p>
      </section>

      <p className="text-right text-xs text-ink-muted">集計 {formatDateTimeJa(data.generatedAtUtc)}（1分ごとに更新）</p>
    </>
  );
}

function Metric({ label, value, note, alert = false }: { label: string; value: number; note: string; alert?: boolean }) {
  return (
    <div className={`panel p-4 ${alert ? "border-danger" : ""}`}>
      <p className="text-sm font-bold">{label}</p>
      <p className={`text-[2rem] leading-tight font-bold tabular-nums ${alert ? "text-danger" : ""}`}>{value}</p>
      <p className="text-sm text-ink-muted">{note}</p>
    </div>
  );
}

function abnormalValue(a: Dashboard["recentAbnormal"][number]) {
  if (a.inputType === "Numeric") return formatNumber(a.numericValue, a.unit);
  if (a.inputType === "DoneNotDone") return "未実施";
  return "異常";
}
