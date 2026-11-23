"use client";

import { usePathname, useRouter } from "next/navigation";
import { useId, useState } from "react";
import { useAuth } from "@/features/auth/AuthProvider";
import { roleLabels } from "@/lib/labels";
import { ConfirmDialog } from "./ConfirmDialog";
import { GuardedLink } from "./GuardedLink";
import { NavigationGuardProvider, useNavigationGuard } from "./NavigationGuard";

export interface NavItem {
  href: string;
  label: string;
  /** まだ画面がない項目は無効表示にする */
  disabled?: boolean;
  /** 前方一致で選択状態にしない（トップなど） */
  exact?: boolean;
}

/**
 * 共通シェル（WEB-COM-003）。PC はサイドバー、狭い画面はヘッダー＋ドロワー。
 */
export function AppShell(props: { title: string; nav: NavItem[]; children: React.ReactNode }) {
  return (
    <NavigationGuardProvider>
      <ShellInner {...props} />
    </NavigationGuardProvider>
  );
}

function ShellInner({ title, nav, children }: { title: string; nav: NavItem[]; children: React.ReactNode }) {
  const pathname = usePathname();
  const [open, setOpen] = useState(false);
  const drawerId = useId();

  return (
    <div className="min-h-dvh lg:grid lg:grid-cols-[15rem_minmax(0,1fr)]">
      <header className="sticky top-0 z-30 flex items-center gap-3 bg-sidebar px-4 py-2 text-white lg:hidden">
        <button
          type="button"
          className="btn btn-quiet -ml-2 text-white hover:!bg-white/10"
          aria-expanded={open}
          aria-controls={drawerId}
          onClick={() => setOpen((v) => !v)}
        >
          <span aria-hidden className="text-xl leading-none">≡</span>
          メニュー
        </button>
        <span className="font-bold">{title}</span>
      </header>

      <aside
        id={drawerId}
        className={`${open ? "block" : "hidden"} fixed inset-x-0 top-[60px] bottom-0 z-20 overflow-y-auto bg-sidebar text-white lg:static lg:block lg:min-h-dvh`}
      >
        {/* 項目を選んだらドロワーを閉じる */}
        <SidebarContent title={title} nav={nav} pathname={pathname} onNavigate={() => setOpen(false)} />
      </aside>

      <main className="mx-auto w-full max-w-6xl px-4 py-6 lg:px-8 lg:py-8">{children}</main>
    </div>
  );
}

function SidebarContent({
  title,
  nav,
  pathname,
  onNavigate,
}: {
  title: string;
  nav: NavItem[];
  pathname: string;
  onNavigate: () => void;
}) {
  const { me, logout } = useAuth();
  const { hasUnsaved, discardUnsaved } = useNavigationGuard();
  const router = useRouter();
  const [confirm, setConfirm] = useState<{ unsaved: boolean } | null>(null);
  const [busy, setBusy] = useState(false);

  async function onLogout() {
    setBusy(true);
    discardUnsaved();
    try {
      await logout();
    } catch {
      // サーバーに届かなくても、この端末の認証状態は消えている
    }
    // RequireRole も同じ先へ移動させるが、ガードのない画面のために明示しておく
    router.replace("/login?loggedOut=1");
  }

  return (
    <div className="flex h-full flex-col">
      <div className="hidden px-5 pt-6 pb-4 lg:block">
        <p className="text-lg font-bold">{title}</p>
      </div>
      <nav aria-label="メインメニュー" className="flex-1 px-3 py-2">
        <ul className="space-y-1">
          {nav.map((item) => {
            const active = item.exact ? pathname === item.href : pathname === item.href || pathname.startsWith(`${item.href}/`);
            if (item.disabled) {
              return (
                <li key={item.href}>
                  <span className="flex min-h-11 items-center justify-between rounded-md px-3 text-white/45" aria-disabled>
                    {item.label}
                    <span className="text-xs">準備中</span>
                  </span>
                </li>
              );
            }
            return (
              <li key={item.href}>
                <GuardedLink
                  href={item.href}
                  aria-current={active ? "page" : undefined}
                  onClick={onNavigate}
                  className={`flex min-h-11 items-center rounded-md border-l-4 px-3 ${
                    active ? "border-caution bg-white/10 font-bold" : "border-transparent hover:bg-white/5"
                  }`}
                >
                  {item.label}
                </GuardedLink>
              </li>
            );
          })}
        </ul>
      </nav>
      <div className="border-t border-white/15 px-5 py-4 text-sm">
        <p className="font-bold">{me?.displayName}</p>
        <p className="text-white/65">{me?.loginId}</p>
        <button
          type="button"
          className="btn mt-3 w-full border-white/40 bg-transparent text-white hover:!bg-white/10"
          onClick={() => setConfirm({ unsaved: hasUnsaved() })}
        >
          ログアウト
        </button>
      </div>

      <ConfirmDialog
        open={confirm !== null}
        title="ログアウトしますか？"
        confirmLabel={confirm?.unsaved ? "保存せずにログアウト" : "ログアウト"}
        cancelLabel={confirm?.unsaved ? "画面に戻る" : "やめる"}
        danger={confirm?.unsaved}
        busy={busy}
        busyLabel="ログアウトしています…"
        onConfirm={onLogout}
        onCancel={() => setConfirm(null)}
      >
        <span className="flex items-center gap-3 rounded-md border border-line bg-steel px-3 py-2 text-ink">
          <span aria-hidden className="grid h-10 w-10 shrink-0 place-items-center rounded-full bg-sidebar font-bold text-white">
            {me?.displayName.slice(0, 1)}
          </span>
          <span className="min-w-0">
            <span className="block font-bold">{me?.displayName}</span>
            <span className="block text-sm text-ink-muted">
              {me?.loginId}
              {me?.role && `・${roleLabels[me.role]}`}
            </span>
          </span>
        </span>
        {confirm?.unsaved ? (
          <span role="alert" className="mt-3 block rounded-md border border-danger bg-danger-soft px-3 py-2 font-bold text-danger">
            <span aria-hidden>⚠ </span>
            保存していない入力があります。ログアウトすると入力内容は失われます。
          </span>
        ) : (
          <span className="mt-3 block">共有の端末では、使い終わったら必ずログアウトしてください。</span>
        )}
      </ConfirmDialog>
    </div>
  );
}
