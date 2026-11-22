// Node.js のバージョン確認（npm run dev / build / test の前に実行される）。
// Tailwind CSS 4.3・Vitest 5 は require(ESM) に対応した Node.js 22.12 以上が必要。
// 古い Node.js だと globals.css の処理で「require() of ES Module ... magic-string」というエラーになる。
const [major, minor] = process.versions.node.split(".").map(Number);
const ok = major > 22 || (major === 22 && minor >= 12);
if (!ok) {
  console.error(
    [
      "",
      `Node.js ${process.versions.node} では動きません。Node.js 22.12 以上（22 LTS 推奨）に更新してください。`,
      "  確認： node -v",
      "  Windows： https://nodejs.org/ から 22 LTS をインストール（nvm-windows なら nvm install 22 && nvm use 22）",
      "  更新後は node_modules を削除して npm install し直してください。",
      "",
    ].join("\n"),
  );
  process.exit(1);
}
