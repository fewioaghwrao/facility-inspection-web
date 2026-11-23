"use client";

import { useQuery, useQueryClient } from "@tanstack/react-query";
import { createContext, useCallback, useContext, useMemo, useState } from "react";
import { authApi } from "@/lib/api/endpoints";
import { isApiError } from "@/lib/api/errors";
import type { Me, Role } from "@/lib/api/types";

export const ME_QUERY_KEY = ["auth", "me"] as const;

interface AuthState {
  /** undefined＝確認中、null＝未ログイン */
  me: Me | null | undefined;
  login(loginId: string, password: string): Promise<Me>;
  logout(): Promise<void>;
  /** 利用者が自分でログアウトした直後か（セッション切れと区別して、ログイン画面の案内を変える） */
  signedOutByUser: boolean;
}

const AuthContext = createContext<AuthState | null>(null);

export function homePathFor(role: Role | null | undefined) {
  return role === "MaintenanceManager" ? "/admin" : "/member";
}

export function AuthProvider({ children }: { children: React.ReactNode }) {
  const queryClient = useQueryClient();
  const { data } = useQuery({
    queryKey: ME_QUERY_KEY,
    queryFn: async () => {
      try {
        return await authApi.me();
      } catch (e) {
        if (isApiError(e, 401)) return null;
        throw e;
      }
    },
    staleTime: 60_000,
  });
  const [signedOutByUser, setSignedOutByUser] = useState(false);

  const login = useCallback(
    async (loginId: string, password: string) => {
      const me = await authApi.login(loginId, password);
      setSignedOutByUser(false);
      // 前の利用者のデータを残さない（認証状態のクエリは購読中なので消さずに更新する）
      queryClient.removeQueries({ predicate: (q) => q.queryKey[0] !== ME_QUERY_KEY[0] });
      queryClient.setQueryData(ME_QUERY_KEY, me);
      return me;
    },
    [queryClient],
  );

  const logout = useCallback(async () => {
    setSignedOutByUser(true);
    try {
      await authApi.logout();
    } finally {
      queryClient.removeQueries({ predicate: (q) => q.queryKey[0] !== ME_QUERY_KEY[0] });
      queryClient.setQueryData(ME_QUERY_KEY, null);
    }
  }, [queryClient]);

  const value = useMemo<AuthState>(() => ({ me: data, login, logout, signedOutByUser }), [data, login, logout, signedOutByUser]);
  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

export function useAuth() {
  const ctx = useContext(AuthContext);
  if (!ctx) throw new Error("useAuth は AuthProvider の内側で使ってください。");
  return ctx;
}
