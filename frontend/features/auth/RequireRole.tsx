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
  const { me, signedOutByUser } = useAuth();
  const router = useRouter();
  const pathname = usePathname();

  useEffect(() => {
    if (me === null) {
      // 自分でログアウトしたときは戻り先を付けず「ログアウトしました」を出す。セッション切れは元の画面へ戻れるようにする
      router.replace(signedOutByUser ? "/login?loggedOut=1" : `/login?next=${encodeURIComponent(pathname)}`);
    } else if (me && me.role !== role) {
      router.replace(homePathFor(me.role));
    }
  }, [me, role, router, pathname, signedOutByUser]);

  if (!me || me.role !== role) return <LoadingState label="ログイン状態を確認しています" fullScreen />;
  return <>{children}</>;
}
