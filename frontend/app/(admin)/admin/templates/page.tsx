"use client";

import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { useState } from "react";
import { templateApi } from "@/lib/api/endpoints";
import type { EquipmentType } from "@/lib/api/types";
import { equipmentTypeMeta } from "@/lib/equipment";
import { formatDateTimeJa } from "@/lib/format";
import { equipmentTypes } from "@/lib/labels";
import { Field, fieldError, FormDialog } from "@/components/FormDialog";
import { PageHeader } from "@/components/PageHeader";
import { Pagination } from "@/components/Pagination";
import { EmptyState, ErrorState, LoadingState } from "@/components/StateViews";
import { TemplateStateBadge } from "@/features/admin/masters/TemplateStateBadge";

/** 点検票テンプレート管理（ADM-209 / WEB-ADM-010） */
export default function TemplatesPage() {
  const [type, setType] = useState<EquipmentType | "">("");
  const [q, setQ] = useState("");
  const [latestOnly, setLatestOnly] = useState(true);
  const [page, setPage] = useState(1);
  const [creating, setCreating] = useState(false);
  const query = { equipmentType: type || undefined, q: q || undefined, latestOnly, page, pageSize: 20 };
  const { data, error, isPending, isFetching, refetch } = useQuery({
    queryKey: ["masters", "templates", query],
    queryFn: () => templateApi.search(query),
    placeholderData: keepPreviousData,
  });

  return (
    <div className="space-y-5">
      <PageHeader
        title="点検票"
        description="点検項目と判定基準を版で管理します。公開した版は変更できないため、変更するときは新しい版を作ります。"
        actions={
          <button type="button" className="btn btn-primary" onClick={() => setCreating(true)}>
            点検票を作成
          </button>
        }
      />
      <div className="flex flex-wrap items-end gap-3">
        <div className="w-full sm:w-56">
          <label htmlFor="tpl-type" className="label">
            設備種別
          </label>
          <select id="tpl-type" className="field" value={type} onChange={(e) => (setType(e.target.value as EquipmentType | ""), setPage(1))}>
            <option value="">すべて</option>
            {equipmentTypes.map((t) => (
              <option key={t} value={t}>
                {equipmentTypeMeta[t].label}
              </option>
            ))}
          </select>
        </div>
        <div className="w-full sm:w-64">
          <label htmlFor="tpl-q" className="label">
            コード・名称
          </label>
          <input id="tpl-q" className="field" value={q} onChange={(e) => (setQ(e.target.value), setPage(1))} />
        </div>
        <label className="flex min-h-11 items-center gap-2 text-sm">
          <input type="checkbox" className="h-5 w-5" checked={latestOnly} onChange={(e) => (setLatestOnly(e.target.checked), setPage(1))} />
          各点検票の最新版だけ表示
        </label>
      </div>
      {isPending ? (
        <LoadingState />
      ) : error ? (
        <ErrorState error={error} onRetry={() => refetch()} />
      ) : data.items.length === 0 ? (
        <div className="panel">
          <EmptyState title="点検票がありません">「点検票を作成」から登録できます。</EmptyState>
        </div>
      ) : (
        <>
          <ul className="space-y-2" aria-busy={isFetching}>
            {data.items.map((t) => (
              <li key={t.id}>
                <Link href={`/admin/templates/${t.id}`} className="tag hover:bg-steel" style={{ ["--band" as string]: equipmentTypeMeta[t.equipmentType].band }}>
                  <div className="tag-band" aria-hidden />
                  <div className="flex flex-wrap items-center gap-x-4 gap-y-2 px-4 py-3">
                    <div className="min-w-0 flex-1">
                      <p>
                        <span className="font-bold">{t.name}</span>
                        <span className="ml-2 tabular-nums">第{t.version}版</span>
                      </p>
                      <p className="text-sm text-ink-muted">
                        {t.templateCode}・{equipmentTypeMeta[t.equipmentType].label}・{t.itemCount}項目
                        {t.publishedAtUtc && `・公開 ${formatDateTimeJa(t.publishedAtUtc)}`}
                      </p>
                    </div>
                    <TemplateStateBadge t={t} />
                  </div>
                </Link>
              </li>
            ))}
          </ul>
          <Pagination page={data.page} pageSize={data.pageSize} totalCount={data.totalCount} onChange={setPage} disabled={isFetching} />
        </>
      )}
      {creating && <CreateTemplateDialog onClose={() => setCreating(false)} />}
    </div>
  );
}

function CreateTemplateDialog({ onClose }: { onClose: () => void }) {
  const router = useRouter();
  const queryClient = useQueryClient();
  const [form, setForm] = useState({ templateCode: "", name: "", equipmentType: "" as EquipmentType | "" });
  const create = useMutation({
    mutationFn: () => templateApi.create({ templateCode: form.templateCode, name: form.name, equipmentType: form.equipmentType as EquipmentType, items: [] }),
    onSuccess: async (t) => {
      await queryClient.invalidateQueries({ queryKey: ["masters"] });
      router.push(`/admin/templates/${t.id}`);
    },
  });
  return (
    <FormDialog open title="点検票を作成" submitLabel="作成して項目を入力" busy={create.isPending} error={create.error} onSubmit={() => create.mutate()} onClose={onClose}>
      <p className="text-sm text-ink-muted">第1版の下書きを作ります。項目は次の画面で入力し、公開すると予定に使えるようになります。</p>
      <Field id="tpl-c-code" label="点検票コード" required hint="例：AIR-COMPRESSOR-WEEKLY（50文字まで、大文字で保存。版が変わっても同じコード）" error={fieldError(create.error, "templateCode")}>
        <input id="tpl-c-code" className="field" value={form.templateCode} onChange={(e) => setForm({ ...form, templateCode: e.target.value })} maxLength={50} />
      </Field>
      <Field id="tpl-c-name" label="点検票名" required error={fieldError(create.error, "name")}>
        <input id="tpl-c-name" className="field" value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} maxLength={100} />
      </Field>
      <Field id="tpl-c-type" label="設備種別" required hint="この種別の設備の予定にだけ使えます。" error={fieldError(create.error, "equipmentType")}>
        <select id="tpl-c-type" className="field" value={form.equipmentType} onChange={(e) => setForm({ ...form, equipmentType: e.target.value as EquipmentType })}>
          <option value="">選択してください</option>
          {equipmentTypes.map((t) => (
            <option key={t} value={t}>
              {equipmentTypeMeta[t].label}
            </option>
          ))}
        </select>
      </Field>
    </FormDialog>
  );
}
