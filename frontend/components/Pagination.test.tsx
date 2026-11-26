import { fireEvent, render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { Pagination } from "./Pagination";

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
