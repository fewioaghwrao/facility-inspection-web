import { describe, expect, it } from "vitest";
import type { TemplateDetail } from "@/lib/api/types";
import { buildTemplateItems, emptyRow, inputTypePatch, moveRow, rangeLabel, toRows, type TemplateRow } from "./templateRows";

const row = (patch: Partial<TemplateRow>): TemplateRow => ({ ...emptyRow(patch.key ?? "k"), itemName: "項目", ...patch });

describe("buildTemplateItems（点検票の項目の検証と送信内容）", () => {
  it("画面の並び順を displayOrder にし、前後の空白を除き、空の任意欄は null にする", () => {
    const { items, errors } = buildTemplateItems([
      row({ key: "a", itemName: "  外観・異音 ", description: "  " }),
      row({ key: "b", itemName: "吐出圧力", inputType: "Numeric", min: "0.6", max: "0.8", unit: " MPa ", description: " 負荷運転中に測る " }),
    ]);
    expect(errors).toEqual({});
    expect(items).toEqual([
      { itemName: "外観・異音", inputType: "NormalAbnormal", unit: null, minimumValue: null, maximumValue: null, displayOrder: 0, isRequired: true, isActive: true, description: null },
      { itemName: "吐出圧力", inputType: "Numeric", unit: "MPa", minimumValue: 0.6, maximumValue: 0.8, displayOrder: 1, isRequired: true, isActive: true, description: "負荷運転中に測る" },
    ]);
  });

  it("桁区切り・全角の数字とマイナスも数値として受け付け、片方だけの基準も許す", () => {
    const { items, errors } = buildTemplateItems([
      row({ key: "a", inputType: "Numeric", min: "1,000", max: "" }),
      row({ key: "b", inputType: "Numeric", min: "", max: "－５" }),
      row({ key: "c", inputType: "Numeric", min: "", max: "", unit: "" }),
    ]);
    expect(errors).toEqual({});
    expect(items.map((i) => [i.minimumValue, i.maximumValue, i.unit])).toEqual([
      [1000, null, null],
      [null, -5, null],
      [null, null, null],
    ]);
  });

  it("下限と上限が同じ値は正しい（境界は正常）", () => {
    expect(buildTemplateItems([row({ inputType: "Numeric", min: "5", max: "5" })]).errors).toEqual({});
  });

  it("誤りを行ごとに返す：項目名なし／数値でない／下限＞上限", () => {
    const { errors } = buildTemplateItems([
      row({ key: "a", itemName: "   " }),
      row({ key: "b", inputType: "Numeric", min: "abc" }),
      row({ key: "c", inputType: "Numeric", max: "1e3" }),
      row({ key: "d", inputType: "Numeric", min: "0.9", max: "0.8" }),
      row({ key: "e", inputType: "Numeric", min: "0.6", max: "0.8" }),
    ]);
    expect(errors).toEqual({
      a: "項目名を入力してください。",
      b: "下限・上限は数値で入力してください。",
      c: "下限・上限は数値で入力してください。",
      d: "下限は上限以下にしてください。",
    });
  });

  it("項目名が空なら、数値の誤りより先に項目名を案内する", () => {
    expect(buildTemplateItems([row({ key: "a", itemName: "", inputType: "Numeric", min: "x" })]).errors.a).toBe("項目名を入力してください。");
  });

  it("数値以外の種別では、残っている単位・基準を送らない", () => {
    const [item] = buildTemplateItems([row({ inputType: "Text", unit: "MPa", min: "abc", max: "1" })]).items;
    expect(item).toMatchObject({ unit: null, minimumValue: null, maximumValue: null });
  });
});

describe("inputTypePatch", () => {
  it("数値以外に変えたら単位・下限・上限を消し、数値に変えたら残す", () => {
    expect(inputTypePatch("DoneNotDone")).toEqual({ inputType: "DoneNotDone", unit: "", min: "", max: "" });
    expect(inputTypePatch("Numeric")).toEqual({ inputType: "Numeric" });
  });
});

describe("moveRow", () => {
  it("上下に1つ動かし、端からは動かさない", () => {
    expect(moveRow(["a", "b", "c"], 2, -1)).toEqual(["a", "c", "b"]);
    expect(moveRow(["a", "b", "c"], 0, 1)).toEqual(["b", "a", "c"]);
    const rows = ["a", "b"];
    expect(moveRow(rows, 0, -1)).toBe(rows);
    expect(moveRow(rows, 1, 1)).toBe(rows);
  });
});

describe("toRows", () => {
  it("保存済みの項目を編集欄の文字列にする（null は空欄）", () => {
    const t = {
      items: [
        { id: "t1", itemName: "吐出圧力", inputType: "Numeric", unit: "MPa", minimumValue: 0.6, maximumValue: null, displayOrder: 0, isRequired: true, isActive: false, description: null },
      ],
    } as unknown as TemplateDetail;
    expect(toRows(t)).toEqual([
      { key: "t1", itemName: "吐出圧力", inputType: "Numeric", unit: "MPa", min: "0.6", max: "", isRequired: true, isActive: false, description: "" },
    ]);
  });
});

describe("rangeLabel", () => {
  it("基準の有無に応じた文言", () => {
    expect(rangeLabel(0.6, 0.8, "MPa")).toBe("0.6～0.8 MPa");
    expect(rangeLabel(10, null, "℃")).toBe("10 ℃ 以上");
    expect(rangeLabel(null, 80, "℃")).toBe("80 ℃ 以下");
    expect(rangeLabel(null, null, "mm")).toBe("（mm）");
    expect(rangeLabel(null, null, null)).toBe("（基準なし）");
  });
});
