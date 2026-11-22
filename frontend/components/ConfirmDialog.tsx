"use client";

import { useEffect, useRef } from "react";

/**
 * 重要操作（完了・承認・差戻し・削除など）の確認（基本設計書 4.3）。
 * ネイティブ <dialog> を使い、フォーカス移動と Esc での取消をブラウザに任せる。
 */
export function ConfirmDialog({
  open,
  title,
  children,
  confirmLabel,
  cancelLabel = "やめる",
  danger = false,
  busy = false,
  onConfirm,
  onCancel,
}: {
  open: boolean;
  title: string;
  children?: React.ReactNode;
  confirmLabel: string;
  cancelLabel?: string;
  danger?: boolean;
  busy?: boolean;
  onConfirm: () => void;
  onCancel: () => void;
}) {
  const ref = useRef<HTMLDialogElement>(null);

  useEffect(() => {
    const dialog = ref.current;
    if (!dialog) return;
    if (open && !dialog.open) dialog.showModal();
    if (!open && dialog.open) dialog.close();
  }, [open]);

  return (
    <dialog
      ref={ref}
      onCancel={(e) => {
        e.preventDefault();
        if (!busy) onCancel();
      }}
      className="m-auto w-[min(32rem,calc(100vw-2rem))] rounded-[10px] border border-line p-0 backdrop:bg-ink/50"
      aria-labelledby="confirm-title"
    >
      <div className="p-5">
        <h2 id="confirm-title" className="text-lg font-bold">
          {title}
        </h2>
        {children && <div className="mt-2 text-ink-muted">{children}</div>}
      </div>
      <div className="flex justify-end gap-3 border-t border-line bg-steel px-5 py-3">
        <button type="button" className="btn" onClick={onCancel} disabled={busy}>
          {cancelLabel}
        </button>
        <button type="button" className={`btn ${danger ? "btn-danger" : "btn-primary"}`} onClick={onConfirm} disabled={busy} autoFocus>
          {busy ? "処理しています…" : confirmLabel}
        </button>
      </div>
    </dialog>
  );
}
