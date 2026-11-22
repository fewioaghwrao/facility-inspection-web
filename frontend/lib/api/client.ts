import { ApiError } from "./errors";
import type { Problem } from "./types";

/**
 * API クライアント。Cookie 認証（同一オリジン）＋ CSRF（X-CSRF-TOKEN）。
 * - 状態変更（POST/PUT/PATCH/DELETE）の前に /auth/csrf でトークンを取得してキャッシュする
 * - トークンはユーザーに紐づくため、ログイン・ログアウト後は resetCsrfToken() で捨てる
 * - csrf_invalid が返ったら1回だけトークンを取り直して再送する
 */
const BASE = "/api/v1";
const CSRF_HEADER = "X-CSRF-TOKEN";

let csrfToken: string | null = null;
let csrfPromise: Promise<string> | null = null;

export function resetCsrfToken() {
  csrfToken = null;
  csrfPromise = null;
}

async function getCsrfToken(force = false): Promise<string> {
  if (force) resetCsrfToken();
  if (csrfToken) return csrfToken;
  csrfPromise ??= (async () => {
    const res = await fetch(`${BASE}/auth/csrf`, { credentials: "same-origin", cache: "no-store" });
    if (!res.ok) throw await toError(res);
    const body = (await res.json()) as { token: string };
    csrfToken = body.token;
    return body.token;
  })();
  try {
    return await csrfPromise;
  } finally {
    csrfPromise = null;
  }
}

export interface RequestOptions {
  method?: "GET" | "POST" | "PUT" | "PATCH" | "DELETE";
  /** JSON 本文 */
  body?: unknown;
  /** multipart/form-data 本文（写真） */
  form?: FormData;
  query?: Record<string, string | number | boolean | null | undefined>;
  signal?: AbortSignal;
}

export function buildUrl(path: string, query?: RequestOptions["query"]) {
  const params = new URLSearchParams();
  for (const [key, value] of Object.entries(query ?? {})) {
    if (value !== undefined && value !== null && value !== "") params.set(key, String(value));
  }
  const qs = params.toString();
  return `${BASE}${path}${qs ? `?${qs}` : ""}`;
}

export async function apiRequest<T>(path: string, options: RequestOptions = {}): Promise<T> {
  const method = options.method ?? "GET";
  const unsafe = method !== "GET";

  for (let attempt = 0; ; attempt++) {
    const headers: Record<string, string> = { Accept: "application/json" };
    let body: BodyInit | undefined;
    if (options.form) {
      body = options.form; // Content-Type（boundary）はブラウザに任せる
    } else if (options.body !== undefined) {
      headers["Content-Type"] = "application/json";
      body = JSON.stringify(options.body);
    }
    if (unsafe) headers[CSRF_HEADER] = await getCsrfToken(attempt > 0);

    let res: Response;
    try {
      res = await fetch(buildUrl(path, options.query), {
        method,
        headers,
        body,
        credentials: "same-origin",
        cache: "no-store",
        signal: options.signal,
      });
    } catch (e) {
      if ((e as Error).name === "AbortError") throw e;
      throw new ApiError({ status: 0, code: "network_error" });
    }

    if (res.ok) {
      if (res.status === 204 || res.headers.get("content-length") === "0") return undefined as T;
      return (await res.json()) as T;
    }

    const error = await toError(res);
    if (unsafe && attempt === 0 && error.code === "csrf_invalid") continue;
    throw error;
  }
}

async function toError(res: Response): Promise<ApiError> {
  let problem: Problem = { status: res.status };
  try {
    const text = await res.text();
    if (text) problem = { status: res.status, ...(JSON.parse(text) as Partial<Problem>) };
  } catch {
    // 本文が JSON でない（プロキシのエラーなど）
  }
  if (!problem.code) {
    problem.code = res.status === 401 ? "unauthenticated" : res.status === 403 ? "forbidden" : res.status >= 500 ? "internal_error" : undefined;
  }
  return new ApiError(problem);
}
