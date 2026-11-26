import { cleanup, render, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { Me } from "@/lib/api/types";

// 画面遷移と認証状態はモックにして、RequireRole の振り分けだけを確かめる
const replace = vi.fn();
let auth: { me: Me | null | undefined; signedOutByUser: boolean };

vi.mock("next/navigation", () => ({
  useRouter: () => ({ replace }),
  usePathname: () => "/member/inspections/abc",
}));
vi.mock("@/features/auth/AuthProvider", () => ({
  useAuth: () => auth,
  homePathFor: (role: string | null) => (role === "MaintenanceManager" ? "/admin" : "/member"),
}));

const { RequireRole } = await import("@/features/auth/RequireRole");

const inspector: Me = { operatorId: "o1", loginId: "inspector1", displayName: "点検 太郎", role: "Inspector" };

beforeEach(() => replace.mockReset());
afterEach(() => cleanup());

describe("RequireRole", () => {
  it("同じロールなら中身を表示し、移動しない", () => {
    auth = { me: inspector, signedOutByUser: false };
    render(<RequireRole role="Inspector">点検画面</RequireRole>);
    expect(screen.getByText("点検画面")).toBeTruthy();
    expect(replace).not.toHaveBeenCalled();
  });

  it("セッション切れは戻り先付きでログイン画面へ", () => {
    auth = { me: null, signedOutByUser: false };
    render(<RequireRole role="Inspector">点検画面</RequireRole>);
    expect(screen.queryByText("点検画面")).toBeNull();
    expect(replace).toHaveBeenCalledWith("/login?next=%2Fmember%2Finspections%2Fabc");
  });

  it("自分でログアウトしたときは「ログアウトしました」付きでログイン画面へ（戻り先なし）", () => {
    auth = { me: null, signedOutByUser: true };
    render(<RequireRole role="Inspector">点検画面</RequireRole>);
    expect(replace).toHaveBeenCalledWith("/login?loggedOut=1");
  });

  it("別のロールは自分のトップへ戻す", () => {
    auth = { me: inspector, signedOutByUser: false };
    render(<RequireRole role="MaintenanceManager">管理画面</RequireRole>);
    expect(screen.queryByText("管理画面")).toBeNull();
    expect(replace).toHaveBeenCalledWith("/member");
  });

  it("確認中（me が未取得）は何もせず読み込み表示", () => {
    auth = { me: undefined, signedOutByUser: false };
    render(<RequireRole role="Inspector">点検画面</RequireRole>);
    expect(replace).not.toHaveBeenCalled();
    expect(screen.getByText("ログイン状態を確認しています")).toBeTruthy();
  });
});
