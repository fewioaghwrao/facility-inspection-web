import type { NextConfig } from "next";

// ローカル開発では Next.js が /api/v1 と /health を ASP.NET Core API へ中継する。
// ブラウザから見て同一オリジンになるため、Cookie 認証・CSRF をそのまま使える（基本設計書 2.1）。
// 本番は Nginx が同じ経路を振り分ける想定なので、API_ORIGIN を設定しなければ中継しない。
const apiOrigin = process.env.API_ORIGIN;

const nextConfig: NextConfig = {
  reactStrictMode: true,
  poweredByHeader: false,
  async rewrites() {
    if (!apiOrigin) return [];
    return [
      { source: "/api/v1/:path*", destination: `${apiOrigin}/api/v1/:path*` },
      { source: "/health/:path*", destination: `${apiOrigin}/health/:path*` },
    ];
  },
  async headers() {
    return [
      {
        source: "/:path*",
        headers: [
          { key: "X-Content-Type-Options", value: "nosniff" },
          { key: "Referrer-Policy", value: "same-origin" },
          { key: "X-Frame-Options", value: "DENY" },
        ],
      },
    ];
  },
};

export default nextConfig;
