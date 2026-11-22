"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { useId, useState } from "react";
import { templateApi } from "@/lib/api/endpoints";
import { errorMessage } from "@/lib/api/errors";
import type { InputType, TemplateDetail, TemplateItemInput } from "@/lib/api/types";
import { equipmentTypeMeta } from "@/lib/equipment";
import { formatDateTimeJa, formatNumber } from "@/lib/format";
import { parseNumericInput } from "@/lib/judge";
import { inputTypeLabels, inputTypes } from "@/lib/labels";
import { ConfirmDialog } from "@/components/ConfirmDialog";
import { GuardedLink } from "@/components/GuardedLink";
import { useDirtyFlag } from "@/components/NavigationGuard";
import { ErrorState, LoadingState } from "@/components/StateViews";
import { TemplateStateBadge } from "./TemplateStateBadge";

interface Row {
  key: string;
  itemName: string;
  inputType: InputType;
  unit: string;
  min: string;
  max: string;
  isRequired: boolean;
  isActive: boolean;
  description: string;
}

const toRows = (t: TemplateDetail): Row[] =>
  t.items.map((i) => ({
    key: i.id,
    itemName: i.itemName,
    inputType: i.inputType,
    unit: i.unit ?? "",
    min: i.minimumValue === null ? "" : String(i.minimumValue),
    max: i.maximumValue === null ? "" : String(i.maximumValue),
    isRequired: i.isRequired,
    isActive: i.isActive,
    description: i.description ?? "",
  }));

/** 点検票の編集（下書き）と、公開済み版の閲覧・新版作成・有効切替（WEB-ADM-010 / 詳細設計書 6.8） */
type Notice = { kind: "info" | "error"; text: string } | null;

export function TemplateEditor({ templateId }: { templateId: string }) {
  const { data, error, isPending, refetch } = useQuery({ queryKey: ["template", templateId], queryFn: () => templateApi.get(templateId) });
  // 保存後は最新の内容で編集欄を作り直すため、結果の通知は親で持つ
  const [notice, setNotice] = useState<Notice>(null);
  if (isPending) return <LoadingState />;
  if (error) return <ErrorState error={error} onRetry={() => refetch()} />;
  return <Loaded key={`${data.id}:${data.updatedAtUtc ?? data.createdAtUtc}`} template={data} notice={notice} setNotice={setNotice} />;
}

