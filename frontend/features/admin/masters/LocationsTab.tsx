"use client";

import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { locationApi } from "@/lib/api/endpoints";
import { errorMessage } from "@/lib/api/errors";
import type { Location } from "@/lib/api/types";
import { Field, fieldError, FormDialog, nullIfBlank } from "@/components/FormDialog";
import { Pagination } from "@/components/Pagination";
import { EmptyState, ErrorState, LoadingState } from "@/components/StateViews";
import { useSiteOptions } from "../useSiteOptions";
import { ActiveBadge } from "./ActiveBadge";

/** 設置場所（WEB-ADM-009） */
export function LocationsTab() {
  const queryClient = useQueryClient();
  const sites = useSiteOptions(true);
  const [siteId, setSiteId] = useState("");
  const [q, setQ] = useState("");
  const [includeInactive, setIncludeInactive] = useState(true);
  const [page, setPage] = useState(1);
  const [editing, setEditing] = useState<Location | "new" | null>(null);
  const [message, setMessage] = useState<string | null>(null);
  const query = { factorySiteId: siteId || undefined, q: q || undefined, includeInactive, page, pageSize: 20 };
  const { data, error, isPending, isFetching, refetch } = useQuery({
    queryKey: ["masters", "locations", query],
    queryFn: () => locationApi.search(query),
    placeholderData: keepPreviousData,
  });
  const invalidate = () =>
    Promise.all([queryClient.invalidateQueries({ queryKey: ["masters"] }), queryClient.invalidateQueries({ queryKey: ["options"] })]);
  const toggle = useMutation({
    mutationFn: (l: Location) => locationApi.setActive(l.id, !l.isActive),
    onSuccess: async (l) => {
      setMessage(`${l.name}を${l.isActive ? "有効" : "無効"}にしました。`);
      await invalidate();
    },
    onError: (e) => setMessage(errorMessage(e)),
  });

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-end gap-3">
        <div className="w-full sm:w-56">
          <label htmlFor="loc-site" className="label">
            工場
          </label>
          <select id="loc-site" className="field" value={siteId} onChange={(e) => (setSiteId(e.target.value), setPage(1))}>
            <option value="">すべて</option>
            {sites.data?.items.map((s) => (
              <option key={s.id} value={s.id}>
                {s.name}
              </option>
            ))}
          </select>
        </div>
        <div className="w-full sm:w-56">
          <label htmlFor="loc-q" className="label">
            コード・名称
          </label>
          <input id="loc-q" className="field" value={q} onChange={(e) => (setQ(e.target.value), setPage(1))} />
        </div>
        <label className="flex min-h-11 items-center gap-2 text-sm">
          <input type="checkbox" className="h-5 w-5" checked={includeInactive} onChange={(e) => (setIncludeInactive(e.target.checked), setPage(1))} />
          無効も表示
        </label>
        <button type="button" className="btn btn-primary ml-auto" onClick={() => setEditing("new")}>
          設置場所を追加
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
          <EmptyState title="設置場所が登録されていません" />
        </div>
      ) : (
        <>
          <ul className="panel divide-y divide-line" aria-busy={isFetching}>
            {data.items.map((l) => (
              <li key={l.id} className="flex flex-wrap items-center gap-x-4 gap-y-2 px-4 py-3">
                <div className="min-w-0 flex-1">
                  <p>
                    <span className="font-bold tabular-nums">{l.code}</span> {l.name}
                    {l.floor && <span className="ml-2 text-sm text-ink-muted">{l.floor}</span>}
                  </p>
                  <p className="text-sm text-ink-muted">
                    {l.factorySiteName}（{l.factorySiteCode}）{l.description && `・${l.description}`}
                  </p>
                </div>
                <ActiveBadge active={l.isActive} />
                <div className="flex gap-2">
                  <button type="button" className="btn" onClick={() => setEditing(l)}>
                    編集
                  </button>
                  <button type="button" className="btn" onClick={() => toggle.mutate(l)} disabled={toggle.isPending}>
                    {l.isActive ? "無効にする" : "有効にする"}
                  </button>
                </div>
              </li>
            ))}
          </ul>
          <Pagination page={data.page} pageSize={data.pageSize} totalCount={data.totalCount} onChange={setPage} disabled={isFetching} />
        </>
      )}
      {editing && (
        <LocationDialog
          location={editing === "new" ? null : editing}
          defaultSiteId={siteId}
          onClose={() => setEditing(null)}
          onSaved={async (l) => {
            setEditing(null);
            setMessage(`${l.name}を保存しました。`);
            await invalidate();
          }}
        />
      )}
    </div>
  );
}

function LocationDialog({
  location,
  defaultSiteId,
  onClose,
  onSaved,
}: {
  location: Location | null;
  defaultSiteId: string;
  onClose: () => void;
  onSaved: (l: Location) => void;
}) {
  const sites = useSiteOptions(false);
  const [form, setForm] = useState({
    factorySiteId: location?.factorySiteId ?? defaultSiteId,
    code: location?.code ?? "",
    name: location?.name ?? "",
    floor: location?.floor ?? "",
    description: location?.description ?? "",
  });
  const set = (k: keyof typeof form, v: string) => setForm((f) => ({ ...f, [k]: v }));
  const save = useMutation({
    mutationFn: () =>
      location
        ? locationApi.update(location.id, { name: form.name, floor: nullIfBlank(form.floor), description: nullIfBlank(form.description) })
        : locationApi.create({ ...form, floor: nullIfBlank(form.floor), description: nullIfBlank(form.description) }),
    onSuccess: onSaved,
  });
  return (
    <FormDialog open title={location ? "設置場所を編集" : "設置場所を追加"} submitLabel="保存" busy={save.isPending} error={save.error} onSubmit={() => save.mutate()} onClose={onClose}>
      <Field id="loc-f-site" label="工場" required hint={location ? "所属する工場は変更できません。" : "有効な工場だけを表示しています。"} error={fieldError(save.error, "factorySiteId")}>
        {location ? (
          <input id="loc-f-site" className="field" value={`${location.factorySiteName}（${location.factorySiteCode}）`} readOnly />
        ) : (
          <select id="loc-f-site" className="field" value={form.factorySiteId} onChange={(e) => set("factorySiteId", e.target.value)}>
            <option value="">選択してください</option>
            {sites.data?.items.map((s) => (
              <option key={s.id} value={s.id}>
                {s.name}（{s.code}）
              </option>
            ))}
          </select>
        )}
      </Field>
      <Field id="loc-f-code" label="場所コード" required hint={location ? "コードは変更できません。" : "工場内で重複しないコード（30文字まで）。"} error={fieldError(save.error, "code")}>
        <input id="loc-f-code" className="field" value={form.code} onChange={(e) => set("code", e.target.value)} readOnly={Boolean(location)} maxLength={30} />
      </Field>
      <Field id="loc-f-name" label="場所名" required error={fieldError(save.error, "name")}>
        <input id="loc-f-name" className="field" value={form.name} onChange={(e) => set("name", e.target.value)} maxLength={100} />
      </Field>
      <Field id="loc-f-floor" label="階" error={fieldError(save.error, "floor")}>
        <input id="loc-f-floor" className="field" value={form.floor} onChange={(e) => set("floor", e.target.value)} maxLength={20} />
      </Field>
      <Field id="loc-f-desc" label="説明" error={fieldError(save.error, "description")}>
        <textarea id="loc-f-desc" className="field min-h-20" value={form.description} onChange={(e) => set("description", e.target.value)} maxLength={500} />
      </Field>
    </FormDialog>
  );
}
