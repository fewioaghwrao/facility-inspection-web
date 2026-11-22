import type { TemplateSummary } from "@/lib/api/types";

/** 点検票の版の状態：下書き／使用中（公開・有効）／公開済み（未使用） */
export function TemplateStateBadge({ t }: { t: Pick<TemplateSummary, "isPublished" | "isActive"> }) {
  if (!t.isPublished) return <span className="chip status-in-progress">✎ 下書き</span>;
  return t.isActive ? (
    <span className="chip status-approved">
      <span aria-hidden>✓</span>使用中
    </span>
  ) : (
    <span className="chip status-not-started">公開済み（未使用）</span>
  );
}
