import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { apiRequest, buildUrl, resetCsrfToken } from "@/lib/api/client";
import { ApiError, errorMessage } from "@/lib/api/errors";

function json(status: number, body: unknown) {
  return new Response(JSON.stringify(body), { status, headers: { "Content-Type": "application/json" } });
}

describe("apiRequest", () => {
  const fetchMock = vi.fn<typeof fetch>();

  beforeEach(() => {
    resetCsrfToken();
    fetchMock.mockReset();
    vi.stubGlobal("fetch", fetchMock);
  });
  afterEach(() => vi.unstubAllGlobals());

  it("GET には CSRF トークンを付けない", async () => {
    fetchMock.mockResolvedValueOnce(json(200, { ok: true }));
    await apiRequest("/auth/me");
    expect(fetchMock).toHaveBeenCalledTimes(1);
    const init = fetchMock.mock.calls[0]![1]!;
    expect((init.headers as Record<string, string>)["X-CSRF-TOKEN"]).toBeUndefined();
    expect(init.credentials).toBe("same-origin");
  });

  it("状態変更の前に CSRF トークンを取得し、以降は再利用する", async () => {
    fetchMock
      .mockResolvedValueOnce(json(200, { token: "t1", headerName: "X-CSRF-TOKEN" }))
      .mockResolvedValueOnce(json(200, { a: 1 }))
      .mockResolvedValueOnce(json(200, { a: 2 }));
    await apiRequest("/x", { method: "POST", body: { v: 1 } });
    await apiRequest("/y", { method: "PUT", body: { v: 2 } });
    expect(fetchMock.mock.calls.map((c) => c[0])).toEqual(["/api/v1/auth/csrf", "/api/v1/x", "/api/v1/y"]);
    expect((fetchMock.mock.calls[2]![1]!.headers as Record<string, string>)["X-CSRF-TOKEN"]).toBe("t1");
  });

  it("csrf_invalid なら1回だけトークンを取り直して再送する", async () => {
    fetchMock
      .mockResolvedValueOnce(json(200, { token: "old" }))
      .mockResolvedValueOnce(json(400, { status: 400, code: "csrf_invalid" }))
      .mockResolvedValueOnce(json(200, { token: "new" }))
      .mockResolvedValueOnce(json(200, { done: true }));
    const result = await apiRequest<{ done: boolean }>("/z", { method: "POST" });
    expect(result.done).toBe(true);
    expect((fetchMock.mock.calls[3]![1]!.headers as Record<string, string>)["X-CSRF-TOKEN"]).toBe("new");
  });

  it("ProblemDetails を ApiError に変換する", async () => {
    fetchMock.mockResolvedValueOnce(json(200, { token: "t" })).mockResolvedValueOnce(
      json(409, { status: 409, code: "stale_revision", detail: "他の端末で更新されています。" }),
    );
    const error = (await apiRequest("/w", { method: "PUT", body: {} }).catch((e: unknown) => e)) as ApiError;
    expect(error).toBeInstanceOf(ApiError);
    expect(error.status).toBe(409);
    expect(error.isStale).toBe(true);
    expect(errorMessage(error)).toBe("他の端末で更新されています。");
  });

  it("通信できないときは network_error", async () => {
    fetchMock.mockRejectedValueOnce(new TypeError("Failed to fetch"));
    const error = (await apiRequest("/v").catch((e: unknown) => e)) as ApiError;
    expect(error.code).toBe("network_error");
    expect(errorMessage(error)).toContain("接続できません");
  });

  it("空のクエリ値は送らない", () => {
    expect(buildUrl("/s", { from: "2026-11-01", to: undefined, status: "", page: 1 })).toBe("/api/v1/s?from=2026-11-01&page=1");
  });
});
