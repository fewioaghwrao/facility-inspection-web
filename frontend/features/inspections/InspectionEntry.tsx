"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useRouter } from "next/navigation";
import { useCallback, useMemo, useState } from "react";
import { inspectionApi, scheduleApi } from "@/lib/api/endpoints";
import { ApiError, errorMessage } from "@/lib/api/errors";
import type { InspectionDetail } from "@/lib/api/types";
import { equipmentTypeMeta } from "@/lib/equipment";
import { formatDateJa, formatDateTimeJa } from "@/lib/format";
import { ConfirmDialog } from "@/components/ConfirmDialog";
import { EquipmentTitle } from "@/components/EquipmentTitle";
import { GuardedLink } from "@/components/GuardedLink";
import { useDirtyFlag } from "@/components/NavigationGuard";
import { ErrorState, LoadingState } from "@/components/StateViews";
import { StatusBadge } from "@/components/StatusBadge";
import { PhotoPanel } from "./PhotoPanel";
import { ResultEditor } from "./ResultEditor";
import { buildDraftItems, missingRequired, sameValues, valuesFromResults, type ValueMap } from "./values";

/**
 * 点検入力（MEM-103 / 詳細設計書 11.2）。
 * 1. 詳細を取得し Revision を保持  2. 下書き保存で新しい Revision を受け取る
 * 3. 完了は「未保存があれば下書き保存 → その Revision で完了」  4. 409 stale_revision は止めて再読込を促す
 */
