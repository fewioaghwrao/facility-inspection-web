import { fireEvent, render, screen } from "@testing-library/react";
import { useState } from "react";
import { describe, expect, it } from "vitest";
import type { InspectionResult } from "@/lib/api/types";
import { ResultEditor } from "./ResultEditor";
import type { ItemValue } from "./values";

describe("ResultEditor", () => {
  const base: InspectionResult = {
    id: "r1",
    templateItemId: "t1",
    displayOrder: 1,
    itemName: "吐出圧力",
    inputType: "Numeric",
    unit: "MPa",
    minimumValue: 0.6,
    maximumValue: 0.8,
    isRequired: true,
    checkValue: null,
    numericValue: null,
    textValue: null,
    isAbnormal: false,
    comment: null,
    photos: [],
  };
  const empty: ItemValue = { check: null, numeric: "", text: "", comment: "" };

  function Harness({ result, initial = empty, readOnly = false }: { result: InspectionResult; initial?: ItemValue; readOnly?: boolean }) {
    const [value, setValue] = useState(initial);
    return <ResultEditor result={result} value={value} onChange={setValue} readOnly={readOnly} />;
  }

  it("数値が基準外なら入力中に「異常」を示す（境界値は正常）", () => {
    render(<Harness result={base} />);
    const input = screen.getByRole("textbox", { name: "吐出圧力" }) as HTMLInputElement;
    expect(screen.getByText(/基準/).textContent).toContain("0.6～0.8");

    fireEvent.change(input, { target: { value: "0.8" } });
    expect(screen.queryByText("異常")).toBeNull();
    fireEvent.change(input, { target: { value: "0.81" } });
    expect(screen.getByText("異常")).toBeTruthy();
    fireEvent.change(input, { target: { value: "0.6" } });
    expect(screen.queryByText("異常")).toBeNull();
    fireEvent.change(input, { target: { value: "0.59" } });
    expect(screen.getByText("異常")).toBeTruthy();
  });

  it("数値として読めない入力は aria-invalid にする", () => {
    render(<Harness result={base} />);
    const input = screen.getByRole("textbox", { name: "吐出圧力" });
    fireEvent.change(input, { target: { value: "abc" } });
    expect(input.getAttribute("aria-invalid")).toBe("true");
    fireEvent.change(input, { target: { value: "0.7" } });
    expect(input.getAttribute("aria-invalid")).toBe("false");
  });

  it("正常／異常は選択式で、もう一度押すと選択を外せる", () => {
    render(<Harness result={{ ...base, itemName: "外観・異音", inputType: "NormalAbnormal", unit: null, minimumValue: null, maximumValue: null }} />);
    const normal = screen.getByRole("radio", { name: "正常" });
    const bad = screen.getByRole("radio", { name: "異常" });

    fireEvent.click(bad);
    expect(bad.getAttribute("aria-checked")).toBe("true");
    expect(normal.getAttribute("aria-checked")).toBe("false");
    expect(screen.getAllByText("異常").length).toBe(2); // 選択肢＋異常の表示

    fireEvent.click(bad);
    expect(bad.getAttribute("aria-checked")).toBe("false");
  });

  it("コメント欄は「コメントを書く」で開き、閲覧のみでは入力できない", () => {
    const { unmount } = render(<Harness result={base} />);
    fireEvent.click(screen.getByRole("button", { name: "コメントを書く" }));
    expect(screen.getByLabelText("コメント")).toBeTruthy();
    unmount();

    render(<Harness result={base} readOnly initial={{ ...empty, numeric: "0.7" }} />);
    expect(screen.queryByRole("button", { name: "コメントを書く" })).toBeNull();
    expect((screen.getByRole("textbox", { name: "吐出圧力" }) as HTMLInputElement).readOnly).toBe(true);
  });
});
