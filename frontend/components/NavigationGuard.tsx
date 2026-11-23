"use client";

import { createContext, useCallback, useContext, useEffect, useMemo, useRef } from "react";

/**
 * 未保存変更の警告（WEB-MEM-010）。
 * - 画面内遷移：AppShell のリンクが confirmLeave() を通す。ログアウトは確認ダイアログの中で警告する
 * - ブラウザ離脱：beforeunload（文言はブラウザ既定。補助手段として使う：基本設計書 4.3）
 */
interface GuardApi {
  setDirty(key: string, dirty: boolean): void;
  confirmLeave(): boolean;
  /** 未保存の入力があるか（ログアウトの確認ダイアログで警告に使う） */
  hasUnsaved(): boolean;
  /** 未保存の入力を破棄してよいと確認できたときに呼ぶ */
  discardUnsaved(): void;
}

const GuardContext = createContext<GuardApi | null>(null);

export function NavigationGuardProvider({ children }: { children: React.ReactNode }) {
  const dirty = useRef(new Set<string>());

  useEffect(() => {
    const onBeforeUnload = (e: BeforeUnloadEvent) => {
      if (dirty.current.size > 0) e.preventDefault();
    };
    window.addEventListener("beforeunload", onBeforeUnload);
    return () => window.removeEventListener("beforeunload", onBeforeUnload);
  }, []);

  const setDirty = useCallback((key: string, value: boolean) => {
    if (value) dirty.current.add(key);
    else dirty.current.delete(key);
  }, []);

  const confirmLeave = useCallback(() => {
    if (dirty.current.size === 0) return true;
    const ok = window.confirm("保存していない入力があります。移動すると入力内容は失われます。移動しますか？");
    if (ok) dirty.current.clear();
    return ok;
  }, []);

  const hasUnsaved = useCallback(() => dirty.current.size > 0, []);
  const discardUnsaved = useCallback(() => dirty.current.clear(), []);

  const value = useMemo(() => ({ setDirty, confirmLeave, hasUnsaved, discardUnsaved }), [setDirty, confirmLeave, hasUnsaved, discardUnsaved]);
  return <GuardContext.Provider value={value}>{children}</GuardContext.Provider>;
}

export function useNavigationGuard() {
  const ctx = useContext(GuardContext);
  if (!ctx) throw new Error("NavigationGuardProvider の内側で使ってください。");
  return ctx;
}

/** フォームの未保存状態を登録する。 */
export function useDirtyFlag(key: string, isDirty: boolean) {
  const { setDirty } = useNavigationGuard();
  useEffect(() => {
    setDirty(key, isDirty);
    return () => setDirty(key, false);
  }, [key, isDirty, setDirty]);
}
