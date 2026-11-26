import { fireEvent, render, screen } from "@testing-library/react";
import { useState } from "react";
import { describe, expect, it, vi } from "vitest";
import { PasswordInput } from "./PasswordInput";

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
