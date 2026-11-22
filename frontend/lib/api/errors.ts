import type { Problem } from "./types";

export class ApiError extends Error {
  readonly status: number;
  readonly code: string;
  readonly fieldErrors: Record<string, string[]>;
  readonly traceId?: string;

  constructor(problem: Problem) {
    super(problem.detail ?? problem.title ?? `HTTP ${problem.status}`);
    this.name = "ApiError";
    this.status = problem.status;
    this.code = problem.code ?? "unknown";
    this.fieldErrors = problem.errors ?? {};
    this.traceId = problem.traceId;
  }

  get isStale() {
    return this.code === "stale_revision";
  }
}

/** 機械可読な code から利用者向けの文言を決める。サーバーの detail（日本語）があればそれを優先する。 */
const fallbackMessages: Record<string, string> = {
  unauthenticated: "ログインが必要です。",
  forbidden: "この操作を行う権限がありません。",
  not_found: "対象が見つかりません。",
  stale_revision: "他の端末で更新されています。最新の内容を読み込んでから操作してください。",
  invalid_transition: "現在の状態ではこの操作はできません。",
  validation_failed: "入力内容を確認してください。",
  rate_limited: "試行回数が多すぎます。しばらく待ってから再試行してください。",
  photo_too_large: "写真のサイズが大きすぎます。",
  network_error: "サーバーに接続できません。ネットワークを確認してください。",
  internal_error: "サーバーでエラーが発生しました。時間をおいて再試行してください。",
};

export function errorMessage(error: unknown): string {
  if (error instanceof ApiError) {
    const detail = error.message && !error.message.startsWith("HTTP ") ? error.message : null;
    return detail ?? fallbackMessages[error.code] ?? `エラーが発生しました（${error.status}）。`;
  }

  return fallbackMessages.network_error!;
}

export function isApiError(error: unknown, status?: number): error is ApiError {
  return error instanceof ApiError && (status === undefined || error.status === status);
}
