// Vitest の網羅率（coverage/coverage-summary.json）を Markdown の表にして出力する（CI のジョブ概要用）
import { existsSync, readFileSync } from "node:fs";

const file = new URL("../coverage/coverage-summary.json", import.meta.url);
if (!existsSync(file)) {
  console.log("### Frontend 網羅率（Vitest）\n\n網羅率のファイルがありません（テストが途中で失敗した可能性があります）。");
  process.exit(0);
}

const { total } = JSON.parse(readFileSync(file, "utf8"));
const rows = [
  ["行", total.lines],
  ["命令", total.statements],
  ["分岐", total.branches],
  ["関数", total.functions],
].map(([name, m]) => `| ${name} | ${m.pct}% | ${m.covered} / ${m.total} |`);

console.log(["### Frontend 網羅率（Vitest）", "", "| 指標 | 割合 | 件数 |", "|---|---|---|", ...rows].join("\n"));
