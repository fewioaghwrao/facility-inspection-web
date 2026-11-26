import { defineConfig, devices } from "@playwright/test";

/**
 * 画面の通しテスト（詳細設計書 15.4）。実際のバックエンド（デモデータ投入済み）に対して動かす。
 * - ローカル：バックエンドと `npm run dev`（または `npm start`）を起動した状態で `npm run e2e`
 * - CI：`npm run build` 後に、この設定が `npm start` でフロントを起動する
 * 点検の流れはデータを書き換えるため、テストごとに専用の設備・予定を API で作ってから画面を操作する。
 */
const baseURL = process.env.E2E_BASE_URL ?? "http://localhost:3000";

export default defineConfig({
  testDir: "e2e",
  // ログインや状態遷移を順に確かめるので直列に実行する
  fullyParallel: false,
  workers: 1,
  retries: process.env.CI ? 1 : 0,
  timeout: 60_000,
  expect: { timeout: 10_000 },
  reporter: process.env.CI ? [["list"], ["html", { open: "never" }]] : "list",
  use: {
    baseURL,
    locale: "ja-JP",
    timezoneId: "Asia/Tokyo",
    trace: "retain-on-failure",
    screenshot: "only-on-failure",
  },
  projects: [{ name: "desktop-chrome", use: { ...devices["Desktop Chrome"] } }],
  webServer: process.env.E2E_BASE_URL
    ? undefined
    : {
        command: "npm run start",
        url: `${baseURL}/login`,
        reuseExistingServer: !process.env.CI,
        timeout: 120_000,
      },
});
