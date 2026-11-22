"use client";

import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { siteApi } from "@/lib/api/endpoints";
import { errorMessage } from "@/lib/api/errors";
import type { FactorySite } from "@/lib/api/types";
import { Field, fieldError, FormDialog, nullIfBlank } from "@/components/FormDialog";
import { Pagination } from "@/components/Pagination";
import { EmptyState, ErrorState, LoadingState } from "@/components/StateViews";
import { ActiveBadge } from "./ActiveBadge";

/** 工場（WEB-ADM-009） */
export function SitesTab() {
  const queryClient = useQueryClient();
  const [q, setQ] = useState("");
  const [includeInactive, setIncludeInactive] = useState(true);
  const [page, setPage] = useState(1);
  const [editing, setEditing] = useState<FactorySite | "new" | null>(null);
  const [message, setMessage] = useState<string | null>(null);
  const query = { q: q || undefined, includeInactive, page, pageSize: 20 };
  const { data, error, isPending, isFetching, refetch } = useQuery({
    queryKey: ["masters", "sites", query],
    queryFn: () => siteApi.search(query),
    placeholderData: keepPreviousData,
  });
  const toggle = useMutation({
    mutationFn: (s: FactorySite) => siteApi.setActive(s.id, !s.isActive),
    onSuccess: async (s) => {
      setMessage(`${s.name}を${s.isActive ? "有効" : "無効"}にしました。`);
      await invalidate();
    },
    onError: (e) => setMessage(errorMessage(e)),
  });
  const invalidate = () =>
    Promise.all([queryClient.invalidateQueries({ queryKey: ["masters"] }), queryClient.invalidateQueries({ queryKey: ["options"] })]);

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-end gap-3">
        <div className="w-full sm:w-64">
          <label htmlFor="site-q" className="label">
            コード・名称
          </label>
          <input id="site-q" className="field" value={q} onChange={(e) => (setQ(e.target.value), setPage(1))} />
        </div>
        <label className="flex min-h-11 items-center gap-2 text-sm">
          <input type="checkbox" className="h-5 w-5" checked={includeInactive} onChange={(e) => (setIncludeInactive(e.target.checked), setPage(1))} />
          無効も表示
        </label>
        <button type="button" className="btn btn-primary ml-auto" onClick={() => setEditing("new")}>
          工場を追加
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
          <EmptyState title="工場が登録されていません" />
        </div>
      ) : (
        <>
          <ul className="panel divide-y divide-line" aria-busy={isFetching}>
            {data.items.map((s) => (
              <li key={s.id} className="flex flex-wrap items-center gap-x-4 gap-y-2 px-4 py-3">
                <div className="min-w-0 flex-1">
                  <p>
                    <span className="font-bold tabular-nums">{s.code}</span> {s.name}
                  </p>
                  {s.description && <p className="text-sm text-ink-muted">{s.description}</p>}
                </div>
                <ActiveBadge active={s.isActive} />
                <div className="flex gap-2">
                  <button type="button" className="btn" onClick={() => setEditing(s)}>
                    編集
                  </button>
                  <button type="button" className="btn" onClick={() => toggle.mutate(s)} disabled={toggle.isPending}>
                    {s.isActive ? "無効にする" : "有効にする"}
                  </button>
                </div>
              </li>
            ))}
          </ul>
          <Pagination page={data.page} pageSize={data.pageSize} totalCount={data.totalCount} onChange={setPage} disabled={isFetching} />
        </>
      )}
      {editing && (
        <SiteDialog
          site={editing === "new" ? null : editing}
          onClose={() => setEditing(null)}
          onSaved={async (s) => {
            setEditing(null);
            setMessage(`${s.name}を保存しました。`);
            await invalidate();
          }}
        />
      )}
    </div>
  );
}

function SiteDialog({ site, onClose, onSaved }: { site: FactorySite | null; onClose: () => void; onSaved: (s: FactorySite) => void }) {
  const [code, setCode] = useState(site?.code ?? "");
  const [name, setName] = useState(site?.name ?? "");
  const [description, setDescription] = useState(site?.description ?? "");
  const save = useMutation({
    mutationFn: () =>
      site
        ? siteApi.update(site.id, { name, description: nullIfBlank(description) })
        : siteApi.create({ code, name, description: nullIfBlank(description) }),
    onSuccess: onSaved,
  });
  return (
    <FormDialog open title={site ? "工場を編集" : "工場を追加"} submitLabel="保存" busy={save.isPending} error={save.error} onSubmit={() => save.mutate()} onClose={onClose}>
      <Field id="site-code" label="工場コード" required hint={site ? "コードは変更できません。" : "英数字・記号。保存時に大文字になります（20文字まで）。"} error={fieldError(save.error, "code")}>
        <input id="site-code" className="field" value={code} onChange={(e) => setCode(e.target.value)} readOnly={Boolean(site)} maxLength={20} />
      </Field>
      <Field id="site-name" label="工場名" required error={fieldError(save.error, "name")}>
        <input id="site-name" className="field" value={name} onChange={(e) => setName(e.target.value)} maxLength={100} />
      </Field>
      <Field id="site-desc" label="説明" error={fieldError(save.error, "description")}>
        <textarea id="site-desc" className="field min-h-20" value={description} onChange={(e) => setDescription(e.target.value)} maxLength={500} />
      </Field>
    </FormDialog>
  );
}
