import { fireEvent, render, screen } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { GuardedLink } from "./GuardedLink";
import { NavigationGuardProvider, useDirtyFlag, useNavigationGuard } from "./NavigationGuard";

function Form({ dirty }: { dirty: boolean }) {
  useDirtyFlag("form", dirty);
  return null;
}

function Probe({ onReady }: { onReady: (api: ReturnType<typeof useNavigationGuard>) => void }) {
  onReady(useNavigationGuard());
  return null;
}

function renderGuard(dirty: boolean) {
  let api!: ReturnType<typeof useNavigationGuard>;
  const view = render(
    <NavigationGuardProvider>
      <Form dirty={dirty} />
      <Probe onReady={(a) => (api = a)} />
      <GuardedLink href="/member">点検予定へ戻る</GuardedLink>
    </NavigationGuardProvider>,
  );
  return { api: () => api, ...view };
}

/** リンクのクリックが既定動作（移動）を止められたか */
const clickLink = () => !fireEvent.click(screen.getByRole("link", { name: "点検予定へ戻る" }));

afterEach(() => vi.restoreAllMocks());

describe("NavigationGuard / GuardedLink", () => {
  it("未保存が無ければ確認せずに移動する", () => {
    const confirm = vi.spyOn(window, "confirm");
    renderGuard(false);
    expect(clickLink()).toBe(false);
    expect(confirm).not.toHaveBeenCalled();
  });

  it("未保存があれば確認し、やめたら移動しない", () => {
    const confirm = vi.spyOn(window, "confirm").mockReturnValue(false);
    const { api } = renderGuard(true);
    expect(clickLink()).toBe(true);
    expect(confirm).toHaveBeenCalledWith(expect.stringContaining("保存していない入力があります"));
    expect(api().hasUnsaved()).toBe(true);
  });

  it("移動を選ぶと未保存の印を消して移動する", () => {
    vi.spyOn(window, "confirm").mockReturnValue(true);
    const { api } = renderGuard(true);
    expect(clickLink()).toBe(false);
    expect(api().hasUnsaved()).toBe(false);
  });

  it("フォームが画面から消えたら未保存の印も外れる", () => {
    let api!: ReturnType<typeof useNavigationGuard>;
    const tree = (withForm: boolean) => (
      <NavigationGuardProvider>
        {withForm && <Form dirty />}
        <Probe onReady={(a) => (api = a)} />
      </NavigationGuardProvider>
    );
    const { rerender } = render(tree(true));
    expect(api.hasUnsaved()).toBe(true);
    rerender(tree(false));
    expect(api.hasUnsaved()).toBe(false);
  });

  it("未保存があるとブラウザを閉じる前に警告する（beforeunload）", () => {
    renderGuard(true);
    const event = new Event("beforeunload", { cancelable: true });
    window.dispatchEvent(event);
    expect(event.defaultPrevented).toBe(true);
  });

  it("未保存が無ければブラウザを閉じても警告しない", () => {
    renderGuard(false);
    const event = new Event("beforeunload", { cancelable: true });
    window.dispatchEvent(event);
    expect(event.defaultPrevented).toBe(false);
  });
});
