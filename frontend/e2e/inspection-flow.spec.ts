import { expect, test, type Page } from "@playwright/test";
import { arrangeTodaysInspection, login, logout, passwords } from "./support";

/** 点検画面の項目（section）。見出しが名前になっている。異常の表示は「▲異常」なので部分一致で探す */
const item = (page: Page, name: string) => page.getByRole("region", { name });

test("点検担当が入力・完了し、管理者が差戻し → 修正 → 承認する", async ({ page, request }) => {
  const { equipmentCode, inspectionId } = await arrangeTodaysInspection(request);

  // ── 点検担当：今日の予定から開始（確認ダイアログあり） ──
  await login(page, "inspector1", passwords.inspector);
  const card = page.locator("article", { hasText: equipmentCode });
  await card.getByRole("button", { name: "点検を開始" }).click();
  await page.getByRole("dialog", { name: "点検を開始しますか？" }).getByRole("button", { name: "開始する" }).click();
  await expect(page).toHaveURL(new RegExp(`/member/inspections/${inspectionId}$`));

  // 入力：吐出圧力 0.85 は基準（0.60～0.80）外なので入力中に「異常」が出る
  await item(page, "外観・異音").getByRole("radio", { name: "正常", exact: true }).click();
  await item(page, "吐出圧力").getByRole("textbox", { name: "吐出圧力" }).fill("0.85");
  await expect(item(page, "吐出圧力").getByText("異常")).toBeVisible();
  await item(page, "ドレン排出").getByRole("radio", { name: "実施", exact: true }).click();

  await page.getByRole("button", { name: "完了する" }).click();
  await page.getByRole("dialog", { name: "点検を完了しますか？" }).getByRole("button", { name: "完了する" }).click();
  await expect(page.getByText("点検を完了しました。管理者の承認を待っています。")).toBeVisible();
  await logout(page, "点検 太郎");

  // ── 管理者：異常を確認して差戻し ──
  await login(page, "admin", passwords.manager);
  await page.goto(`/admin/approvals/${inspectionId}`);
  await expect(page.getByText("異常が 1 件あります。")).toBeVisible();
  await page.getByRole("button", { name: "差し戻す" }).click();
  const returnDialog = page.getByRole("dialog", { name: "差戻し" });
  await returnDialog.getByLabel("差戻し理由").fill("吐出圧力を負荷運転中に再測定してください。");
  await returnDialog.getByRole("button", { name: "差し戻す" }).click();
  await expect(page.getByText(/差し戻しました。/)).toBeVisible();
  await logout(page, "保全 管理者");

  // ── 点検担当：差戻し理由を見て修正し、再度完了 ──
  await login(page, "inspector1", passwords.inspector);
  await page.goto(`/member/inspections/${inspectionId}`);
  await expect(page.getByText("吐出圧力を負荷運転中に再測定してください。")).toBeVisible();
  await page.getByRole("button", { name: "再開して修正" }).click();
  await item(page, "吐出圧力").getByRole("textbox", { name: "吐出圧力" }).fill("0.72");
  await expect(item(page, "吐出圧力").getByText("異常")).toHaveCount(0);
  await page.getByRole("button", { name: "完了する" }).click();
  await page.getByRole("dialog", { name: "点検を完了しますか？" }).getByRole("button", { name: "完了する" }).click();
  await expect(page.getByText("点検を完了しました。管理者の承認を待っています。")).toBeVisible();
  await logout(page, "点検 太郎");

  // ── 管理者：承認 ──
  await login(page, "admin", passwords.manager);
  await page.goto(`/admin/approvals/${inspectionId}`);
  await expect(page.getByText(/異常が \d+ 件あります/)).toHaveCount(0);
  await page.getByRole("button", { name: "承認する" }).click();
  await page.getByRole("dialog", { name: "この点検を承認しますか？" }).getByRole("button", { name: "承認する" }).click();
  await expect(page.getByText("承認しました。")).toBeVisible();
  await expect(page.getByText("承認済み").first()).toBeVisible();
});

test("誤って開始した点検は、何も入力していなければ取り消せる", async ({ page, request }) => {
  const { equipmentCode } = await arrangeTodaysInspection(request);
  await login(page, "inspector1", passwords.inspector);

  const card = page.locator("article", { hasText: equipmentCode });
  await card.getByRole("button", { name: "点検を開始" }).click();
  await page.getByRole("dialog", { name: "点検を開始しますか？" }).getByRole("button", { name: "開始する" }).click();
  await expect(page).toHaveURL(/\/member\/inspections\//);

  await page.getByRole("button", { name: "開始を取り消す" }).click();
  await page.getByRole("dialog", { name: "開始を取り消しますか？" }).getByRole("button", { name: "取り消す" }).click();
  await expect(page).toHaveURL(/\/member$/);
  await expect(page.locator("article", { hasText: equipmentCode }).getByRole("button", { name: "点検を開始" })).toBeVisible();
});

test("ログイン失敗は共通の案内、パスワードは表示を切り替えられる", async ({ page }) => {
  await page.goto("/login");
  await page.locator("#loginId").fill("inspector1");
  await page.locator("#password").fill("wrong-password-0");
  await expect(page.locator("#password")).toHaveAttribute("type", "password");
  await page.getByRole("button", { name: "表示" }).click();
  await expect(page.locator("#password")).toHaveAttribute("type", "text");
  await page.getByRole("button", { name: "ログイン", exact: true }).click();
  await expect(page.getByRole("alert").filter({ hasText: "ログインIDまたはパスワードが正しくありません。" })).toBeVisible();
  await expect(page).toHaveURL(/\/login/);
});
