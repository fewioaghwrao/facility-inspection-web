"use client";

import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { equipmentApi, locationApi } from "@/lib/api/endpoints";
import type { Equipment, EquipmentStatus, EquipmentType } from "@/lib/api/types";
import { equipmentTypeMeta } from "@/lib/equipment";
import { formatDateJa } from "@/lib/format";
import { equipmentStatuses, equipmentStatusLabels, equipmentTypes } from "@/lib/labels";
import { Field, fieldError, FormDialog, nullIfBlank } from "@/components/FormDialog";
import { Pagination } from "@/components/Pagination";
import { EmptyState, ErrorState, LoadingState } from "@/components/StateViews";
import { useSiteOptions } from "../useSiteOptions";

const statusTone: Record<EquipmentStatus, string> = {
  InService: "status-approved",
  UnderMaintenance: "status-in-progress",
  Suspended: "status-not-started",
  Retired: "status-not-started",
};

/** 設備台帳（ADM-208 / WEB-ADM-009） */
export function EquipmentsTab() {
  const queryClient = useQueryClient();
  const sites = useSiteOptions(true);
  const [filter, setFilter] = useState<{ siteId: string; type: EquipmentType | ""; status: EquipmentStatus | ""; q: string }>({
    siteId: "",
    type: "",
    status: "",
    q: "",
  });
  const [page, setPage] = useState(1);
  const [editing, setEditing] = useState<Equipment | "new" | null>(null);
  const [message, setMessage] = useState<string | null>(null);
  const query = {
    factorySiteId: filter.siteId || undefined,
    equipmentType: filter.type || undefined,
    status: filter.status || undefined,
    q: filter.q || undefined,
    page,
    pageSize: 20,
    sort: "location",
  };
  const { data, error, isPending, isFetching, refetch } = useQuery({
    queryKey: ["masters", "equipments", query],
    queryFn: () => equipmentApi.search(query),
    placeholderData: keepPreviousData,
  });
  const update = (patch: Partial<typeof filter>) => {
    setFilter((f) => ({ ...f, ...patch }));
    setPage(1);
  };

  return (
    <div className="space-y-4">
      <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-[repeat(4,minmax(0,1fr))_auto] lg:items-end">
        <div>
          <label htmlFor="eq-site" className="label">
            工場
          </label>
          <select id="eq-site" className="field" value={filter.siteId} onChange={(e) => update({ siteId: e.target.value })}>
            <option value="">すべて</option>
            {sites.data?.items.map((s) => (
              <option key={s.id} value={s.id}>
                {s.name}
              </option>
            ))}
          </select>
        </div>
        <div>
          <label htmlFor="eq-type" className="label">
            設備種別
          </label>
          <select id="eq-type" className="field" value={filter.type} onChange={(e) => update({ type: e.target.value as EquipmentType | "" })}>
            <option value="">すべて</option>
            {equipmentTypes.map((t) => (
              <option key={t} value={t}>
                {equipmentTypeMeta[t].label}
              </option>
            ))}
          </select>
        </div>
        <div>
          <label htmlFor="eq-status" className="label">
            状態
          </label>
          <select id="eq-status" className="field" value={filter.status} onChange={(e) => update({ status: e.target.value as EquipmentStatus | "" })}>
            <option value="">すべて</option>
            {equipmentStatuses.map((s) => (
              <option key={s} value={s}>
                {equipmentStatusLabels[s]}
              </option>
            ))}
          </select>
        </div>
        <div>
          <label htmlFor="eq-q" className="label">
            設備コード・名称
          </label>
          <input id="eq-q" className="field" value={filter.q} onChange={(e) => update({ q: e.target.value })} />
        </div>
        <button type="button" className="btn btn-primary" onClick={() => setEditing("new")}>
          設備を追加
        </button>
      </div>
      {message && (
        <p role="status" className="text-sm font-bold">
          {message}
        </p>
      )}
      {isPending ? (
        <LoadingState />
      ) : error ? (
        <ErrorState error={error} onRetry={() => refetch()} />
      ) : data.items.length === 0 ? (
        <div className="panel">
          <EmptyState title="条件に合う設備はありません" />
        </div>
      ) : (
        <>
          <ul className="space-y-2" aria-busy={isFetching}>
            {data.items.map((e) => (
              <li key={e.id} className="tag" style={{ ["--band" as string]: equipmentTypeMeta[e.equipmentType].band }}>
                <div className="tag-band" aria-hidden />
                <div className="flex flex-wrap items-center gap-x-4 gap-y-2 px-4 py-3">
                  <div className="min-w-0 flex-1">
                    <p>
                      <span className="font-bold tabular-nums">{e.equipmentCode}</span> {e.name}
                      <span className="ml-2 text-sm text-ink-muted">{equipmentTypeMeta[e.equipmentType].label}</span>
                    </p>
                    <p className="text-sm text-ink-muted">
                      {e.factorySiteName} {e.locationName}
                      {e.manufacturer && `・${e.manufacturer}`}
                      {e.modelNumber && ` ${e.modelNumber}`}
                      {e.installedOn && `・設置 ${e.installedOn.slice(0, 4)}年${formatDateJa(e.installedOn, false)}`}
                    </p>
                  </div>
                  <span className={`chip ${statusTone[e.status]}`}>{equipmentStatusLabels[e.status]}</span>
                  <button type="button" className="btn" onClick={() => setEditing(e)}>
                    編集
                  </button>
                </div>
              </li>
            ))}
          </ul>
          <Pagination page={data.page} pageSize={data.pageSize} totalCount={data.totalCount} onChange={setPage} disabled={isFetching} />
        </>
      )}
      {editing && (
        <EquipmentDialog
          equipment={editing === "new" ? null : editing}
          onClose={() => setEditing(null)}
          onSaved={async (e) => {
            setEditing(null);
            setMessage(`${e.equipmentCode} ${e.name}を保存しました。`);
            await Promise.all([queryClient.invalidateQueries({ queryKey: ["masters"] }), queryClient.invalidateQueries({ queryKey: ["options"] })]);
          }}
        />
      )}
    </div>
  );
}

