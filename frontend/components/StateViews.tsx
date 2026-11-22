import { errorMessage } from "@/lib/api/errors";

/** 読込・空・エラーの共通表示（WEB-COM-004） */
export function LoadingState({ label = "読み込んでいます", fullScreen = false }: { label?: string; fullScreen?: boolean }) {
  return (
    <div role="status" aria-live="polite" className={`flex items-center justify-center gap-3 text-ink-muted ${fullScreen ? "min-h-dvh" : "py-12"}`}>
      <span aria-hidden className="inline-block h-4 w-4 animate-spin rounded-full border-2 border-line-strong border-t-primary" />
      {label}
    </div>
  );
}

export function EmptyState({ title, children }: { title: string; children?: React.ReactNode }) {
  return (
    <div className="px-4 py-10 text-center">
      <p className="font-bold">{title}</p>
      {children && <div className="mt-1 text-sm text-ink-muted">{children}</div>}
    </div>
  );
}

export function ErrorState({ error, onRetry }: { error: unknown; onRetry?: () => void }) {
  return (
    <div role="alert" className="flex flex-wrap items-center gap-3 rounded-[10px] border border-danger bg-danger-soft px-4 py-3 text-danger">
      <span className="font-bold">{errorMessage(error)}</span>
      {onRetry && (
        <button type="button" className="btn ml-auto" onClick={onRetry}>
          再読み込み
        </button>
      )}
    </div>
  );
}
