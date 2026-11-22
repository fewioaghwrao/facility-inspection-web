"use client";

import { useQuery } from "@tanstack/react-query";
import { operationsApi } from "@/lib/api/endpoints";
import { formatBytes, formatDateTimeJa } from "@/lib/format";
import { backupHealthMeta } from "@/lib/labels";
import { PageHeader } from "@/components/PageHeader";
import { ErrorState, LoadingState } from "@/components/StateViews";

/** バックアップ状態（ADM-213 / WEB-ADM-014）。表示のみで、実行・復元はサーバー管理者が行う。 */
export default function BackupsPage() {
  const { data, error, isPending, isFetching, refetch } = useQuery({ queryKey: ["operations", "backups"], queryFn: operationsApi.backups });

  return (
    <div className="space-y-5">
      <PageHeader
        title="バックアップ状態"
        description="データベースと写真のバックアップ結果です。この画面からは実行・復元できません（サーバー管理者の作業）。"
        actions={
          <button type="button" className="btn" onClick={() => refetch()} disabled={isFetching}>
            {isFetching ? "確認しています…" : "再確認"}
          </button>
        }
      />
      {isPending ? (
        <LoadingState />
      ) : error ? (
        <ErrorState error={error} onRetry={() => refetch()} />
      ) : (
        <>
          <section className={`panel p-5 ${data.status === "Failed" ? "border-danger" : ""}`} aria-labelledby="backup-status">
            <div className="flex flex-wrap items-center gap-3">
              <h2 id="backup-status" className="font-bold">
                現在の状態
              </h2>
              <span className={`chip text-base ${backupHealthMeta[data.status].tone}`}>
                <span aria-hidden>{backupHealthMeta[data.status].mark}</span>
                {backupHealthMeta[data.status].label}
              </span>
            </div>
            <p className="mt-2">{backupHealthMeta[data.status].note}</p>
            <dl className="mt-4 grid gap-x-6 gap-y-1 text-sm sm:grid-cols-[auto_1fr]">
              <dt className="text-ink-muted">最後に成功した日時</dt>
              <dd>
                {formatDateTimeJa(data.lastSuccessAtUtc)}
                {data.hoursSinceLastSuccess !== null && <span className="ml-2 text-ink-muted">（{data.hoursSinceLastSuccess}時間前）</span>}
              </dd>
              <dt className="text-ink-muted">最後に実行した日時</dt>
              <dd>
                {formatDateTimeJa(data.lastAttemptAtUtc)}
                {data.lastAttemptSucceeded === false && <span className="ml-2 font-bold text-danger">失敗</span>}
              </dd>
              <dt className="text-ink-muted">警告の基準</dt>
              <dd>最後の成功から {data.warnAfterHours} 時間を超えたら「古い」と表示</dd>
              <dt className="text-ink-muted">確認日時</dt>
              <dd>{formatDateTimeJa(data.checkedAtUtc)}</dd>
            </dl>
          </section>

          <section className="panel" aria-labelledby="backup-history">
            <h2 id="backup-history" className="border-b border-line px-4 py-3 font-bold">
              直近の実行履歴
            </h2>
            {data.recent.length === 0 ? (
              <p className="px-4 py-6 text-ink-muted">記録がありません。ローカルでは backend/scripts/backup-local.ps1 を実行すると記録されます。</p>
            ) : (
              <div className="overflow-x-auto">
                <table className="w-full min-w-[40rem] text-sm">
                  <thead className="bg-steel text-left">
                    <tr>
                      <th scope="col" className="px-4 py-2">
                        開始
                      </th>
                      <th scope="col" className="px-4 py-2">
                        結果
                      </th>
                      <th scope="col" className="px-4 py-2 text-right">
                        DB
                      </th>
                      <th scope="col" className="px-4 py-2 text-right">
                        写真
                      </th>
                      <th scope="col" className="px-4 py-2">
                        バックアップID・メッセージ
                      </th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-line">
                    {data.recent.map((m) => (
                      <tr key={m.backupSetId}>
                        <td className="px-4 py-2 tabular-nums">{formatDateTimeJa(m.startedAtUtc)}</td>
                        <td className="px-4 py-2">
                          <span className={`chip ${m.succeeded ? "status-approved" : "status-returned"}`}>
                            <span aria-hidden>{m.succeeded ? "✓" : "✕"}</span>
                            {m.succeeded ? "成功" : "失敗"}
                          </span>
                        </td>
                        <td className="px-4 py-2 text-right tabular-nums">{m.databaseBytes != null ? formatBytes(m.databaseBytes) : "—"}</td>
                        <td className="px-4 py-2 text-right tabular-nums">
                          {m.photoCount != null ? `${m.photoCount}枚` : "—"}
                          {m.photoArchiveBytes != null && <span className="block text-ink-muted">{formatBytes(m.photoArchiveBytes)}</span>}
                        </td>
                        <td className="px-4 py-2">
                          <span className="tabular-nums">{m.backupSetId}</span>
                          {m.message && <span className="block text-danger">{m.message}</span>}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </section>
        </>
      )}
    </div>
  );
}
