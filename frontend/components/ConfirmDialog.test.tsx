import { fireEvent, render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { ConfirmDialog } from "./ConfirmDialog";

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