function EquipmentDialog({ equipment, onClose, onSaved }: { equipment: Equipment | null; onClose: () => void; onSaved: (e: Equipment) => void }) {
  const locations = useQuery({
    queryKey: ["options", "locations", "active"],
    queryFn: () => locationApi.search({ pageSize: 100, sort: "code" }),
  });
  const [form, setForm] = useState({
    locationId: equipment?.locationId ?? "",
    equipmentCode: equipment?.equipmentCode ?? "",
    name: equipment?.name ?? "",
    equipmentType: (equipment?.equipmentType ?? "") as EquipmentType | "",
    manufacturer: equipment?.manufacturer ?? "",
    modelNumber: equipment?.modelNumber ?? "",
    serialNumber: equipment?.serialNumber ?? "",
    installedOn: equipment?.installedOn ?? "",
    notes: equipment?.notes ?? "",
    status: equipment?.status ?? ("InService" as EquipmentStatus),
  });
  const set = <K extends keyof typeof form>(k: K, v: (typeof form)[K]) => setForm((f) => ({ ...f, [k]: v }));
  const common = () => ({
    locationId: form.locationId,
    name: form.name,
    manufacturer: nullIfBlank(form.manufacturer),
    modelNumber: nullIfBlank(form.modelNumber),
    serialNumber: nullIfBlank(form.serialNumber),
    installedOn: form.installedOn || null,
    notes: nullIfBlank(form.notes),
  });
  const save = useMutation({
    mutationFn: () =>
      equipment
        ? equipmentApi.update(equipment.id, { ...common(), status: form.status })
        : equipmentApi.create({ ...common(), equipmentCode: form.equipmentCode, equipmentType: form.equipmentType as EquipmentType }),
    onSuccess: onSaved,
  });
  const err = save.error;
  const retired = equipment?.status === "Retired";

  return (
    <FormDialog open wide title={equipment ? "設備を編集" : "設備を追加"} submitLabel="保存" busy={save.isPending} error={err} onSubmit={() => save.mutate()} onClose={onClose}>
      <div className="grid gap-4 sm:grid-cols-2">
        <Field id="eq-f-code" label="設備コード" required hint={equipment ? "コードは変更できません。" : "銘板のコード（30文字まで、大文字で保存）。"} error={fieldError(err, "equipmentCode")}>
          <input id="eq-f-code" className="field" value={form.equipmentCode} onChange={(e) => set("equipmentCode", e.target.value)} readOnly={Boolean(equipment)} maxLength={30} />
        </Field>
        <Field id="eq-f-type" label="設備種別" required hint={equipment ? "種別は変更できません（点検票の適合のため）。" : undefined} error={fieldError(err, "equipmentType")}>
          <select id="eq-f-type" className="field" value={form.equipmentType} onChange={(e) => set("equipmentType", e.target.value as EquipmentType)} disabled={Boolean(equipment)}>
            <option value="">選択してください</option>
            {equipmentTypes.map((t) => (
              <option key={t} value={t}>
                {equipmentTypeMeta[t].label}
              </option>
            ))}
          </select>
        </Field>
        <Field id="eq-f-name" label="設備名" required error={fieldError(err, "name")}>
          <input id="eq-f-name" className="field" value={form.name} onChange={(e) => set("name", e.target.value)} maxLength={100} />
        </Field>
        <Field id="eq-f-loc" label="設置場所" required hint="有効な設置場所だけを表示しています。" error={fieldError(err, "locationId")}>
          <select id="eq-f-loc" className="field" value={form.locationId} onChange={(e) => set("locationId", e.target.value)}>
            <option value="">選択してください</option>
            {locations.data?.items.map((l) => (
              <option key={l.id} value={l.id}>
                {l.factorySiteName} {l.name}（{l.code}）
              </option>
            ))}
            {equipment && !locations.data?.items.some((l) => l.id === equipment.locationId) && (
              <option value={equipment.locationId}>
                {equipment.factorySiteName} {equipment.locationName}（無効）
              </option>
            )}
          </select>
        </Field>
        <Field id="eq-f-maker" label="メーカー">
          <input id="eq-f-maker" className="field" value={form.manufacturer} onChange={(e) => set("manufacturer", e.target.value)} maxLength={100} />
        </Field>
        <Field id="eq-f-model" label="型式">
          <input id="eq-f-model" className="field" value={form.modelNumber} onChange={(e) => set("modelNumber", e.target.value)} maxLength={100} />
        </Field>
        <Field id="eq-f-serial" label="製造番号">
          <input id="eq-f-serial" className="field" value={form.serialNumber} onChange={(e) => set("serialNumber", e.target.value)} maxLength={100} />
        </Field>
        <Field id="eq-f-installed" label="設置日">
          <input id="eq-f-installed" type="date" className="field" value={form.installedOn} onChange={(e) => set("installedOn", e.target.value)} />
        </Field>
        {equipment && (
          <Field
            id="eq-f-status"
            label="状態"
            required
            hint={retired ? "廃止した設備は状態を戻せません。" : "稼働中以外の設備には新しい予定を登録できません。廃止は元に戻せません。"}
            error={fieldError(err, "status")}
          >
            <select id="eq-f-status" className="field" value={form.status} onChange={(e) => set("status", e.target.value as EquipmentStatus)} disabled={retired}>
              {equipmentStatuses.map((s) => (
                <option key={s} value={s}>
                  {equipmentStatusLabels[s]}
                </option>
              ))}
            </select>
          </Field>
        )}
      </div>
      <Field id="eq-f-notes" label="備考">
        <textarea id="eq-f-notes" className="field min-h-20" value={form.notes} onChange={(e) => set("notes", e.target.value)} maxLength={1000} />
      </Field>
    </FormDialog>
  );
}
