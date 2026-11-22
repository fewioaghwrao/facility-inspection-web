import { describe, expect, it } from "vitest";
import { gaugePosition, parseNumericInput, previewAbnormal } from "@/lib/judge";

describe("previewAbnormal（サーバーと同じ規則）", () => {
  it.each([
    [0.59, true],
    [0.6, false],
    [0.8, false],
    [0.81, true],
  ])("数値 %s は異常=%s（境界値は正常）", (v, expected) => {
    expect(previewAbnormal("Numeric", null, v, 0.6, 0.8)).toBe(expected);
  });

  it("false 選択は異常、テキストは判定しない", () => {
    expect(previewAbnormal("NormalAbnormal", false, null, null, null)).toBe(true);
    expect(previewAbnormal("DoneNotDone", true, null, null, null)).toBe(false);
    expect(previewAbnormal("Text", null, null, null, null)).toBe(false);
  });

  it("片側だけの基準", () => {
    expect(previewAbnormal("Numeric", null, 71, null, 70)).toBe(true);
    expect(previewAbnormal("Numeric", null, -5, null, 70)).toBe(false);
  });
});

describe("parseNumericInput", () => {
  it("全角・カンマを許容し、空は null、不正は NaN", () => {
    expect(parseNumericInput("０．７２")).toBe(0.72);
    expect(parseNumericInput("1,234.5")).toBe(1234.5);
    expect(parseNumericInput("  ")).toBeNull();
    expect(parseNumericInput("0.7.2")).toBeNaN();
    expect(parseNumericInput("abc")).toBeNaN();
  });
});

describe("gaugePosition", () => {
  it("範囲内は帯の内側、範囲外は外側", () => {
    const inside = gaugePosition(0.7, 0.6, 0.8);
    expect(inside.position).toBeGreaterThan(inside.low);
    expect(inside.position).toBeLessThan(inside.high);
    const above = gaugePosition(0.85, 0.6, 0.8);
    expect(above.position).toBeGreaterThan(above.high);
    expect(gaugePosition(99, 0.6, 0.8).position).toBe(1);
  });
});
