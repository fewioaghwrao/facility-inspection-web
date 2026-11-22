import { describe, expect, it } from "vitest";
import type { InspectionResult } from "@/lib/api/types";
import { buildDraftItems, missingRequired, sameValues, valuesFromResults } from "@/features/inspections/values";

const base = { unit: null, minimumValue: null, maximumValue: null, checkValue: null, numericValue: null, textValue: null, isAbnormal: false, comment: null, photos: [] };
const results: InspectionResult[] = [
  { ...base, id: "r1", templateItemId: "t1", displayOrder: 0, itemName: "外観", inputType: "NormalAbnormal", isRequired: true },
  { ...base, id: "r2", templateItemId: "t2", displayOrder: 1, itemName: "圧力", inputType: "Numeric", isRequired: true, unit: "MPa", minimumValue: 0.6, maximumValue: 0.8 },
  { ...base, id: "r3", templateItemId: "t3", displayOrder: 2, itemName: "メモ", inputType: "Text", isRequired: false },
];

describe("下書き本文（全項目スナップショット）", () => {
  it("入力種別に合う値だけを送る", () => {
    const values = valuesFromResults(results);
    values.t1 = { ...values.t1!, check: true, numeric: "9" };
    values.t2 = { ...values.t2!, numeric: "０．７", check: false };
    values.t3 = { ...values.t3!, text: "  異音なし  ", comment: " " };
    const built = buildDraftItems(results, values);
    expect(built.ok).toBe(true);
    if (!built.ok) return;
    expect(built.items).toEqual([
      { templateItemId: "t1", checkValue: true, numericValue: null, textValue: null, comment: null },
      { templateItemId: "t2", checkValue: null, numericValue: 0.7, textValue: null, comment: null },
      { templateItemId: "t3", checkValue: null, numericValue: null, textValue: "異音なし", comment: null },
    ]);
  });

  it("数値として読めない入力は送信前に止める", () => {
    const values = valuesFromResults(results);
    values.t2 = { ...values.t2!, numeric: "0.7.1" };
    const built = buildDraftItems(results, values);
    expect(built.ok).toBe(false);
    if (built.ok) return;
    expect(Object.keys(built.invalid)).toEqual(["t2"]);
  });

  it("必須の未入力と変更有無", () => {
    const values = valuesFromResults(results);
    expect(missingRequired(results, values)).toEqual(["外観", "圧力"]);
    const changed = { ...values, t1: { ...values.t1!, check: false } };
    expect(sameValues(values, changed)).toBe(false);
    expect(sameValues(values, valuesFromResults(results))).toBe(true);
  });
});