function Loaded({ template: t, notice, setNotice }: { template: TemplateDetail; notice: Notice; setNotice: (n: Notice) => void }) {
  const router = useRouter();
  const queryClient = useQueryClient();
  const [name, setName] = useState(t.name);
  const [rows, setRows] = useState<Row[]>(() => toRows(t));
  const [rowErrors, setRowErrors] = useState<Record<string, string>>({});
  const [confirm, setConfirm] = useState<"publish" | "delete" | "deactivate" | null>(null);
  const [activateOnPublish, setActivateOnPublish] = useState(true);
  const draft = !t.isPublished;
  const dirty = draft && (name !== t.name || JSON.stringify(rows) !== JSON.stringify(toRows(t)));
  useDirtyFlag(`template:${t.id}`, dirty);

  const versions = useQuery({
    queryKey: ["masters", "templates", "versions", t.templateCode],
    queryFn: () => templateApi.search({ templateCode: t.templateCode, pageSize: 50, sort: "code" }),
  });

  const refresh = async (text: string) => {
    setNotice({ kind: "info", text });
    await Promise.all([
      queryClient.invalidateQueries({ queryKey: ["template", t.id] }),
      queryClient.invalidateQueries({ queryKey: ["masters"] }),
      queryClient.invalidateQueries({ queryKey: ["options"] }),
    ]);
  };
  const onError = (e: unknown) => {
    setConfirm(null);
    setNotice({ kind: "error", text: errorMessage(e) });
  };

  const buildItems = (): TemplateItemInput[] | null => {
    const errors: Record<string, string> = {};
    const items = rows.map((r, index) => {
      const numeric = r.inputType === "Numeric";
      const min = numeric ? parseNumericInput(r.min) : null;
      const max = numeric ? parseNumericInput(r.max) : null;
      if (!r.itemName.trim()) errors[r.key] = "項目名を入力してください。";
      else if (Number.isNaN(min) || Number.isNaN(max)) errors[r.key] = "下限・上限は数値で入力してください。";
      else if (min !== null && max !== null && min > max) errors[r.key] = "下限は上限以下にしてください。";
      return {
        itemName: r.itemName.trim(),
        inputType: r.inputType,
        unit: numeric ? r.unit.trim() || null : null,
        minimumValue: min,
        maximumValue: max,
        displayOrder: index,
        isRequired: r.isRequired,
        isActive: r.isActive,
        description: r.description.trim() || null,
      };
    });
    setRowErrors(errors);
    if (Object.keys(errors).length > 0) {
      setNotice({ kind: "error", text: "入力内容に誤りがあります。赤く表示された項目を確認してください。" });
      return null;
    }
    return items;
  };

  const save = useMutation({
    mutationFn: async () => {
      const items = buildItems();
      if (!items) return null;
      return templateApi.updateDraft(t.id, { name, items });
    },
    onSuccess: (saved) => saved && refresh("下書きを保存しました。"),
    onError,
  });
  const publish = useMutation({
    mutationFn: () => templateApi.publish(t.id, activateOnPublish),
    onSuccess: () => {
      setConfirm(null);
      return refresh(activateOnPublish ? "公開して使用中にしました。同じ点検票の旧版は使われなくなります。" : "公開しました。");
    },
    onError,
  });
  const remove = useMutation({
    mutationFn: () => templateApi.deleteDraft(t.id),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ["masters"] });
      router.push("/admin/templates");
    },
    onError,
  });
  const nextVersion = useMutation({
    mutationFn: () => templateApi.createNextVersion(t.id),
    onSuccess: async (next) => {
      await queryClient.invalidateQueries({ queryKey: ["masters"] });
      router.push(`/admin/templates/${next.id}`);
    },
    onError,
  });
  const setActive = useMutation({
    mutationFn: (active: boolean) => templateApi.setActive(t.id, active),
    onSuccess: (r) => {
      setConfirm(null);
      return refresh(r.isActive ? "この版を使用中にしました。" : "この版を使わないようにしました。");
    },
    onError,
  });

  const busy = save.isPending || publish.isPending || remove.isPending || nextVersion.isPending || setActive.isPending;
  const updateRow = (key: string, patch: Partial<Row>) => setRows((rs) => rs.map((r) => (r.key === key ? { ...r, ...patch } : r)));
  const move = (index: number, delta: number) =>
    setRows((rs) => {
      const next = [...rs];
      const [row] = next.splice(index, 1);
      next.splice(index + delta, 0, row!);
      return next;
    });

  return (
    <div className="space-y-5 pb-24">
      <GuardedLink href="/admin/templates" className="inline-flex min-h-11 items-center text-primary">
        ‹ 点検票一覧へ戻る
      </GuardedLink>

      <header className="tag" style={{ ["--band" as string]: equipmentTypeMeta[t.equipmentType].band }}>
        <div className="tag-band" aria-hidden />
        <div className="flex flex-wrap items-start gap-4 p-4">
          <div className="min-w-0 flex-1">
            <h1 className="text-[1.375rem] leading-tight font-bold">
              {t.name} <span className="tabular-nums">第{t.version}版</span>
            </h1>
            <p className="text-sm text-ink-muted">
              {t.templateCode}・{equipmentTypeMeta[t.equipmentType].label}
              {t.publishedAtUtc && `・公開 ${formatDateTimeJa(t.publishedAtUtc)}`}
            </p>
          </div>
          <TemplateStateBadge t={t} />
        </div>
      </header>

      {notice && (
        <p
          role={notice.kind === "info" ? "status" : "alert"}
          className={`rounded-[10px] border px-4 py-3 font-bold ${notice.kind === "info" ? "border-safe bg-safe-soft text-safe" : "border-danger bg-danger-soft text-danger"}`}
        >
          {notice.text}
        </p>
      )}

      {draft ? (
        <>
          <div className="panel p-4">
            <label htmlFor="tpl-name" className="label">
              点検票名
            </label>
            <input id="tpl-name" className="field" value={name} onChange={(e) => setName(e.target.value)} maxLength={100} />
          </div>

          <section aria-labelledby="items-title" className="space-y-3">
            <div className="flex items-center gap-3">
              <h2 id="items-title" className="text-lg font-bold">
                点検項目 <span className="text-base font-normal text-ink-muted">{rows.length}件</span>
              </h2>
              <button
                type="button"
                className="btn ml-auto"
                onClick={() =>
                  setRows((rs) => [
                    ...rs,
                    { key: crypto.randomUUID(), itemName: "", inputType: "NormalAbnormal", unit: "", min: "", max: "", isRequired: true, isActive: true, description: "" },
                  ])
                }
              >
                項目を追加
              </button>
            </div>
            {rows.length === 0 && <p className="panel px-4 py-6 text-center text-ink-muted">項目がありません。「項目を追加」から入力してください。</p>}
            <ol className="space-y-2">
              {rows.map((r, index) => (
                <li key={r.key}>
                  <ItemRow
                    row={r}
                    index={index}
                    count={rows.length}
                    error={rowErrors[r.key]}
                    onChange={(patch) => updateRow(r.key, patch)}
                    onMove={(delta) => move(index, delta)}
                    onRemove={() => setRows((rs) => rs.filter((x) => x.key !== r.key))}
                  />
                </li>
              ))}
            </ol>
          </section>

          <div className="fixed inset-x-0 bottom-0 z-10 border-t border-line bg-surface/95 backdrop-blur lg:left-60">
            <div className="mx-auto flex max-w-6xl flex-wrap items-center gap-3 px-4 py-3 lg:px-8">
              <p className="text-sm" aria-live="polite">
                {dirty ? <span className="font-bold">未保存の変更があります</span> : <span className="text-ink-muted">保存済み</span>}
              </p>
              <div className="ml-auto flex flex-wrap gap-2">
                <button type="button" className="btn btn-danger" onClick={() => setConfirm("delete")} disabled={busy}>
                  下書きを削除
                </button>
                <button type="button" className="btn" onClick={() => save.mutate()} disabled={busy || !dirty}>
                  {save.isPending ? "保存しています…" : "下書き保存"}
                </button>
                <button
                  type="button"
                  className="btn btn-primary"
                  onClick={() => setConfirm("publish")}
                  disabled={busy || dirty || rows.filter((r) => r.isActive).length === 0}
                  title={dirty ? "先に下書きを保存してください" : undefined}
                >
                  公開する
                </button>
              </div>
            </div>
          </div>
        </>
      ) : (
        <>
          <div className="panel flex flex-wrap items-center gap-3 p-4">
            <p className="text-sm">公開済みの版は変更できません。項目や基準を変えるときは新しい版を作り、公開して使用中にします。</p>
            <div className="ml-auto flex flex-wrap gap-2">
              {t.isActive ? (
                <button type="button" className="btn" onClick={() => setConfirm("deactivate")} disabled={busy}>
                  使用をやめる
                </button>
              ) : (
                <button type="button" className="btn" onClick={() => setActive.mutate(true)} disabled={busy}>
                  この版を使用中にする
                </button>
              )}
              <button type="button" className="btn btn-primary" onClick={() => nextVersion.mutate()} disabled={busy}>
                {nextVersion.isPending ? "作成しています…" : "新しい版を作成"}
              </button>
            </div>
          </div>
          <ol className="panel divide-y divide-line">
            {t.items.map((i) => (
              <li key={i.id} className={`grid gap-x-4 px-4 py-3 sm:grid-cols-[2rem_minmax(0,1fr)_auto] ${i.isActive ? "" : "text-ink-muted"}`}>
                <span className="tabular-nums text-ink-muted">{i.displayOrder + 1}</span>
                <span>
                  <span className="font-bold">{i.itemName}</span>
                  {!i.isActive && <span className="ml-2 text-sm">（無効）</span>}
                  {i.description && <span className="block text-sm text-ink-muted">{i.description}</span>}
                </span>
                <span className="text-sm">
                  {inputTypeLabels[i.inputType]}
                  {i.inputType === "Numeric" && ` ${rangeLabel(i.minimumValue, i.maximumValue, i.unit)}`}・{i.isRequired ? "必須" : "任意"}
                </span>
              </li>
            ))}
          </ol>
        </>
      )}

      <section className="panel" aria-labelledby="versions-title">
        <h2 id="versions-title" className="border-b border-line px-4 py-3 font-bold">
          この点検票の版
        </h2>
        <ul className="divide-y divide-line">
          {versions.data?.items.map((v) => (
            <li key={v.id}>
              <Link href={`/admin/templates/${v.id}`} aria-current={v.id === t.id ? "page" : undefined} className={`flex flex-wrap items-center gap-3 px-4 py-2 hover:bg-steel ${v.id === t.id ? "font-bold" : ""}`}>
                <span className="tabular-nums">第{v.version}版</span>
                <span className="text-sm text-ink-muted">{v.itemCount}項目</span>
                <span className="ml-auto">
                  <TemplateStateBadge t={v} />
                </span>
              </Link>
            </li>
          ))}
        </ul>
      </section>

      <ConfirmDialog
        open={confirm === "publish"}
        title="この版を公開しますか？"
        confirmLabel="公開する"
        busy={publish.isPending}
        onConfirm={() => publish.mutate()}
        onCancel={() => setConfirm(null)}
      >
        公開すると項目と判定基準は変更できなくなります。
        <label className="mt-3 flex items-center gap-2 text-ink">
          <input type="checkbox" className="h-5 w-5" checked={activateOnPublish} onChange={(e) => setActivateOnPublish(e.target.checked)} />
          公開と同時に使用中にする（同じ点検票の旧版は使われなくなります。作成済みの予定は旧版のまま）
        </label>
      </ConfirmDialog>
      <ConfirmDialog
        open={confirm === "delete"}
        title="この下書きを削除しますか？"
        confirmLabel="削除する"
        danger
        busy={remove.isPending}
        onConfirm={() => remove.mutate()}
        onCancel={() => setConfirm(null)}
      >
        下書きの項目もすべて削除されます。
      </ConfirmDialog>
      <ConfirmDialog
        open={confirm === "deactivate"}
        title="この版の使用をやめますか？"
        confirmLabel="使用をやめる"
        danger
        busy={setActive.isPending}
        onConfirm={() => setActive.mutate(false)}
        onCancel={() => setConfirm(null)}
      >
        使用中の版がなくなると、この点検票では新しい予定を登録できません。作成済みの予定には影響しません。
      </ConfirmDialog>
    </div>
  );
}

