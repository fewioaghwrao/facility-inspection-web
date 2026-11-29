import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { Me } from "@/lib/api/types";
import { useDirtyFlag } from "./NavigationGuard";

const replace = vi.fn();
const logout = vi.fn();
const me: Me = { operatorId: "o1", loginId: "inspector1", displayName: "点検 太郎", role: "Inspector" };

vi.mock("next/navigation", () => ({ usePathname: () => "/member", useRouter: () => ({ replace, push: vi.fn() }) }));
vi.mock("@/features/auth/AuthProvider", () => ({ useAuth: () => ({ me, logout }) }));

const { AppShell } = await import("./AppShell");

/** 入力途中の画面の代わり（未保存の印だけ付ける） */
function Editing({ dirty }: { dirty: boolean }) {
  useDirtyFlag("test-form", dirty);
  return <p>入力画面</p>;
}

function renderShell(dirty = false) {
  render(
    <AppShell title="点検" nav={[{ href: "/member", label: "点検予定", exact: true }, { href: "/member/history", label: "履歴" }]}>
      <Editing dirty={dirty} />
    </AppShell>,
  );
}

const openLogout = () => {
  fireEvent.click(screen.getByRole("button", { name: "ログアウト" }));
  return screen.getByRole("dialog", { name: "ログアウトしますか？", hidden: true });
};

beforeEach(() => {
  replace.mockReset();
  logout.mockReset();
});

describe("AppShell", () => {
  it("今いるメニューに印を付け、ログイン中の人を表示する", () => {
    renderShell();
    expect(screen.getByRole("link", { name: "点検予定" }).getAttribute("aria-current")).toBe("page");
    expect(screen.getByRole("link", { name: "履歴" }).getAttribute("aria-current")).toBeNull();
    expect(screen.getAllByText("点検 太郎").length).toBeGreaterThan(0);
  });

  it("狭い画面のメニューボタンでドロワーを開閉する", () => {
    renderShell();
    const toggle = screen.getByRole("button", { name: /メニュー/ });
    expect(toggle.getAttribute("aria-expanded")).toBe("false");
    fireEvent.click(toggle);
    expect(toggle.getAttribute("aria-expanded")).toBe("true");
    // 項目を選ぶと閉じる
    fireEvent.click(screen.getByRole("link", { name: "履歴" }));
    expect(toggle.getAttribute("aria-expanded")).toBe("false");
  });

  it("ログアウトの確認：誰がログアウトするかを示し、確定でログイン画面へ", async () => {
    renderShell();
    logout.mockResolvedValue(undefined);
    const dialog = openLogout();
    expect(within(dialog).getByText("inspector1・点検担当者")).toBeTruthy();
    expect(within(dialog).getByText("共有の端末では、使い終わったら必ずログアウトしてください。")).toBeTruthy();
    expect(within(dialog).queryByRole("alert", { hidden: true })).toBeNull();

    fireEvent.click(within(dialog).getByRole("button", { name: "ログアウト", hidden: true }));
    await waitFor(() => expect(replace).toHaveBeenCalledWith("/login?loggedOut=1"));
    expect(logout).toHaveBeenCalledTimes(1);
  });

  it("未保存の入力があれば警告し、ボタンを「保存せずにログアウト」にする", () => {
    renderShell(true);
    const dialog = openLogout();
    expect(within(dialog).getByRole("alert", { hidden: true }).textContent).toContain("保存していない入力があります。");
    expect(within(dialog).getByRole("button", { name: "保存せずにログアウト", hidden: true })).toBeTruthy();

    fireEvent.click(within(dialog).getByRole("button", { name: "画面に戻る", hidden: true }));
    expect(logout).not.toHaveBeenCalled();
    expect((dialog as HTMLDialogElement).open).toBe(false);
  });

  it("サーバーに届かなくてもログイン画面へ進む", async () => {
    renderShell();
    logout.mockRejectedValue(new Error("network"));
    const dialog = openLogout();
    fireEvent.click(within(dialog).getByRole("button", { name: "ログアウト", hidden: true }));
    await waitFor(() => expect(replace).toHaveBeenCalledWith("/login?loggedOut=1"));
  });
});
