import type { MetadataRoute } from "next";

/** スマートフォンのホーム画面に追加したときの名前・アイコン（オフライン動作は初期対象外：要件定義書 9章） */
export default function manifest(): MetadataRoute.Manifest {
  return {
    name: "設備点検",
    short_name: "設備点検",
    description: "工場ユーティリティ設備の日常点検・承認・履歴管理",
    start_url: "/",
    display: "standalone",
    background_color: "#eef1f4",
    theme_color: "#22313f",
    lang: "ja",
    icons: [
      { src: "/icon.svg", sizes: "any", type: "image/svg+xml" },
      { src: "/apple-icon.png", sizes: "180x180", type: "image/png" },
    ],
  };
}
