import { expect, type APIRequestContext, type Page } from "@playwright/test";

/** デモユーザーのパスワード（appsettings.Development.json の DemoSeed と同じ。環境変数で上書き可） */
export const passwords = {
  manager: process.env.E2E_MANAGER_PASSWORD ?? "Admin1234!",
  inspector: process.env.E2E_INSPECTOR_PASSWORD ?? "Inspector1234!",
};

/** 業務タイムゾーン（JST）の今日 yyyy-MM-dd */
export function todayJst(): string {
  return new Date(Date.now() + 9 * 60 * 60 * 1000).toISOString().slice(0, 10);
}

export function unique(prefix: string): string {
  return `${prefix}-${Math.random().toString(36).slice(2, 8)}`.toUpperCase();
}

/** API を管理者として呼ぶ（テストデータの準備用）。状態変更の前に CSRF トークンを取り直す。 */
export async function adminApi(request: APIRequestContext) {
  const csrf = async () => {
    const res = await request.get("/api/v1/auth/csrf");
    expect(res.ok()).toBeTruthy();
    return ((await res.json()) as { token: string }).token;
  };
  const login = await request.post("/api/v1/auth/login", {
    headers: { "X-CSRF-TOKEN": await csrf() },
    data: { loginId: "admin", password: passwords.manager },
  });
  expect(login.ok(), await login.text()).toBeTruthy();

  async function post<T>(url: string, data: unknown): Promise<T> {
    const res = await request.post(url, { headers: { "X-CSRF-TOKEN": await csrf() }, data });
    expect(res.ok(), `${url}: ${res.status()} ${await res.text()}`).toBeTruthy();
    return (await res.json()) as T;
  }
  async function get<T>(url: string): Promise<T> {
    const res = await request.get(url);
    expect(res.ok(), `${url}: ${res.status()} ${await res.text()}`).toBeTruthy();
    return (await res.json()) as T;
  }
  return { post, get };
}

/** 新しい設備を作り、今日・指定担当者の予定を作る（他のテスト・デモデータと混ざらないように）。 */
export async function arrangeTodaysInspection(request: APIRequestContext, inspectorLoginId = "inspector1") {
  const api = await adminApi(request);
  const code = unique("E2E");
  const site = await api.post<{ id: string }>("/api/v1/factory-sites", { code, name: "E2Eテスト工場" });
  const location = await api.post<{ id: string }>("/api/v1/locations", { factorySiteId: site.id, code: "L1", name: "E2E機械室" });
  const equipment = await api.post<{ id: string; equipmentCode: string; name: string }>("/api/v1/equipments", {
    locationId: location.id,
    equipmentCode: code,
    name: "E2Eコンプレッサー",
    equipmentType: "AirCompressor",
  });
  const templates = await api.get<{ items: { id: string }[] }>("/api/v1/templates?templateCode=AIR-COMPRESSOR-DAILY&activeOnly=true");
  const operators = await api.get<{ items: { id: string; loginId: string }[] }>(
    `/api/v1/operators?q=${inspectorLoginId}&role=Inspector`,
  );
  const inspector = operators.items.find((o) => o.loginId === inspectorLoginId);
  expect(inspector, `担当者 ${inspectorLoginId} が見つかりません`).toBeTruthy();
  const schedule = await api.post<{ id: string; inspectionId: string }>("/api/v1/schedules", {
    scheduledDate: todayJst(),
    equipmentId: equipment.id,
    inspectionTemplateId: templates.items[0]!.id,
    assignedOperatorId: inspector!.id,
  });
  return { equipmentCode: equipment.equipmentCode, scheduleId: schedule.id, inspectionId: schedule.inspectionId };
}

export async function login(page: Page, loginId: string, password: string) {
  await page.goto("/login");
  await page.locator("#loginId").fill(loginId);
  await page.locator("#password").fill(password);
  await page.getByRole("button", { name: "ログイン", exact: true }).click();
  await expect(page).toHaveURL(loginId === "admin" ? /\/admin$/ : /\/member$/);
}

/** サイドバーのログアウト → 確認ダイアログ → ログイン画面の案内まで */
export async function logout(page: Page, displayName: string) {
  await page.getByRole("button", { name: "ログアウト", exact: true }).click();
  const dialog = page.getByRole("dialog", { name: "ログアウトしますか？" });
  await expect(dialog).toContainText(displayName);
  await dialog.getByRole("button", { name: "ログアウト", exact: true }).click();
  await expect(page).toHaveURL(/\/login\?loggedOut=1$/);
  await expect(page.getByText("ログアウトしました。")).toBeVisible();
}
