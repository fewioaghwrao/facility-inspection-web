import type { InspectionResult } from "@/lib/api/types";
import { formatNumber } from "@/lib/format";

/** 点検結果の閲覧用表示（管理者の点検詳細・承認）。開始時のスナップショット（項目名・単位・基準）で表示する。 */
export function ResultsView({ results }: { results: InspectionResult[] }) {
  if (results.length === 0) {
    return <p className="panel px-4 py-6 text-center text-ink-muted">まだ開始されていないため、結果はありません。</p>;
  }
  return (
    <ol className="panel divide-y divide-line">
      {results.map((r) => (
        <li key={r.id} className={`grid gap-x-4 gap-y-2 border-l-4 px-4 py-3 sm:grid-cols-[minmax(0,14rem)_minmax(0,1fr)] ${r.isAbnormal ? "border-l-danger" : "border-l-transparent"}`}>
          <div>
            <p className="font-bold">{r.itemName}</p>
            <p className="text-xs text-ink-muted">
              {r.isRequired ? "必須" : "任意"}
              {r.inputType === "Numeric" && rangeText(r) && `・基準 ${rangeText(r)}`}
            </p>
          </div>
          <div className="min-w-0">
            <p className="flex flex-wrap items-center gap-2">
              <span className={`text-lg font-bold tabular-nums ${r.isAbnormal ? "text-danger" : ""}`}>{valueText(r)}</span>
              {r.isAbnormal && (
                <span className="chip status-returned">
                  <span aria-hidden>▲</span>異常
                </span>
              )}
            </p>
            {r.comment && <p className="mt-1 text-sm whitespace-pre-wrap">コメント：{r.comment}</p>}
            {r.photos.length > 0 && (
              <ul className="mt-2 flex flex-wrap gap-2">
                {r.photos.map((p) => (
                  <li key={p.id}>
                    <a href={p.contentUrl} target="_blank" rel="noreferrer" className="block overflow-hidden rounded-md border border-line">
                      {/* eslint-disable-next-line @next/next/no-img-element -- 認可付き API の画像 */}
                      <img src={p.contentUrl} alt={p.caption ?? `${r.itemName}の写真`} className="h-24 w-24 object-cover" loading="lazy" />
                    </a>
                  </li>
                ))}
              </ul>
            )}
          </div>
        </li>
      ))}
    </ol>
  );
}

function valueText(r: InspectionResult): string {
  switch (r.inputType) {
    case "NormalAbnormal":
      return r.checkValue === null ? "未入力" : r.checkValue ? "正常" : "異常";
    case "DoneNotDone":
      return r.checkValue === null ? "未入力" : r.checkValue ? "実施" : "未実施";
    case "Numeric":
      return r.numericValue === null ? "未入力" : formatNumber(r.numericValue, r.unit);
    case "Text":
      return r.textValue ?? "未入力";
  }
}

function rangeText(r: InspectionResult): string | null {
  const { minimumValue: min, maximumValue: max, unit } = r;
  if (min !== null && max !== null) return `${formatNumber(min)}～${formatNumber(max, unit)}`;
  if (min !== null) return `${formatNumber(min, unit)} 以上`;
  if (max !== null) return `${formatNumber(max, unit)} 以下`;
  return null;
}
