"use client";

import { useRouter, useSearchParams } from "next/navigation";
import { Suspense, useEffect, useState } from "react";
import { errorMessage } from "@/lib/api/errors";
import { PasswordInput } from "@/components/PasswordInput";
import { homePathFor, useAuth } from "@/features/auth/AuthProvider";

function LoginForm() {
  const { me, login } = useAuth();
  const router = useRouter();
  const params = useSearchParams();
  const [loginId, setLoginId] = useState("");
  const [password, setPassword] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);

  // 戻り先は自サイト内のパスだけを許可する（オープンリダイレクト対策）
  const next = params.get("next");
  const safeNext = next && next.startsWith("/") && !next.startsWith("//") ? next : null;
  const loggedOut = params.get("loggedOut") === "1";

  useEffect(() => {
    if (me) router.replace(safeNext ?? homePathFor(me.role));
  }, [me, router, safeNext]);

  async function onSubmit(e: React.FormEvent) {
    e.preventDefault();
    setError(null);
    setSubmitting(true);
    try {
      const signedIn = await login(loginId.trim(), password);
      router.replace(safeNext ?? homePathFor(signedIn.role));
    } catch (err) {
      setError(errorMessage(err));
      setSubmitting(false);
    }
  }

  return (
    <form onSubmit={onSubmit} className="space-y-5" noValidate>
      {loggedOut && !error && (
        <p role="status" className="rounded-md border border-safe bg-safe-soft px-3 py-2 text-sm font-bold text-safe">
          <span aria-hidden>✓ </span>
          ログアウトしました。
        </p>
      )}
      <div>
        <label htmlFor="loginId" className="label">
          ログインID
        </label>
        <input
          id="loginId"
          className="field"
          autoComplete="username"
          autoCapitalize="none"
          spellCheck={false}
          value={loginId}
          onChange={(e) => setLoginId(e.target.value)}
          required
        />
      </div>
      <div>
        <label htmlFor="password" className="label">
          パスワード
        </label>
        <PasswordInput id="password" autoComplete="current-password" value={password} onChange={setPassword} required />
      </div>
      {error && (
        <p role="alert" className="rounded-md border border-danger bg-danger-soft px-3 py-2 text-sm font-bold text-danger">
          {error}
        </p>
      )}
      <button type="submit" className="btn btn-primary w-full" disabled={submitting || !loginId || !password}>
        {submitting ? "確認しています…" : "ログイン"}
      </button>
    </form>
  );
}

export default function LoginPage() {
  return (
    <main className="grid min-h-dvh md:grid-cols-[minmax(0,1fr)_minmax(0,28rem)]">
      {/* 左：配管識別帯をそのまま見せる。画面の印象はここだけで作り、フォーム側は静かにする */}
      <div aria-hidden className="hidden md:grid md:grid-rows-5">
        <div style={{ background: "var(--band-water)" }} />
        <div style={{ background: "var(--band-air)" }} />
        <div style={{ background: "var(--band-vent)" }} />
        <div style={{ background: "var(--band-dust)" }} />
        <div style={{ background: "var(--band-other)" }} />
      </div>
      <section className="flex flex-col justify-center bg-surface px-6 py-12 md:px-10">
        <h1 className="text-[1.75rem] leading-tight font-bold">設備点検</h1>
        <p className="mt-2 mb-8 text-ink-muted">担当の点検と、点検結果の確認・承認を行います。</p>
        <Suspense>
          <LoginForm />
        </Suspense>
      </section>
    </main>
  );
}
