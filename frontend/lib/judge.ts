import type { InputType } from "./api/types";

/**
 * 画面表示用の異常判定（サーバーと同じ規則：false 選択・閾値外。境界値は正常。テキストは判定しない）。
 * 確定値はサーバーが再計算した IsAbnormal を正とする（詳細設計書 6.2）。
 */
export function previewAbnormal(
  inputType: InputType,
  checkValue: boolean | null,
  numericValue: number | null,
  min: number | null,
  max: number | null,
): boolean {
  switch (inputType) {
    case "NormalAbnormal":
    case "DoneNotDone":
      return checkValue === false;
    case "Numeric":
      return numericValue !== null && ((min !== null && numericValue < min) || (max !== null && numericValue > max));
    default:
      return false;
  }
}

/** 入力中の数値文字列を解釈する（全角数字・全角ピリオド・カンマを許容）。空なら null、不正なら NaN。 */
export function parseNumericInput(text: string): number | null {
  const normalized = text
    .trim()
    .replace(/[０-９．－]/g, (c) => String.fromCharCode(c.charCodeAt(0) - 0xfee0))
    .replace(/,/g, "");
  if (normalized === "") return null;
  if (!/^-?\d+(\.\d+)?$/.test(normalized)) return Number.NaN;
  return Number(normalized);
}

/**
 * 範囲ゲージ上の位置（0～1）。下限・上限の外側に余白を取り、閾値外も見えるようにする。
 */
export function gaugePosition(value: number, min: number | null, max: number | null): { position: number; low: number; high: number } {
  const lo = min ?? (max !== null ? max - Math.abs(max) * 0.5 - 1 : 0);
  const hi = max ?? (min !== null ? min + Math.abs(min) * 0.5 + 1 : 1);
  const span = hi - lo || 1;
  const start = lo - span * 0.25;
  const end = hi + span * 0.25;
  const clamp = (v: number) => Math.min(1, Math.max(0, v));
  return {
    position: clamp((value - start) / (end - start)),
    low: clamp((lo - start) / (end - start)),
    high: clamp((hi - start) / (end - start)),
  };
}
