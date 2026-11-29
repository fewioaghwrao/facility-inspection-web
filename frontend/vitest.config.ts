import { defineConfig } from "vitest/config";
import react from "@vitejs/plugin-react";
import { fileURLToPath } from "node:url";

export default defineConfig({
  plugins: [react()],
  resolve: { alias: { "@": fileURLToPath(new URL("./", import.meta.url)) } },
  test: {
    environment: "jsdom",
    // 単体・部品テストは対象ファイルの隣に置く（例：components/PasswordInput.test.tsx）。E2E は e2e/（Playwright）
    include: ["{app,components,features,lib}/**/*.test.{ts,tsx}"],
    setupFiles: ["./vitest.setup.ts"],
    // `npm run test:coverage` で網羅率を測る（CI ではジョブの概要と Artifacts に出す）。今は基準値で失敗させない
    coverage: {
      provider: "v8",
      include: ["{app,components,features,lib}/**/*.{ts,tsx}"],
      exclude: ["**/*.test.{ts,tsx}", "**/*.d.ts", "lib/api/types.ts"],
      reporter: ["text-summary", "html", "json-summary"],
      reportsDirectory: "./coverage",
    },
  },
});
