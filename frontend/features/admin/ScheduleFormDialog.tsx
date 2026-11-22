"use client";

import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { scheduleApi, type ScheduleInput } from "@/lib/api/endpoints";
import type { DateString, Schedule } from "@/lib/api/types";
import { equipmentTypeMeta } from "@/lib/equipment";
import { Field, fieldError, FormDialog, nullIfBlank } from "@/components/FormDialog";
import { useActiveTemplateOptions, useInServiceEquipmentOptions, useInspectorOptions } from "./useSiteOptions";

/**
 * 予定の作成・変更（WEB-ADM-011）。設備は稼働中のみ、点検票は設備種別に合う有効版のみ、担当は有効な点検担当者のみを選べる。
 * 最終的な検証（当日以降・重複・状態）はサーバーが行い、エラーはダイアログ内に出す。
 */
export function ScheduleFormDialog({
  open,
  schedule,
  defaultDate,
  today,
  onClose,
  onSaved,
}: {
  open: boolean;
  /** 変更時は対象の予定、作成時は null */
  schedule: Schedule | null;
  defaultDate: DateString;
  today: DateString;
  onClose: () => void;
  onSaved: (saved: Schedule) => void;
}) {
  return open ? (
    <Inner key={schedule?.id ?? `new-${defaultDate}`} schedule={schedule} defaultDate={defaultDate} today={today} onClose={onClose} onSaved={onSaved} />
  ) : null;
}

function Inner({
  schedule,
  defaultDate,
  today,
  onClose,
  onSaved,
}: {
  schedule: Schedule | null;
  defaultDate: DateString;
  today: DateString;
  onClose: () => void;
  onSaved: (saved: Schedule) => void;
}) {
  const queryClient = useQueryClient();
  const equipments = useInServiceEquipmentOptions();
  const templates = useActiveTemplateOptions();
  const inspectors = useInspectorOptions();
  const [form, setForm] = useState({
    scheduledDate: schedule?.scheduledDate ?? (defaultDate < today ? today : defaultDate),
    equipmentId: schedule?.equipmentId ?? "",
    inspectionTemplateId: schedule?.inspectionTemplateId ?? "",
    assignedOperatorId: schedule?.assignedOperatorId ?? "",
    notes: schedule?.notes ?? "",
  });

  const equipment = equipments.data?.items.find((e) => e.id === form.equipmentId);
  const matchingTemplates = (templates.data?.items ?? []).filter((t) => !equipment || t.equipmentType === equipment.equipmentType);

  const save = useMutation({
    mutationFn: () => {
      const input: ScheduleInput = { ...form, notes: nullIfBlank(form.notes) };
      return schedule ? scheduleApi.update(schedule.id, input) : scheduleApi.create(input);
    },
    onSuccess: async (saved) => {
      await queryClient.invalidateQueries({ queryKey: ["schedules"] });
      void queryClient.invalidateQueries({ queryKey: ["inspections"] });
      void queryClient.invalidateQueries({ queryKey: ["dashboard"] });
      onSaved(saved);
    },
  });

  const set = <K extends keyof typeof form>(key: K, value: (typeof form)[K]) => setForm((f) => ({ ...f, [key]: value }));
  const err = save.error;

  return (
    <FormDialog
      open
      title={schedule ? "予定を変更" : "予定を追加"}
      submitLabel={schedule ? "変更を保存" : "予定を追加"}
      busy={save.isPending}
      error={err}
      onSubmit={() => save.mutate()}
      onClose={onClose}
    >
      <Field id="s-date" label="予定日" required error={fieldError(err, "scheduledDate")}>
        <input id="s-date" type="date" className="field" min={today} value={form.scheduledDate} onChange={(e) => set("scheduledDate", e.target.value)} />
      </Field>
      <Field id="s-equipment" label="設備" required hint="稼働中の設備だけを表示しています。" error={fieldError(err, "equipmentId")}>
        <select
          id="s-equipment"
          className="field"
          value={form.equipmentId}
          onChange={(e) => {
            const next = equipments.data?.items.find((x) => x.id === e.target.value);
            const current = templates.data?.items.find((t) => t.id === form.inspectionTemplateId);
            setForm((f) => ({
              ...f,
              equipmentId: e.target.value,
              // 設備種別が変わったら合わない点検票の選択を外す。合う有効版が1つならそれを選ぶ
              inspectionTemplateId:
                current && next && current.equipmentType === next.equipmentType
                  ? f.inspectionTemplateId
                  : (templates.data?.items.filter((t) => next && t.equipmentType === next.equipmentType) ?? []).length === 1
                    ? templates.data!.items.find((t) => next && t.equipmentType === next.equipmentType)!.id
                    : "",
            }));
          }}
        >
          <option value="">選択してください</option>
          {equipments.data?.items.map((e) => (
            <option key={e.id} value={e.id}>
              {e.equipmentCode} {e.name}（{e.factorySiteName} {e.locationName}）
            </option>
          ))}
          {schedule && !equipments.data?.items.some((e) => e.id === schedule.equipmentId) && (
            <option value={schedule.equipmentId}>
              {schedule.equipmentCode} {schedule.equipmentName}（稼働中ではありません）
            </option>
          )}
        </select>
      </Field>
      <Field
        id="s-template"
        label="点検票"
        required
        hint={equipment ? `${equipmentTypeMeta[equipment.equipmentType].label}の有効な点検票` : "先に設備を選んでください。"}
        error={fieldError(err, "inspectionTemplateId")}
      >
        <select
          id="s-template"
          className="field"
          value={form.inspectionTemplateId}
          onChange={(e) => set("inspectionTemplateId", e.target.value)}
          disabled={!form.equipmentId}
        >
          <option value="">選択してください</option>
          {matchingTemplates.map((t) => (
            <option key={t.id} value={t.id}>
              {t.name}（{t.templateCode} 第{t.version}版）
            </option>
          ))}
        </select>
        {equipment && matchingTemplates.length === 0 && (
          <p className="mt-1 text-sm font-bold text-danger">この設備種別の有効な点検票がありません。「点検票」で公開・有効化してください。</p>
        )}
      </Field>
      <Field id="s-assignee" label="担当者" required error={fieldError(err, "assignedOperatorId")}>
        <select id="s-assignee" className="field" value={form.assignedOperatorId} onChange={(e) => set("assignedOperatorId", e.target.value)}>
          <option value="">選択してください</option>
          {inspectors.data?.items.map((o) => (
            <option key={o.id} value={o.id}>
              {o.displayName}（{o.loginId}）
            </option>
          ))}
        </select>
      </Field>
      <Field id="s-notes" label="備考" error={fieldError(err, "notes")}>
        <textarea id="s-notes" className="field min-h-20" maxLength={500} value={form.notes} onChange={(e) => set("notes", e.target.value)} />
      </Field>
    </FormDialog>
  );
}
