import { fireEvent, render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { ApiError } from "@/lib/api/errors";
import { fieldError, FormDialog, nullIfBlank } from "./FormDialog";

describe("fieldError（サーバーの項目別エラー）", () => {
  const err = new ApiError({ status: 422, code: "validation_failed", errors: { ScheduledDate: ["当日以降を指定してください。"], "$.notes": ["長すぎます。", "改行を含められません。"] } });

  it("項目名の大文字小文字と先頭の $. を区別せずに取り出し、複数の文言はつなげる", () => {
    expect(fieldError(err, "scheduledDate")).toBe("当日以降を指定してください。");
    expect(fieldError(err, "notes")).toBe("長すぎます。 改行を含められません。");
  });
  it("該当しない項目・API 以外のエラー・エラーなしは undefined", () => {
    expect(fieldError(err, "equipmentId")).toBeUndefined();
    expect(fieldError(new Error("x"), "notes")).toBeUndefined();
    expect(fieldError(null, "notes")).toBeUndefined();
  });
});

describe("nullIfBlank", () => {
  it("空白だけなら null、それ以外は前後の空白を除く", () => {
    expect(nullIfBlank("   ")).toBeNull();
    expect(nullIfBlank(" 備考 ")).toBe("備考");
  });
});

describe("FormDialog", () => {
  const renderDialog = (props: Partial<React.ComponentProps<typeof FormDialog>> = {}) => {
    const onSubmit = vi.fn();
    const onClose = vi.fn();
    render(
      <FormDialog open title="予定を追加" submitLabel="予定を追加" onSubmit={onSubmit} onClose={onClose} {...props}>
        <input aria-label="備考" />
      </FormDialog>,
    );
    return { onSubmit, onClose, dialog: screen.getByRole("dialog", { name: "予定を追加", hidden: true }) as HTMLDialogElement };
  };

  it("送信とやめる、サーバーのエラーを先頭に表示する", () => {
    const { onSubmit, onClose, dialog } = renderDialog({ error: new ApiError({ status: 409, code: "duplicate", detail: "同じ日の予定があります。" }) });
    expect(dialog.open).toBe(true);
    expect(screen.getByRole("alert", { hidden: true }).textContent).toBe("同じ日の予定があります。");
    fireEvent.click(screen.getByRole("button", { name: "予定を追加", hidden: true }));
    expect(onSubmit).toHaveBeenCalledTimes(1);
    fireEvent.click(screen.getByRole("button", { name: "やめる", hidden: true }));
    expect(onClose).toHaveBeenCalledTimes(1);
  });

  it("送信中は二重送信できず、Esc でも閉じない", () => {
    const { onSubmit, onClose, dialog } = renderDialog({ busy: true });
    const submit = screen.getByRole("button", { name: "処理しています…", hidden: true }) as HTMLButtonElement;
    expect(submit.disabled).toBe(true);
    fireEvent.submit(submit.closest("form")!);
    fireEvent(dialog, new Event("cancel", { cancelable: true }));
    expect(onSubmit).not.toHaveBeenCalled();
    expect(onClose).not.toHaveBeenCalled();
  });

  it("送信中でなければ Esc で閉じる", () => {
    const { onClose, dialog } = renderDialog();
    fireEvent(dialog, new Event("cancel", { cancelable: true }));
    expect(onClose).toHaveBeenCalledTimes(1);
  });
});