export function InspectionEntry({ inspectionId }: { inspectionId: string }) {
  const queryClient = useQueryClient();
  const router = useRouter();
  const queryKey = useMemo(() => ["inspection", inspectionId] as const, [inspectionId]);
  const { data: detail, error, isPending, refetch } = useQuery({
    queryKey,
    queryFn: () => inspectionApi.get(inspectionId),
  });

  const [values, setValues] = useState<ValueMap>({});
  const [invalid, setInvalid] = useState<Record<string, string>>({});
  const [notice, setNotice] = useState<{ kind: "error" | "stale" | "info"; text: string } | null>(null);
  const [savedAt, setSavedAt] = useState<string | null>(null);
  const [confirmComplete, setConfirmComplete] = useState(false);
  const [confirmStart, setConfirmStart] = useState(false);
  const [confirmCancelStart, setConfirmCancelStart] = useState(false);

  // 詳細が更新されたら入力欄へ反映する。入力途中の内容は上書きしない（保存直後・再読込は反映する）。
  // 前回反映した詳細を覚えておき、レンダー中に差分を取り込む（effect で setState しない）
  const [syncedFrom, setSyncedFrom] = useState<InspectionDetail | undefined>(undefined);
  const [forceNextSync, setForceNextSync] = useState(true);
  const baseline = useMemo(() => (syncedFrom ? valuesFromResults(syncedFrom.results) : {}), [syncedFrom]);
  const dirty = Boolean(syncedFrom) && !sameValues(values, baseline);
  if (detail && detail !== syncedFrom) {
    setSyncedFrom(detail);
    if (forceNextSync || !dirty) {
      setValues(valuesFromResults(detail.results));
      setInvalid({});
      setForceNextSync(false);
    }
  }

  useDirtyFlag(`inspection:${inspectionId}`, dirty);

  const reloadFresh = useCallback(async () => {
    setForceNextSync(true);
    setNotice(null);
    await refetch();
  }, [refetch]);

  const handleError = useCallback((e: unknown) => {
    if (e instanceof ApiError && e.isStale) {
      setNotice({ kind: "stale", text: "他の端末でこの点検が更新されました。最新の内容を読み込んでから続けてください。" });
    } else {
      setNotice({ kind: "error", text: errorMessage(e) });
    }
  }, []);

  /** 下書き保存。成功したら新しい Revision を返す。 */
  const save = useCallback(
    async (d: InspectionDetail): Promise<number | null> => {
      const built = buildDraftItems(d.results, values);
      if (!built.ok) {
        setInvalid(built.invalid);
        setNotice({ kind: "error", text: "入力内容に誤りがあります。赤く表示された項目を確認してください。" });
        return null;
      }
      setInvalid({});
      const state = await inspectionApi.saveDraft(d.id, d.revision, built.items);
      setSavedAt(state.savedAtUtc);
      setForceNextSync(true);
      await queryClient.invalidateQueries({ queryKey });
      return state.revision;
    },
    [values, queryClient, queryKey],
  );

  const saveDraft = useMutation({
    mutationFn: (d: InspectionDetail) => save(d),
    onSuccess: (revision) => revision !== null && setNotice({ kind: "info", text: "下書きを保存しました。" }),
    onError: handleError,
  });

  const complete = useMutation({
    mutationFn: async ({ d, hasChanges }: { d: InspectionDetail; hasChanges: boolean }) => {
      // 未保存の変更があれば先に保存し、そのレスポンスの Revision で完了する（保存に失敗したら完了しない）
      const revision = hasChanges ? await save(d) : d.revision;
      if (revision === null) return null;
      const state = await inspectionApi.complete(d.id, revision);
      setForceNextSync(true);
      await queryClient.invalidateQueries({ queryKey });
      void queryClient.invalidateQueries({ queryKey: ["schedules"] });
      void queryClient.invalidateQueries({ queryKey: ["inspections"] });
      return state;
    },
    onSuccess: (state) => {
      setConfirmComplete(false);
      if (state) setNotice({ kind: "info", text: "点検を完了しました。管理者の承認を待っています。" });
    },
    onError: (e) => {
      setConfirmComplete(false);
      handleError(e);
    },
  });

  const start = useMutation({
    mutationFn: (d: InspectionDetail) => scheduleApi.start(d.scheduleId, d.revision),
    onSuccess: (fresh) => {
      setConfirmStart(false);
      setForceNextSync(true);
      queryClient.setQueryData(queryKey, fresh);
      void queryClient.invalidateQueries({ queryKey: ["schedules"] });
      setNotice(null);
    },
    onError: (e) => {
      setConfirmStart(false);
      handleError(e);
    },
  });

  const cancelStart = useMutation({
    mutationFn: (d: InspectionDetail) => inspectionApi.cancelStart(d.id, d.revision),
    onSuccess: async () => {
      setConfirmCancelStart(false);
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: ["schedules"] }),
        queryClient.invalidateQueries({ queryKey: ["inspections"] }),
        queryClient.invalidateQueries({ queryKey }),
      ]);
      router.push("/member");
    },
    onError: (e) => {
      setConfirmCancelStart(false);
      handleError(e);
    },
  });

  if (isPending) return <LoadingState />;
  if (error) return <ErrorState error={error} onRetry={() => refetch()} />;

  const editable = detail.status === "InProgress";
  const busy = saveDraft.isPending || complete.isPending || start.isPending || cancelStart.isPending;
  // 開始の取消は「初回の開始で、何も保存されていない」ときだけ（サーバーでも同じ条件を確認する）
  const canCancelStart =
    editable &&
    !detail.completedAtUtc &&
    !dirty &&
    detail.results.every((r) => r.checkValue === null && r.numericValue === null && !r.textValue?.trim() && !r.comment?.trim() && r.photos.length === 0);
  const missing = editable ? missingRequired(detail.results, values) : [];

  return (
    <div className="space-y-5 pb-28">
      <GuardedLink href="/member" className="inline-flex min-h-11 items-center text-primary">
        ‹ 点検予定へ戻る
      </GuardedLink>

      <header className="tag" style={{ ["--band" as string]: equipmentTypeMeta[detail.equipmentType].band }}>
        <div className="tag-band" aria-hidden />
        <div className="flex flex-wrap items-start gap-4 p-4">
          <EquipmentTitle as="h1" code={detail.equipmentCode} name={detail.equipmentName} type={detail.equipmentType} />
          <div className="ml-auto text-right">
            <StatusBadge status={detail.status} />
          </div>
          <dl className="grid w-full grid-cols-[auto_1fr] gap-x-3 text-sm sm:grid-cols-[auto_1fr_auto_1fr]">
            <dt className="text-ink-muted">予定日</dt>
            <dd>{formatDateJa(detail.scheduledDate)}</dd>
            <dt className="text-ink-muted">場所</dt>
            <dd>
              {detail.factorySiteName} {detail.locationName}
            </dd>
            <dt className="text-ink-muted">点検票</dt>
            <dd>
              {detail.templateName}（第{detail.templateVersion}版）
            </dd>
            <dt className="text-ink-muted">開始</dt>
            <dd>{formatDateTimeJa(detail.startedAtUtc)}</dd>
          </dl>
        </div>
      </header>

      {canCancelStart && (
        <div className="flex flex-wrap items-center gap-x-3 text-sm text-ink-muted">
          誤って開始した場合は、何か入力する前なら取り消せます。
          <button type="button" className="btn text-sm" onClick={() => setConfirmCancelStart(true)} disabled={busy}>
            開始を取り消す
          </button>
        </div>
      )}

      {detail.status === "Returned" || (detail.returnReason && editable) ? (
        <div role="note" className="rounded-[10px] border border-danger bg-danger-soft p-4">
          <p className="font-bold text-danger">差戻し理由</p>
          <p className="mt-1 whitespace-pre-wrap">{detail.returnReason}</p>
        </div>
      ) : null}

      {notice && (
        <div
          role={notice.kind === "info" ? "status" : "alert"}
          className={`flex flex-wrap items-center gap-3 rounded-[10px] border px-4 py-3 font-bold ${
            notice.kind === "info" ? "border-safe bg-safe-soft text-safe" : "border-danger bg-danger-soft text-danger"
          }`}
        >
          {notice.text}
          {notice.kind === "stale" && (
            <button type="button" className="btn ml-auto" onClick={reloadFresh}>
              最新の内容を読み込む
            </button>
          )}
        </div>
      )}

      {(detail.status === "NotStarted" || detail.status === "Returned") && (
        <div className="panel flex flex-wrap items-center gap-3 p-4">
          <p>{detail.status === "NotStarted" ? "まだ開始していません。" : "差戻し内容を確認し、再開して修正してください。"}</p>
          <button type="button" className="btn btn-primary ml-auto" onClick={() => (detail.status === "NotStarted" ? setConfirmStart(true) : start.mutate(detail))} disabled={busy}>
            {detail.status === "NotStarted" ? "点検を開始" : "再開して修正"}
          </button>
        </div>
      )}

      {detail.results.length > 0 && (
        <ol className="space-y-3">
          {detail.results.map((r) => (
            <li key={r.id}>
              <ResultEditor
                result={r}
                value={values[r.templateItemId] ?? { check: null, numeric: "", text: "", comment: "" }}
                onChange={(v) => {
                  setForceNextSync(false);
                  setValues((prev) => ({ ...prev, [r.templateItemId]: v }));
                }}
                readOnly={!editable || busy}
                error={invalid[r.templateItemId]}
              >
                <PhotoPanel
                  inspectionId={detail.id}
                  resultId={r.id}
                  itemName={r.itemName}
                  photos={r.photos}
                  revision={detail.revision}
                  editable={editable && !busy}
                  onChanged={() => queryClient.invalidateQueries({ queryKey })}
                />
              </ResultEditor>
            </li>
          ))}
        </ol>
      )}

      {editable && (
        <div className="fixed inset-x-0 bottom-0 z-10 border-t border-line bg-surface/95 backdrop-blur lg:left-60">
          <div className="mx-auto flex max-w-6xl flex-wrap items-center gap-3 px-4 py-3 lg:px-8">
            <p className="text-sm" aria-live="polite">
              {dirty ? (
                <span className="font-bold">未保存の変更があります</span>
              ) : savedAt ? (
                <span className="text-ink-muted">保存済み {formatDateTimeJa(savedAt)}</span>
              ) : (
                <span className="text-ink-muted">変更はありません</span>
              )}
              {missing.length > 0 && <span className="block text-ink-muted">必須の未入力 {missing.length}件</span>}
            </p>
            <div className="ml-auto flex gap-2">
              <button type="button" className="btn" onClick={() => saveDraft.mutate(detail)} disabled={busy || !dirty}>
                {saveDraft.isPending ? "保存しています…" : "下書き保存"}
              </button>
              <button type="button" className="btn btn-primary" onClick={() => setConfirmComplete(true)} disabled={busy}>
                完了する
              </button>
            </div>
          </div>
        </div>
      )}

      <ConfirmDialog
        open={confirmComplete}
        title="点検を完了しますか？"
        confirmLabel="完了する"
        busy={complete.isPending}
        onConfirm={() => complete.mutate({ d: detail, hasChanges: dirty })}
        onCancel={() => setConfirmComplete(false)}
      >
        {missing.length > 0 ? (
          <span className="font-bold text-danger">必須の未入力があります：{missing.join("、")}</span>
        ) : (
          "完了すると管理者の承認待ちになり、差し戻されるまで修正できません。"
        )}
        {dirty && <span className="mt-2 block">未保存の変更は、完了の前に保存します。</span>}
      </ConfirmDialog>

      <ConfirmDialog
        open={confirmStart}
        title="点検を開始しますか？"
        confirmLabel="開始する"
        busy={start.isPending}
        onConfirm={() => start.mutate(detail)}
        onCancel={() => setConfirmStart(false)}
      >
        開始すると状態が「実施中」になります。何も入力していなければ「開始を取り消す」で元に戻せます。
      </ConfirmDialog>

      <ConfirmDialog
        open={confirmCancelStart}
        title="開始を取り消しますか？"
        confirmLabel="取り消す"
        cancelLabel="点検を続ける"
        busy={cancelStart.isPending}
        onConfirm={() => cancelStart.mutate(detail)}
        onCancel={() => setConfirmCancelStart(false)}
      >
        この点検は「未実施」に戻り、点検予定の画面に戻ります。
      </ConfirmDialog>
    </div>
  );
}
