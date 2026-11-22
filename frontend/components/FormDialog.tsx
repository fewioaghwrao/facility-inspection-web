"use client";

import { useEffect, useRef } from "react";
import { errorMessage, isApiError } from "@/lib/api/errors";

/**
 * 入力フォーム付きのダイアログ（登録・編集）。送信中は閉じられない。
 * サーバーのエラーは本文の先頭にまとめて出し、項目別のエラーは各フィールドで fieldError() を使って出す。
 */
export function FormDialog({
  open,
  title,
  submitLabel,
  busy = false,
  error,
  danger = false,
  wide = false,
  onSubmit,
  onClose,
  children,
}: {
  open: boolean;
  title: string;
  submitLabel: string;
  busy?: boolean;
  error?: unknown;
  danger?: boolean;
  wide?: boolean;
  onSubmit: () => void;
  onClose: () => void;
  children: React.ReactNode;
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
        if (!busy) onClose();
      }}
      className={`m-auto max-h-[calc(100dvh-2rem)] rounded-[10px] border border-line p-0 backdrop:bg-ink/50 ${
        wide ? "w-[min(48rem,calc(100vw-2rem))]" : "w-[min(32rem,calc(100vw-2rem))]"
      }`}
      aria-labelledby="form-dialog-title"
    >
      {open && (
        <form
          noValidate
          onSubmit={(e) => {
            e.preventDefault();
            if (!busy) onSubmit();
          }}
        >
          <div className="max-h-[calc(100dvh-9rem)] overflow-y-auto p-5">
            <h2 id="form-dialog-title" className="mb-4 text-lg font-bold">
              {title}
            </h2>
            {error ? (
              <p role="alert" className="mb-4 rounded-md border border-danger bg-danger-soft px-3 py-2 text-sm font-bold text-danger">
                {errorMessage(error)}
              </p>
            ) : null}
            <div className="space-y-4">{children}</div>
          </div>
          <div className="flex justify-end gap-3 border-t border-line bg-steel px-5 py-3">
            <button type="button" className="btn" onClick={onClose} disabled={busy}>
              やめる
            </button>
            <button type="submit" className={`btn ${danger ? "btn-danger" : "btn-primary"}`} disabled={busy}>
              {busy ? "処理しています…" : submitLabel}
            </button>
          </div>
        </form>
      )}
    </dialog>
  );
}

/** サーバーが返した項目別エラー（ValidationProblemDetails の errors）を取り出す。キーの大文字小文字は区別しない。 */
export function fieldError(error: unknown, field: string): string | undefined {
  if (!isApiError(error)) return undefined;
  const key = Object.keys(error.fieldErrors).find((k) => k.replace(/^\$\./, "").toLowerCase() === field.toLowerCase());
  return key ? error.fieldErrors[key]?.join(" ") : undefined;
}

/** ラベル・エラー付きの入力欄の枠。 */
export function Field({
  id,
  label,
  required,
  hint,
  error,
  children,
}: {
  id: string;
  label: string;
  required?: boolean;
  hint?: string;
  error?: string;
  children: React.ReactNode;
}) {
  return (
    <div>
      <label htmlFor={id} className="label">
        {label}
        {required && <span className="ml-2 text-xs text-ink-muted">必須</span>}
      </label>
      {children}
      {hint && !error && <p className="mt-1 text-xs text-ink-muted">{hint}</p>}
      {error && (
        <p className="mt-1 text-sm font-bold text-danger" role="alert">
          {error}
        </p>
      )}
    </div>
  );
}

/** 空文字を null にする（任意項目の送信用）。 */
export function nullIfBlank(value: string): string | null {
  const v = value.trim();
  return v === "" ? null : v;
}
