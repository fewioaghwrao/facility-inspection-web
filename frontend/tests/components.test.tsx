import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import { useState } from "react";
import { afterEach, beforeAll, describe, expect, it, vi } from "vitest";
import { ConfirmDialog } from "@/components/ConfirmDialog";
import { Pagination } from "@/components/Pagination";
import { PasswordInput } from "@/components/PasswordInput";
import { StatusBadge } from "@/components/StatusBadge";
import { ResultEditor } from "@/features/inspections/ResultEditor";
import type { ItemValue } from "@/features/inspections/values";
import type { InspectionResult } from "@/lib/api/types";
import { inspectionStatuses, statusMeta } from "@/lib/status";

// jsdom は <dialog> の showModal / close を持たないため、開閉だけ再現する
beforeAll(() => {
  const proto = HTMLDialogElement.prototype;
  if (!proto.showModal) {
    proto.showModal = function (this: HTMLDialogElement) {
      this.setAttribute("open", "");
    };
  }
  if (!proto.close) {
    proto.close = function (this: HTMLDialogElement) {
      this.removeAttribute("open");
    };
  }
});

afterEach(() => cleanup());

describe("PasswordInput", () => {
  function Harness() {
    const [value, setValue] = useState("");
    return (
      <>
        <label htmlFor="pw">パスワード</label>
        <PasswordInput id="pw" value={value} onChange={setValue} autoComplete="current-password" />
      </>
    );
  }

  it("既定は伏せ字で、ボタンで表示／非表示を切り替える", () => {
    render(<Harness />);
    const input = screen.getByLabelText("パスワード") as HTMLInputElement;
    const toggle = screen.getByRole("button", { name: "表示" });
    expect(input.type).toBe("password");
    expect(toggle.getAttribute("aria-pressed")).toBe("false");
    expect(toggle.getAttribute("aria-controls")).toBe("pw");

    fireEvent.change(input, { target: { value: "Admin1234!" } });
    fireEvent.click(toggle);
    expect(input.type).toBe("text");
    expect(input.value).toBe("Admin1234!");
    expect(screen.getByRole("button", { name: "隠す" }).getAttribute("aria-pressed")).toBe("true");

    fireEvent.click(screen.getByRole("button", { name: "隠す" }));
    expect(input.type).toBe("password");
  });

  it("切替ボタンはフォームを送信しない", () => {
    const onSubmit = vi.fn((e: React.FormEvent) => e.preventDefault());
    render(
      <form onSubmit={onSubmit}>
        <PasswordInput id="pw2" value="" onChange={() => {}} autoComplete="new-password" />
      </form>,
    );
    fireEvent.click(screen.getByRole("button", { name: "表示" }));
    expect(onSubmit).not.toHaveBeenCalled();
  });
});

describe("Pagination", () => {
  it("件数と範囲を表示し、端ではボタンを無効にする", () => {
    const onChange = vi.fn();
    const { rerender } = render(<Pagination page={1} pageSize={10} totalCount={23} onChange={onChange} />);
    expect(screen.getByText("23件中 1～10件")).toBeTruthy();
    expect(screen.getByText("1 / 3")).toBeTruthy();
    expect((screen.getByRole("button", { name: "前へ" }) as HTMLButtonElement).disabled).toBe(true);
    fireEvent.click(screen.getByRole("button", { name: "次へ" }));
    expect(onChange).toHaveBeenCalledWith(2);

    rerender(<Pagination page={3} pageSize={10} totalCount={23} onChange={onChange} />);
    expect(screen.getByText("23件中 21～23件")).toBeTruthy();
    expect((screen.getByRole("button", { name: "次へ" }) as HTMLButtonElement).disabled).toBe(true);
  });

  it("0件なら何も表示しない／読み込み中は両方とも押せない", () => {
    const { container, rerender } = render(<Pagination page={1} pageSize={10} totalCount={0} onChange={() => {}} />);
    expect(container.innerHTML).toBe("");

    rerender(<Pagination page={2} pageSize={10} totalCount={30} onChange={() => {}} disabled />);
    expect((screen.getByRole("button", { name: "前へ" }) as HTMLButtonElement).disabled).toBe(true);
    expect((screen.getByRole("button", { name: "次へ" }) as HTMLButtonElement).disabled).toBe(true);
  });
});

describe("StatusBadge", () => {
  it.each(inspectionStatuses)("%s は色だけでなく記号と文言で示す", (status) => {
    const { container } = render(<StatusBadge status={status} />);
    const meta = statusMeta[status];
    expect(container.textContent).toBe(meta.mark + meta.label);
    expect(container.querySelector('[aria-hidden="true"]')?.textContent).toBe(meta.mark);
  });

  it("状態ごとに文言と記号が重複しない", () => {
    const labels = inspectionStatuses.map((s) => statusMeta[s].label);
    const marks = inspectionStatuses.map((s) => statusMeta[s].mark);
    expect(new Set(labels).size).toBe(labels.length);
    expect(new Set(marks).size).toBe(marks.length);
  });
});

describe("ConfirmDialog", () => {
  it("開いている間だけ表示し、確定・取消を呼ぶ", () => {
    const onConfirm = vi.fn();
    const onCancel = vi.fn();
    const { rerender } = render(
      <ConfirmDialog open={false} title="ログアウトしますか？" confirmLabel="ログアウト" onConfirm={onConfirm} onCancel={onCancel} />,
    );
    const dialog = document.querySelector("dialog")!;
    expect(dialog.open).toBe(false);

    rerender(
      <ConfirmDialog open title="ログアウトしますか？" confirmLabel="ログアウト" onConfirm={onConfirm} onCancel={onCancel}>
        説明文
      </ConfirmDialog>,
    );
    expect(dialog.open).toBe(true);
    // タイトルでダイアログに名前が付く
    const titleId = dialog.getAttribute("aria-labelledby")!;
    expect(document.getElementById(titleId)?.textContent).toBe("ログアウトしますか？");

    fireEvent.click(screen.getByRole("button", { name: "ログアウト", hidden: true }));
    expect(onConfirm).toHaveBeenCalledTimes(1);
    fireEvent.click(screen.getByRole("button", { name: "やめる", hidden: true }));
    expect(onCancel).toHaveBeenCalledTimes(1);

    rerender(
      <ConfirmDialog open={false} title="ログアウトしますか？" confirmLabel="ログアウト" onConfirm={onConfirm} onCancel={onCancel} />,
    );
    expect(dialog.open).toBe(false);
  });

  it("処理中は確定ボタンの文言を変え、二重に押せない", () => {
    const onConfirm = vi.fn();
    render(
      <ConfirmDialog
        open
        busy
        busyLabel="ログアウトしています…"
        title="ログアウトしますか？"
        confirmLabel="ログアウト"
        onConfirm={onConfirm}
        onCancel={() => {}}
      />,
    );
    const busy = screen.getByRole("button", { name: "ログアウトしています…", hidden: true }) as HTMLButtonElement;
    expect(busy.disabled).toBe(true);
    fireEvent.click(busy);
    expect(onConfirm).not.toHaveBeenCalled();
  });

  it("同時に2つ開いても見出しの id が重ならない", () => {
    render(
      <>
        <ConfirmDialog open title="A" confirmLabel="OK" onConfirm={() => {}} onCancel={() => {}} />
        <ConfirmDialog open title="B" confirmLabel="OK" onConfirm={() => {}} onCancel={() => {}} />
      </>,
    );
    const ids = [...document.querySelectorAll("dialog")].map((d) => d.getAttribute("aria-labelledby"));
    expect(new Set(ids).size).toBe(2);
  });
});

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
