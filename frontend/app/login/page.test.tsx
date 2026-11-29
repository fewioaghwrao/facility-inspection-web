import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { ApiError } from "@/lib/api/errors";
import type { Me } from "@/lib/api/types";

const replace = vi.fn();
const login = vi.fn();
let search = new URLSearchParams();
let me: Me | null = null;

vi.mock("next/navigation", () => ({ useRouter: () => ({ replace, push: vi.fn() }), useSearchParams: () => search }));
vi.mock("@/features/auth/AuthProvider", () => ({
  useAuth: () => ({ me, login }),
  homePathFor: (role: string | null) => (role === "MaintenanceManager" ? "/admin" : "/member"),
}));

const { default: LoginPage } = await import("./page");

const manager: Me = { operatorId: "o0", loginId: "admin", displayName: "保全 管理者", role: "MaintenanceManager" };

function fill(loginId: string, password: string) {
  fireEvent.change(screen.getByLabelText("ログインID"), { target: { value: loginId } });
  fireEvent.change(screen.getByLabelText("パスワード"), { target: { value: password } });
}

beforeEach(() => {
  replace.mockReset();
  login.mockReset();
  search = new URLSearchParams();
  me = null;
});

describe("ログイン画面", () => {
  it("両方入力するまで送信できず、ログインIDの前後の空白は除いて送る", async () => {
    render(<LoginPage />);
    const submit = screen.getByRole("button", { name: "ログイン" }) as HTMLButtonElement;
    expect(submit.disabled).toBe(true);
    fill("  admin ", "Admin1234!");
    expect(submit.disabled).toBe(false);

    login.mockResolvedValue(manager);
    fireEvent.click(submit);
    await waitFor(() => expect(replace).toHaveBeenCalledWith("/admin"));
    expect(login).toHaveBeenCalledWith("admin", "Admin1234!");
  });

  it("失敗したらサーバーの案内を表示し、もう一度送信できる", async () => {
    render(<LoginPage />);
    fill("admin", "wrong-pass");
    login.mockRejectedValue(new ApiError({ status: 401, code: "unauthenticated", detail: "ログインIDまたはパスワードが正しくありません。" }));
    fireEvent.click(screen.getByRole("button", { name: "ログイン" }));

    expect((await screen.findByRole("alert")).textContent).toBe("ログインIDまたはパスワードが正しくありません。");
    expect((screen.getByRole("button", { name: "ログイン" }) as HTMLButtonElement).disabled).toBe(false);
    expect(replace).not.toHaveBeenCalled();
  });

  it("戻り先は自サイト内のパスだけ使う（外部サイトへは飛ばさない）", async () => {
    search = new URLSearchParams({ next: "/member/inspections/abc" });
    const { unmount } = render(<LoginPage />);
    fill("inspector1", "Inspector1234!");
    login.mockResolvedValue({ ...manager, role: "Inspector" });
    fireEvent.click(screen.getByRole("button", { name: "ログイン" }));
    await waitFor(() => expect(replace).toHaveBeenCalledWith("/member/inspections/abc"));
    unmount();

    replace.mockReset();
    search = new URLSearchParams({ next: "//evil.example.com/" });
    render(<LoginPage />);
    fill("inspector1", "Inspector1234!");
    fireEvent.click(screen.getByRole("button", { name: "ログイン" }));
    await waitFor(() => expect(replace).toHaveBeenCalledWith("/member"));
  });

  it("ログアウト直後は完了の案内を出す", () => {
    search = new URLSearchParams({ loggedOut: "1" });
    render(<LoginPage />);
    expect(screen.getByRole("status").textContent).toContain("ログアウトしました。");
  });

  it("ログイン済みで開いたら自分のトップへ移る", async () => {
    me = manager;
    render(<LoginPage />);
    await waitFor(() => expect(replace).toHaveBeenCalledWith("/admin"));
  });
});