function ItemRow({
  row: r,
  index,
  count,
  error,
  onChange,
  onMove,
  onRemove,
}: {
  row: Row;
  index: number;
  count: number;
  error?: string;
  onChange: (patch: Partial<Row>) => void;
  onMove: (delta: number) => void;
  onRemove: () => void;
}) {
  const id = useId();
  const numeric = r.inputType === "Numeric";
  return (
    <div className={`panel p-3 ${error ? "border-danger" : ""}`}>
      <div className="grid gap-3 md:grid-cols-[2rem_minmax(0,1fr)_11rem]">
        <span className="pt-2 text-center font-bold tabular-nums text-ink-muted">{index + 1}</span>
        <div>
          <label htmlFor={`${id}-name`} className="sr-only">
            項目名
          </label>
          <input id={`${id}-name`} className="field" placeholder="項目名（例：吐出圧力）" value={r.itemName} onChange={(e) => onChange({ itemName: e.target.value })} maxLength={150} aria-invalid={Boolean(error)} />
        </div>
        <div>
          <label htmlFor={`${id}-type`} className="sr-only">
            入力種別
          </label>
          <select
            id={`${id}-type`}
            className="field"
            value={r.inputType}
            onChange={(e) => {
              const inputType = e.target.value as InputType;
              onChange(inputType === "Numeric" ? { inputType } : { inputType, unit: "", min: "", max: "" });
            }}
          >
            {inputTypes.map((t) => (
              <option key={t} value={t}>
                {inputTypeLabels[t]}
              </option>
            ))}
          </select>
        </div>
      </div>
      {numeric && (
        <div className="mt-3 grid grid-cols-3 gap-3 md:ml-11">
          <div>
            <label htmlFor={`${id}-min`} className="label">
              下限
            </label>
            <input id={`${id}-min`} className="field tabular-nums" inputMode="decimal" value={r.min} onChange={(e) => onChange({ min: e.target.value })} />
          </div>
          <div>
            <label htmlFor={`${id}-max`} className="label">
              上限
            </label>
            <input id={`${id}-max`} className="field tabular-nums" inputMode="decimal" value={r.max} onChange={(e) => onChange({ max: e.target.value })} />
          </div>
          <div>
            <label htmlFor={`${id}-unit`} className="label">
              単位
            </label>
            <input id={`${id}-unit`} className="field" value={r.unit} onChange={(e) => onChange({ unit: e.target.value })} maxLength={20} />
          </div>
          <p className="col-span-3 text-xs text-ink-muted">基準外の値は異常と判定されます。境界の値は正常です。片方だけの指定もできます。</p>
        </div>
      )}
      <div className="mt-3 flex flex-wrap items-center gap-x-5 gap-y-2 md:ml-11">
        <label className="flex items-center gap-2 text-sm">
          <input type="checkbox" className="h-5 w-5" checked={r.isRequired} onChange={(e) => onChange({ isRequired: e.target.checked })} />
          必須
        </label>
        <label className="flex items-center gap-2 text-sm">
          <input type="checkbox" className="h-5 w-5" checked={r.isActive} onChange={(e) => onChange({ isActive: e.target.checked })} />
          有効
        </label>
        <div className="ml-auto flex gap-1">
          <button type="button" className="btn btn-quiet" onClick={() => onMove(-1)} disabled={index === 0} aria-label={`${index + 1}番目を上へ`}>
            ↑
          </button>
          <button type="button" className="btn btn-quiet" onClick={() => onMove(1)} disabled={index === count - 1} aria-label={`${index + 1}番目を下へ`}>
            ↓
          </button>
          <button type="button" className="btn btn-quiet text-danger" onClick={onRemove}>
            削除
          </button>
        </div>
      </div>
      {error && (
        <p role="alert" className="mt-2 text-sm font-bold text-danger md:ml-11">
          {error}
        </p>
      )}
    </div>
  );
}

function rangeLabel(min: number | null, max: number | null, unit: string | null) {
  if (min !== null && max !== null) return `${formatNumber(min)}～${formatNumber(max, unit)}`;
  if (min !== null) return `${formatNumber(min, unit)} 以上`;
  if (max !== null) return `${formatNumber(max, unit)} 以下`;
  return unit ? `（${unit}）` : "（基準なし）";
}
