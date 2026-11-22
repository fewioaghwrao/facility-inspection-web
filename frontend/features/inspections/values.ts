import type { DraftItem, InspectionResult } from "@/lib/api/types";
import { parseNumericInput } from "@/lib/judge";

/** 画面上の入力値。数値は入力途中の文字列のまま持つ。 */
export interface ItemValue {
  check: boolean | null;
  numeric: string;
  text: string;
  comment: string;
}

export type ValueMap = Record<string, ItemValue>;

export function valuesFromResults(results: InspectionResult[]): ValueMap {
  return Object.fromEntries(
    results.map((r) => [
      r.templateItemId,
      {
        check: r.checkValue,
        numeric: r.numericValue === null ? "" : String(r.numericValue),
        text: r.textValue ?? "",
        comment: r.comment ?? "",
      },
    ]),
  );
}

export function sameValues(a: ValueMap, b: ValueMap): boolean {
  const keys = new Set([...Object.keys(a), ...Object.keys(b)]);
  for (const key of keys) {
    const x = a[key];
    const y = b[key];
    if (!x || !y) return false;
    if (x.check !== y.check || x.numeric.trim() !== y.numeric.trim() || x.text.trim() !== y.text.trim() || x.comment.trim() !== y.comment.trim()) {
      return false;
    }
  }
  return true;
}

export type BuildResult = { ok: true; items: DraftItem[] } | { ok: false; invalid: Record<string, string> };

/**
 * 下書き本文（全項目スナップショット：詳細設計書 6.4）。入力種別ごとに該当する値だけを送る。
 * 数値として読めない入力は送信前に止める。
 */
export function buildDraftItems(results: InspectionResult[], values: ValueMap): BuildResult {
  const invalid: Record<string, string> = {};
  const items: DraftItem[] = results.map((r) => {
    const v = values[r.templateItemId] ?? { check: null, numeric: "", text: "", comment: "" };
    let numericValue: number | null = null;
    if (r.inputType === "Numeric") {
      const parsed = parseNumericInput(v.numeric);
      if (Number.isNaN(parsed)) invalid[r.templateItemId] = "数値で入力してください（例：0.72）。";
      else numericValue = parsed;
    }
    return {
      templateItemId: r.templateItemId,
      checkValue: r.inputType === "NormalAbnormal" || r.inputType === "DoneNotDone" ? v.check : null,
      numericValue,
      textValue: r.inputType === "Text" ? v.text.trim() || null : null,
      comment: v.comment.trim() || null,
    };
  });
  return Object.keys(invalid).length > 0 ? { ok: false, invalid } : { ok: true, items };
}

/** 必須項目の未入力（完了前の画面チェック。最終判定はサーバー）。 */
export function missingRequired(results: InspectionResult[], values: ValueMap): string[] {
  return results
    .filter((r) => r.isRequired)
    .filter((r) => {
      const v = values[r.templateItemId];
      if (!v) return true;
      switch (r.inputType) {
        case "NormalAbnormal":
        case "DoneNotDone":
          return v.check === null;
        case "Numeric":
          return v.numeric.trim() === "";
        case "Text":
          return v.text.trim() === "";
      }
    })
    .map((r) => r.itemName);
}
