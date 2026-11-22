"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { inspectionApi } from "@/lib/api/endpoints";
import { ApiError, errorMessage } from "@/lib/api/errors";
import { equipmentTypeMeta } from "@/lib/equipment";
import { formatDateJa, formatDateTimeJa } from "@/lib/format";
import { ConfirmDialog } from "@/components/ConfirmDialog";
import { EquipmentTitle } from "@/components/EquipmentTitle";
import { Field, FormDialog } from "@/components/FormDialog";
import { GuardedLink } from "@/components/GuardedLink";
import { ErrorState, LoadingState } from "@/components/StateViews";
import { StatusBadge } from "@/components/StatusBadge";
import { AuditTrail } from "./AuditTrail";
import { ResultsView } from "./ResultsView";

const RETURN_REASON_MAX = 500;

/**
 * 点検実施詳細／承認・差戻し（ADM-203・ADM-207 / WEB-ADM-003・007・008）。
 * 承認・差戻しは表示時の Revision を送り、他の管理者が先に処理していれば 409 で止める。
 */
export function InspectionReview({ inspectionId, backHref, backLabel }: { inspectionId: string; backHref: string; backLabel: string }) {
  const queryClient = useQueryClient();
  const queryKey = ["inspection", inspectionId];
  const { data: d, error, isPending, refetch } = useQuery({ queryKey, queryFn: () => inspectionApi.get(inspectionId) });
  const [dialog, setDialog] = useState<"approve" | "return" | null>(null);
  const [reason, setReason] = useState("");
  const [notice, setNotice] = useState<{ kind: "info" | "error" | "stale"; text: string } | null>(null);

  const afterChange = async (text: string) => {
    setDialog(null);
    setReason("");
    setNotice({ kind: "info", text });
    await Promise.all([
      queryClient.invalidateQueries({ queryKey }),
      queryClient.invalidateQueries({ queryKey: ["inspections"] }),
      queryClient.invalidateQueries({ queryKey: ["dashboard"] }),
      queryClient.invalidateQueries({ queryKey: ["audit", "entity", inspectionId] }),
    ]);
  };
  const onError = (e: unknown) => {
    setDialog(null);
    setNotice(
      e instanceof ApiError && (e.isStale || e.code === "invalid_transition")
        ? { kind: "stale", text: "この点検は他の操作で更新されています。最新の内容を読み込んでから判断してください。" }
        : { kind: "error", text: errorMessage(e) },
    );
  };

  const approve = useMutation({
    mutationFn: () => inspectionApi.approve(inspectionId, d!.revision),
    onSuccess: () => afterChange("承認しました。"),
    onError,
  });
  const giveBack = useMutation({
    mutationFn: () => inspectionApi.returnForCorrection(inspectionId, d!.revision, reason.trim()),
    onSuccess: () => afterChange("差し戻しました。担当者が修正して再度完了すると、承認待ちに戻ります。"),
    onError: (e) => {
      if (e instanceof ApiError && e.status === 422) return; // ダイアログ内に表示
      onError(e);
    },
  });

  if (isPending) return <LoadingState />;
  if (error) return <ErrorState error={error} onRetry={() => refetch()} />;

  const reviewable = d.status === "Completed" && !d.isScheduleCancelled;
  const reasonLength = reason.trim().length;

  return (
    <div className="space-y-5">
      <GuardedLink href={backHref} className="inline-flex min-h-11 items-center text-primary">
        ‹ {backLabel}
      </GuardedLink>

      <header className="tag" style={{ ["--band" as string]: equipmentTypeMeta[d.equipmentType].band }}>
        <div className="tag-band" aria-hidden />
        <div className="flex flex-wrap items-start gap-4 p-4">
          <EquipmentTitle as="h1" code={d.equipmentCode} name={d.equipmentName} type={d.equipmentType} />
          <div className="ml-auto flex flex-wrap items-center gap-2">
            {d.abnormalCount > 0 && (
              <span className="chip status-returned">
                <span aria-hidden>▲</span>異常 {d.abnormalCount}
              </span>
            )}
            <StatusBadge status={d.status} />
          </div>
          <dl className="grid w-full grid-cols-[auto_1fr] gap-x-3 gap-y-0.5 text-sm sm:grid-cols-[auto_1fr_auto_1fr]">
            <dt className="text-ink-muted">予定日</dt>
            <dd>
              {formatDateJa(d.scheduledDate)}
              {d.isScheduleCancelled && <span className="ml-2 font-bold text-danger">取消済み</span>}
            </dd>
            <dt className="text-ink-muted">場所</dt>
            <dd>
              {d.factorySiteName} {d.locationName}
            </dd>
            <dt className="text-ink-muted">点検票</dt>
            <dd>
              {d.templateName}（{d.templateCode} 第{d.templateVersion}版）
            </dd>
            <dt className="text-ink-muted">担当</dt>
            <dd>
              {d.assignedOperatorName}
              {d.performedByOperatorName && d.performedByOperatorName !== d.assignedOperatorName && `（実施 ${d.performedByOperatorName}）`}
            </dd>
            <dt className="text-ink-muted">開始</dt>
            <dd>{formatDateTimeJa(d.startedAtUtc)}</dd>
            <dt className="text-ink-muted">完了</dt>
            <dd>{formatDateTimeJa(d.completedAtUtc)}</dd>
            <dt className="text-ink-muted">確認</dt>
            <dd>{formatDateTimeJa(d.reviewedAtUtc)}</dd>
          </dl>
        </div>
      </header>

      {d.returnReason && (
        <div role="note" className="rounded-[10px] border border-danger bg-danger-soft p-4">
          <p className="font-bold text-danger">{d.status === "Returned" ? "差戻し理由" : "前回の差戻し理由"}</p>
          <p className="mt-1 whitespace-pre-wrap">{d.returnReason}</p>
        </div>
      )}

      {notice && (
        <div
          role={notice.kind === "info" ? "status" : "alert"}
          className={`flex flex-wrap items-center gap-3 rounded-[10px] border px-4 py-3 font-bold ${
            notice.kind === "info" ? "border-safe bg-safe-soft text-safe" : "border-danger bg-danger-soft text-danger"
          }`}
        >
          {notice.text}
          {notice.kind === "stale" && (
            <button
              type="button"
              className="btn ml-auto"
              onClick={() => {
                setNotice(null);
                void refetch();
              }}
            >
              最新の内容を読み込む
            </button>
          )}
        </div>
      )}

      {reviewable && (
        <div className="panel flex flex-wrap items-center gap-3 p-4">
          <p>
            結果を確認して判断してください。
            {d.abnormalCount > 0 && <span className="font-bold text-danger"> 異常が {d.abnormalCount} 件あります。</span>}
          </p>
          <div className="ml-auto flex gap-2">
            <button type="button" className="btn btn-danger" onClick={() => setDialog("return")}>
              差し戻す
            </button>
            <button type="button" className="btn btn-primary" onClick={() => setDialog("approve")}>
              承認する
            </button>
          </div>
        </div>
      )}

      <section aria-labelledby="results-title" className="space-y-2">
        <h2 id="results-title" className="text-lg font-bold">
          点検結果
        </h2>
        <ResultsView results={d.results} />
      </section>

      <AuditTrail entityId={d.id} />

      <ConfirmDialog
        open={dialog === "approve"}
        title="この点検を承認しますか？"
        confirmLabel="承認する"
        busy={approve.isPending}
        onConfirm={() => approve.mutate()}
        onCancel={() => setDialog(null)}
      >
        承認すると、この点検結果は確定し、以後は変更できません。
        {d.abnormalCount > 0 && <span className="mt-2 block font-bold text-danger">異常が {d.abnormalCount} 件含まれています。</span>}
      </ConfirmDialog>

      <FormDialog
        open={dialog === "return"}
        title="差戻し"
        submitLabel="差し戻す"
        danger
        busy={giveBack.isPending}
        error={giveBack.error}
        onSubmit={() => giveBack.mutate()}
        onClose={() => {
          setDialog(null);
          giveBack.reset();
        }}
      >
        <Field
          id="return-reason"
          label="差戻し理由"
          required
          hint={`担当者に表示されます。${reasonLength}／${RETURN_REASON_MAX}文字`}
          error={reasonLength > RETURN_REASON_MAX ? `${RETURN_REASON_MAX}文字以内で入力してください。` : undefined}
        >
          <textarea
            id="return-reason"
            className="field min-h-32"
            value={reason}
            onChange={(e) => setReason(e.target.value)}
            aria-invalid={reasonLength > RETURN_REASON_MAX}
            placeholder="例：吐出圧力の測定条件（負荷運転中か）を確認して再測定してください。"
          />
        </Field>
      </FormDialog>
    </div>
  );
}
