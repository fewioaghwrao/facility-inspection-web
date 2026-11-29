import type { InputType, TemplateDetail, TemplateItemInput } from "@/lib/api/types";
import { formatNumber } from "@/lib/format";
import { parseNumericInput } from "@/lib/judge";

/** 点検票の編集欄の1行（入力途中の文字列のまま持つ） */
export interface TemplateRow {
  key: string;
  itemName: string;
  inputType: InputType;
  unit: string;
  min: string;
  max: string;
  isRequired: boolean;
  isActive: boolean;
  description: string;
}

export const toRows = (t: TemplateDetail): TemplateRow[] =>
  t.items.map((i) => ({
    key: i.id,
    itemName: i.itemName,
    inputType: i.inputType,
    unit: i.unit ?? "",
    min: i.minimumValue === null ? "" : String(i.minimumValue),
    max: i.maximumValue === null ? "" : String(i.maximumValue),
    isRequired: i.isRequired,
    isActive: i.isActive,
    description: i.description ?? "",
  }));

export const emptyRow = (key: string): TemplateRow => ({
  key,
  itemName: "",
  inputType: "NormalAbnormal",
  unit: "",
  min: "",
  max: "",
  isRequired: true,
  isActive: true,
  description: "",
});

/** 入力種別を変えたときの変更。数値以外にしたら単位・下限・上限を消す（隠れた値を送らない） */
export const inputTypePatch = (inputType: InputType): Partial<TemplateRow> =>
  inputType === "Numeric" ? { inputType } : { inputType, unit: "", min: "", max: "" };

/**
 * 編集欄から送信用の項目を作る。誤りがあれば行の key ごとの文言を返す。
 * 並び順は画面の順（displayOrder = 位置）。数値以外の単位・基準は送らない。
 */
export function buildTemplateItems(rows: TemplateRow[]): { items: TemplateItemInput[]; errors: Record<string, string> } {
  const errors: Record<string, string> = {};
  const items = rows.map((r, index) => {
    const numeric = r.inputType === "Numeric";
    const min = numeric ? parseNumericInput(r.min) : null;
    const max = numeric ? parseNumericInput(r.max) : null;
    if (!r.itemName.trim()) errors[r.key] = "項目名を入力してください。";
    else if (Number.isNaN(min) || Number.isNaN(max)) errors[r.key] = "下限・上限は数値で入力してください。";
    else if (min !== null && max !== null && min > max) errors[r.key] = "下限は上限以下にしてください。";
    return {
      itemName: r.itemName.trim(),
      inputType: r.inputType,
      unit: numeric ? r.unit.trim() || null : null,
      minimumValue: min,
      maximumValue: max,
      displayOrder: index,
      isRequired: r.isRequired,
      isActive: r.isActive,
      description: r.description.trim() || null,
    };
  });
  return { items, errors };
}

/** index の行を delta だけ動かした新しい配列（範囲外なら元のまま） */
export function moveRow<T>(rows: T[], index: number, delta: number): T[] {
  const to = index + delta;
  if (index < 0 || index >= rows.length || to < 0 || to >= rows.length) return rows;
  const next = [...rows];
  const [row] = next.splice(index, 1);
  next.splice(to, 0, row!);
  return next;
}

/** 公開済み版の表示用：判定基準の文言 */
export function rangeLabel(min: number | null, max: number | null, unit: string | null) {
  if (min !== null && max !== null) return `${formatNumber(min)}～${formatNumber(max, unit)}`;
  if (min !== null) return `${formatNumber(min, unit)} 以上`;
  if (max !== null) return `${formatNumber(max, unit)} 以下`;
  return unit ? `（${unit}）` : "（基準なし）";
}
