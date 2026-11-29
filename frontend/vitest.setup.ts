import { cleanup } from "@testing-library/react";
import { createElement } from "react";
import { afterEach, vi } from "vitest";

// 部品テストの共通準備（vitest.config.ts の setupFiles）

// テストごとに描画した部品を片付ける（vitest の globals を使っていないため手動で登録）
afterEach(() => cleanup());

// jsdom は <dialog> の showModal / close を持たないため、開閉だけ再現する
const dialog = HTMLDialogElement.prototype;
if (!dialog.showModal) {
  dialog.showModal = function (this: HTMLDialogElement) {
    this.setAttribute("open", "");
  };
}
if (!dialog.close) {
  dialog.close = function (this: HTMLDialogElement) {
    this.removeAttribute("open");
  };
}

// next/link は App Router の文脈が無いと動かないため、テストでは普通の <a> にする
vi.mock("next/link", () => ({
  default: ({ href, children, ...rest }: { href: string; children: React.ReactNode } & Record<string, unknown>) =>
    createElement("a", { href, ...rest }, children),
}));
