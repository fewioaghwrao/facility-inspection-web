"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { scheduleApi } from "@/lib/api/endpoints";
import type { Schedule } from "@/lib/api/types";
import { equipmentTypeMeta } from "@/lib/equipment";
import { formatDateJa, parseDate, todayInBusinessZone } from "@/lib/format";
import { Field, FormDialog, nullIfBlank } from "@/components/FormDialog";
import { PageHeader } from "@/components/PageHeader";
import { EmptyState, ErrorState, LoadingState } from "@/components/StateViews";
import { StatusBadge } from "@/components/StatusBadge";
import { ScheduleFormDialog } from "@/features/admin/ScheduleFormDialog";
import { MonthCalendar } from "@/features/schedules/MonthCalendar";

/** 予定管理カレンダー（ADM-210 / WEB-ADM-011） */
export default function SchedulesPage() {
  const [today] = useState(() => todayInBusinessZone());
  const [selected, setSelected] = useState(today);
  const [month, setMonth] = useState(() => {
    const t = parseDate(today);
    return { y: t.y, m: t.m };
  });
  const [editing, setEditing] = useState<{ schedule: Schedule | null } | null>(null);
  const [cancelling, setCancelling] = useState<Schedule | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  return (
    <div className="space-y-5">
      <PageHeader
        title="予定管理"
        description="点検予定の作成・変更・取消を行います。変更・取消は点検の開始前だけできます。"
        actions={
          <button type="button" className="btn btn-primary" onClick={() => setEditing({ schedule: null })}>
            予定を追加
          </button>
        }
      />
      {notice && (
        <p role="status" className="rounded-[10px] border border-safe bg-safe-soft px-4 py-3 font-bold text-safe">
          {notice}
        </p>
      )}
      <div className="grid gap-6 lg:grid-cols-[22rem_minmax(0,1fr)] lg:items-start">
        <MonthCalendar month={month} onMonthChange={setMonth} selected={selected} onSelect={setSelected} today={today} />
        <DayList date={selected} today={today} onEdit={(s) => setEditing({ schedule: s })} onCancel={setCancelling} />
      </div>

      <ScheduleFormDialog
        open={editing !== null}
        schedule={editing?.schedule ?? null}
        defaultDate={selected}
        today={today}
        onClose={() => setEditing(null)}
        onSaved={(saved) => {
          setNotice(`${formatDateJa(saved.scheduledDate)}の ${saved.equipmentCode} の予定を${editing?.schedule ? "変更" : "追加"}しました。`);
          setEditing(null);
          setSelected(saved.scheduledDate);
          const t = parseDate(saved.scheduledDate);
          setMonth({ y: t.y, m: t.m });
        }}
      />
      <CancelDialog
        schedule={cancelling}
        onClose={() => setCancelling(null)}
        onDone={(s) => {
          setCancelling(null);
          setNotice(`${formatDateJa(s.scheduledDate)}の ${s.equipmentCode} の予定を取り消しました。`);
        }}
      />
    </div>
  );
}

function DayList({
  date,
  today,
  onEdit,
  onCancel,
}: {
  date: string;
  today: string;
  onEdit: (s: Schedule) => void;
  onCancel: (s: Schedule) => void;
}) {
  const [includeCancelled, setIncludeCancelled] = useState(false);
  const { data, error, isPending, refetch } = useQuery({
    queryKey: ["schedules", "admin-day", date, includeCancelled],
    queryFn: () => scheduleApi.search({ from: date, to: date, pageSize: 100, sort: "equipment", includeCancelled }),
  });

  return (
    <section aria-labelledby="admin-day-title">
      <div className="mb-3 flex flex-wrap items-center gap-3">
        <h2 id="admin-day-title" className="text-lg font-bold">
          {date === today ? "今日" : formatDateJa(date)}の予定
          {data && <span className="ml-2 text-base font-normal text-ink-muted">{data.totalCount}件</span>}
        </h2>
        <label className="ml-auto flex items-center gap-2 text-sm">
          <input type="checkbox" checked={includeCancelled} onChange={(e) => setIncludeCancelled(e.target.checked)} className="h-5 w-5" />
          取消済みも表示
        </label>
      </div>
      {isPending ? (
        <LoadingState />
      ) : error ? (
        <ErrorState error={error} onRetry={() => refetch()} />
      ) : data.items.length === 0 ? (
        <div className="panel">
          <EmptyState title="この日の予定はありません">「予定を追加」から登録できます。</EmptyState>
        </div>
      ) : (
        <ul className="space-y-2">
          {data.items.map((s) => {
            const editable = !s.isCancelled && s.inspectionStatus === "NotStarted" && s.scheduledDate >= today;
            return (
              <li key={s.id} className={`tag ${s.isCancelled ? "opacity-60" : ""}`} style={{ ["--band" as string]: equipmentTypeMeta[s.equipmentType].band }}>
                <div className="tag-band" aria-hidden />
                <div className="flex flex-wrap items-center gap-x-4 gap-y-2 px-4 py-3">
                  <div className="min-w-0 flex-1">
                    <p>
                      <span className="font-bold tabular-nums">{s.equipmentCode}</span> {s.equipmentName}
                      {s.isCancelled && <span className="ml-2 font-bold text-danger">取消済み</span>}
                    </p>
                    <p className="text-sm text-ink-muted">
                      {s.factorySiteName} {s.locationName}・{s.templateName}（第{s.templateVersion}版）・担当 {s.assignedOperatorName}
                    </p>
                    {s.notes && <p className="text-sm">備考：{s.notes}</p>}
                  </div>
                  {!s.isCancelled && <StatusBadge status={s.inspectionStatus} />}
                  {editable && (
                    <div className="flex gap-2">
                      <button type="button" className="btn" onClick={() => onEdit(s)}>
                        変更
                      </button>
                      <button type="button" className="btn btn-danger" onClick={() => onCancel(s)}>
                        取消
                      </button>
                    </div>
                  )}
                </div>
              </li>
            );
          })}
        </ul>
      )}
    </section>
  );
}

function CancelDialog({ schedule, onClose, onDone }: { schedule: Schedule | null; onClose: () => void; onDone: (s: Schedule) => void }) {
  const queryClient = useQueryClient();
  const [reason, setReason] = useState("");
  const cancel = useMutation({
    mutationFn: () => scheduleApi.cancel(schedule!.id, nullIfBlank(reason)),
    onSuccess: async (s) => {
      setReason("");
      await queryClient.invalidateQueries({ queryKey: ["schedules"] });
      void queryClient.invalidateQueries({ queryKey: ["inspections"] });
      void queryClient.invalidateQueries({ queryKey: ["dashboard"] });
      onDone(s);
    },
  });
  return (
    <FormDialog
      open={schedule !== null}
      title="予定を取り消しますか？"
      submitLabel="取り消す"
      danger
      busy={cancel.isPending}
      error={cancel.error}
      onSubmit={() => cancel.mutate()}
      onClose={() => {
        cancel.reset();
        onClose();
      }}
    >
      {schedule && (
        <p>
          {formatDateJa(schedule.scheduledDate)}・<span className="font-bold">{schedule.equipmentCode}</span> {schedule.equipmentName}（担当{" "}
          {schedule.assignedOperatorName}）。取り消した後は、同じ設備・同じ日に新しい予定を登録できます。
        </p>
      )}
      <Field id="cancel-reason" label="取消理由" hint="操作履歴に記録されます（任意）。">
        <textarea id="cancel-reason" className="field min-h-20" maxLength={1000} value={reason} onChange={(e) => setReason(e.target.value)} />
      </Field>
    </FormDialog>
  );
}
