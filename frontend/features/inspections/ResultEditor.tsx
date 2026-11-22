"use client";

import { useId, useState } from "react";
import type { InspectionResult } from "@/lib/api/types";
import { formatNumber } from "@/lib/format";
import { gaugePosition, parseNumericInput, previewAbnormal } from "@/lib/judge";
import type { ItemValue } from "./values";

const choiceLabels = {
  NormalAbnormal: { yes: "正常", no: "異常" },
  DoneNotDone: { yes: "実施", no: "未実施" },
} as const;

/** 点検項目1件の入力（WEB-MEM-005～007）。 */
export function ResultEditor({
  result,
  value,
  onChange,
  readOnly,
  error,
  children,
}: {
  result: InspectionResult;
  value: ItemValue;
  onChange: (value: ItemValue) => void;
  readOnly: boolean;
  error?: string;
  /** 写真欄 */
  children?: React.ReactNode;
}) {
  const id = useId();
  const [showComment, setShowComment] = useState(Boolean(value.comment));
  const numeric = result.inputType === "Numeric" ? parseNumericInput(value.numeric) : null;
  const numericValid = numeric !== null && !Number.isNaN(numeric);
  const abnormal = previewAbnormal(
    result.inputType,
    value.check,
    numericValid ? numeric : null,
    result.minimumValue,
    result.maximumValue,
  );
  const titleId = `${id}-title`;
  const errorId = `${id}-error`;

  return (
    <section
      aria-labelledby={titleId}
      className={`panel border-l-4 p-4 ${abnormal ? "border-l-danger" : "border-l-transparent"}`}
    >
      <div className="mb-3 flex flex-wrap items-baseline gap-x-3 gap-y-1">
        <h3 id={titleId} className="text-lg font-bold">
          {result.itemName}
        </h3>
        {result.isRequired && <span className="text-sm font-bold text-ink-muted">必須</span>}
        {abnormal && (
          <span className="chip status-returned ml-auto">
            <span aria-hidden>▲</span>異常
          </span>
        )}
      </div>

      {(result.inputType === "NormalAbnormal" || result.inputType === "DoneNotDone") && (
        <div role="radiogroup" aria-labelledby={titleId} className="grid grid-cols-2 gap-2">
          {([true, false] as const).map((choice) => {
            const labels = choiceLabels[result.inputType as keyof typeof choiceLabels];
            const label = choice ? labels.yes : labels.no;
            const checked = value.check === choice;
            return (
              <button
                key={String(choice)}
                type="button"
                role="radio"
                aria-checked={checked}
                disabled={readOnly}
                onClick={() => onChange({ ...value, check: checked ? null : choice })}
                className={`btn min-h-14 text-lg ${
                  checked ? (choice ? "border-safe bg-safe text-white hover:!bg-safe" : "border-danger bg-danger text-white hover:!bg-danger") : ""
                }`}
              >
                <span aria-hidden>{checked ? (choice ? "✓" : "✕") : ""}</span>
                {label}
              </button>
            );
          })}
        </div>
      )}

      {result.inputType === "Numeric" && (
        <div className="space-y-3">
          <div className="flex items-center gap-2">
            <input
              id={`${id}-num`}
              aria-labelledby={titleId}
              aria-describedby={error ? errorId : `${id}-range`}
              aria-invalid={Boolean(error) || (value.numeric.trim() !== "" && !numericValid)}
              className="field max-w-48 text-right text-xl tabular-nums"
              inputMode="decimal"
              autoComplete="off"
              readOnly={readOnly}
              value={value.numeric}
              onChange={(e) => onChange({ ...value, numeric: e.target.value })}
            />
            {result.unit && <span className="text-lg">{result.unit}</span>}
          </div>
          <RangeGauge result={result} value={numericValid ? numeric : null} rangeId={`${id}-range`} />
        </div>
      )}

      {result.inputType === "Text" && (
        <textarea
          aria-labelledby={titleId}
          className="field min-h-24"
          maxLength={1000}
          readOnly={readOnly}
          value={value.text}
          onChange={(e) => onChange({ ...value, text: e.target.value })}
        />
      )}

      {error && (
        <p id={errorId} role="alert" className="mt-2 text-sm font-bold text-danger">
          {error}
        </p>
      )}

      <div className="mt-3">
        {showComment || value.comment ? (
          <div>
            <label htmlFor={`${id}-comment`} className="label">
              コメント
            </label>
            <textarea
              id={`${id}-comment`}
              className="field min-h-20"
              maxLength={1000}
              readOnly={readOnly}
              value={value.comment}
              onChange={(e) => onChange({ ...value, comment: e.target.value })}
            />
          </div>
        ) : (
          !readOnly && (
            <button type="button" className="btn btn-quiet -ml-3 text-primary" onClick={() => setShowComment(true)}>
              コメントを書く
            </button>
          )
        )}
      </div>

      {children}
    </section>
  );
}

/** 判定基準の範囲と入力値の位置。閾値外は範囲の外側に赤で出る。 */
function RangeGauge({ result, value, rangeId }: { result: InspectionResult; value: number | null; rangeId: string }) {
  const { minimumValue: min, maximumValue: max, unit } = result;
  if (min === null && max === null) {
    return (
      <p id={rangeId} className="text-sm text-ink-muted">
        判定基準なし（記録のみ）
      </p>
    );
  }

  const rangeText =
    min !== null && max !== null
      ? `${formatNumber(min)}～${formatNumber(max, unit)}`
      : min !== null
        ? `${formatNumber(min, unit)} 以上`
        : `${formatNumber(max, unit)} 以下`;
  const g = gaugePosition(value ?? (min ?? max ?? 0), min, max);
  const out = value !== null && ((min !== null && value < min) || (max !== null && value > max));

  return (
    <div>
      <p id={rangeId} className="text-sm">
        基準 <span className="font-bold tabular-nums">{rangeText}</span>
      </p>
      <div aria-hidden className="relative mt-2 h-3 rounded-full bg-steel-deep">
        <div className="absolute inset-y-0 rounded-full bg-safe/35" style={{ left: `${g.low * 100}%`, right: `${(1 - g.high) * 100}%` }} />
        {value !== null && (
          <div
            className={`absolute top-1/2 h-5 w-1.5 -translate-x-1/2 -translate-y-1/2 rounded-sm ${out ? "bg-danger" : "bg-ink"}`}
            style={{ left: `${g.position * 100}%` }}
          />
        )}
      </div>
    </div>
  );
}
