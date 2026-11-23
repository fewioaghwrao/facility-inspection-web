"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useRouter } from "next/navigation";
import { useState } from "react";
import { scheduleApi } from "@/lib/api/endpoints";
import { errorMessage } from "@/lib/api/errors";
import type { DateString, Schedule } from "@/lib/api/types";
import { equipmentTypeMeta } from "@/lib/equipment";
import { formatDateJa } from "@/lib/format";
import { ConfirmDialog } from "@/components/ConfirmDialog";
import { EquipmentTitle } from "@/components/EquipmentTitle";
import { EmptyState, ErrorState, LoadingState } from "@/components/StateViews";
import { StatusBadge } from "@/components/StatusBadge";

/** 日別予定（WEB-MEM-002）。点検札の形で並べ、そのまま開始・再開できる。 */
export function DaySchedules({ date, today }: { date: DateString; today: DateString }) {
  const { data, error, isPending, refetch } = useQuery({
    queryKey: ["schedules", "day", date],
    queryFn: () => scheduleApi.search({ from: date, to: date, pageSize: 100, sort: "equipment" }),
  });

  return (
    <section aria-labelledby="day-title">
      <h2 id="day-title" className="mb-3 text-lg font-bold">
        {date === today ? "今日" : formatDateJa(date)}の点検
        {data && <span className="ml-2 text-base font-normal text-ink-muted">{data.totalCount}件</span>}
      </h2>
      {isPending ? (
        <LoadingState />
      ) : error ? (
        <ErrorState error={error} onRetry={() => refetch()} />
      ) : data.items.length === 0 ? (
        <div className="panel">
          <EmptyState title={`${formatDateJa(date)}に割り当てられた点検はありません`}>カレンダーで別の日を選んでください。</EmptyState>
        </div>
      ) : (
        <ul className="grid gap-3 md:grid-cols-2">
          {data.items.map((s) => (
            <li key={s.id}>
              <ScheduleTag schedule={s} />
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}

function ScheduleTag({ schedule: s }: { schedule: Schedule }) {
  const router = useRouter();
  const queryClient = useQueryClient();
  const [message, setMessage] = useState<string | null>(null);
  const [confirmStart, setConfirmStart] = useState(false);

  const start = useMutation({
    mutationFn: () => scheduleApi.start(s.id, s.inspectionRevision),
    onSuccess: (detail) => {
      setConfirmStart(false);
      queryClient.setQueryData(["inspection", detail.id], detail);
      void queryClient.invalidateQueries({ queryKey: ["schedules"] });
      router.push(`/member/inspections/${detail.id}`);
    },
    onError: (e) => {
      setConfirmStart(false);
      setMessage(errorMessage(e));
      void queryClient.invalidateQueries({ queryKey: ["schedules"] });
    },
  });

  const open = () => {
    setMessage(null);
    // 実施中・完了済みはそのまま開く。未実施・差戻しは開始（再開）してから開く
    if (s.inspectionId && (s.inspectionStatus === "InProgress" || s.inspectionStatus === "Completed" || s.inspectionStatus === "Approved")) {
      router.push(`/member/inspections/${s.inspectionId}`);
    } else if (s.inspectionStatus === "NotStarted" || !s.inspectionId) {
      // 誤操作を防ぐため、初回の開始だけ確認する
      setConfirmStart(true);
    } else {
      start.mutate();
    }
  };

  const action =
    s.inspectionStatus === "NotStarted"
      ? { label: "点検を開始", primary: true }
      : s.inspectionStatus === "InProgress"
        ? { label: "入力を再開", primary: true }
        : s.inspectionStatus === "Returned"
          ? { label: "差戻しを修正", primary: true }
          : { label: "結果を見る", primary: false };

  return (
    <article className="tag h-full" style={{ ["--band" as string]: equipmentTypeMeta[s.equipmentType].band }}>
      <div className="tag-band" aria-hidden />
      <div className="flex flex-col gap-3 p-4">
        <span className="tag-hole" aria-hidden />
        <EquipmentTitle code={s.equipmentCode} name={s.equipmentName} type={s.equipmentType} />
        <dl className="grid grid-cols-[auto_1fr] gap-x-3 text-sm">
          <dt className="text-ink-muted">場所</dt>
          <dd>
            {s.factorySiteName} {s.locationName}
          </dd>
          <dt className="text-ink-muted">点検票</dt>
          <dd>
            {s.templateName}（第{s.templateVersion}版）
          </dd>
          {s.notes && (
            <>
              <dt className="text-ink-muted">備考</dt>
              <dd>{s.notes}</dd>
            </>
          )}
        </dl>
        <div className="mt-auto flex flex-wrap items-center gap-3">
          <StatusBadge status={s.inspectionStatus} />
          <button type="button" className={`btn ml-auto ${action.primary ? "btn-primary" : ""}`} onClick={open} disabled={start.isPending}>
            {start.isPending ? "開いています…" : action.label}
          </button>
        </div>
        {message && (
          <p role="alert" className="text-sm font-bold text-danger">
            {message}
          </p>
        )}
      </div>
      <ConfirmDialog
        open={confirmStart}
        title="点検を開始しますか？"
        confirmLabel="開始する"
        busy={start.isPending}
        onConfirm={() => start.mutate()}
        onCancel={() => setConfirmStart(false)}
      >
        <span className="block font-bold">
          {s.equipmentCode} {s.equipmentName}
        </span>
        <span className="mt-1 block">開始すると状態が「実施中」になります。何も入力していなければ、入力画面の「開始を取り消す」で元に戻せます。</span>
      </ConfirmDialog>
    </article>
  );
}
