"use client";

/** サーバーサイドページング（WEB-COM-005） */
export function Pagination({
  page,
  pageSize,
  totalCount,
  onChange,
  disabled,
}: {
  page: number;
  pageSize: number;
  totalCount: number;
  onChange: (page: number) => void;
  disabled?: boolean;
}) {
  const pages = Math.max(1, Math.ceil(totalCount / pageSize));
  if (totalCount === 0) return null;
  const from = (page - 1) * pageSize + 1;
  const to = Math.min(totalCount, page * pageSize);
  return (
    <nav aria-label="ページ送り" className="flex flex-wrap items-center gap-3">
      <p className="text-sm text-ink-muted">
        {totalCount}件中 {from}～{to}件
      </p>
      <div className="ml-auto flex gap-2">
        <button type="button" className="btn" onClick={() => onChange(page - 1)} disabled={disabled || page <= 1}>
          前へ
        </button>
        <span className="flex min-h-11 items-center px-2 text-sm" aria-current="page">
          {page} / {pages}
        </span>
        <button type="button" className="btn" onClick={() => onChange(page + 1)} disabled={disabled || page >= pages}>
          次へ
        </button>
      </div>
    </nav>
  );
}
