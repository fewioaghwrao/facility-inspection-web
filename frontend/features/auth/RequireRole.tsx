"use client";

import { usePathname, useRouter } from "next/navigation";
import { useEffect } from "react";
import type { Role } from "@/lib/api/types";
import { LoadingState } from "@/components/StateViews";
import { homePathFor, useAuth } from "./AuthProvider";

/**
 * 画面の表示制御（基本設計書 5.1）。権限の正はサーバーで、ここは導線を整えるだけ。
 * 未ログイン → ログイン画面へ（戻り先付き）。別ロール → 自分のトップへ。
 */
export function RequireRole({ role, children }: { role: Role; children: React.ReactNode }) {
  const { me } = useAuth();
  const router = useRouter();
  const pathname = usePathname();

  useEffect(() => {
    if (me === null) {
      router.replace(`/login?next=${encodeURIComponent(pathname)}`);
    } else if (me && me.role !== role) {
      router.replace(homePathFor(me.role));
    }
  }, [me, role, router, pathname]);

  if (!me || me.role !== role) return <LoadingState label="ログイン状態を確認しています" fullScreen />;
  return <>{children}</>;
}
