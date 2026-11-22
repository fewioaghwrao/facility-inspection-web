"use client";

import { AppShell, type NavItem } from "@/components/AppShell";
import { RequireRole } from "@/features/auth/RequireRole";

// 基本設計書 4.1 の画面一覧（承認・差戻し詳細は承認待ちから、点検詳細は実施状況・異常から開く）
const nav: NavItem[] = [
  { href: "/admin", label: "ダッシュボード", exact: true },
  { href: "/admin/inspections", label: "点検実施状況" },
  { href: "/admin/approvals", label: "承認待ち" },
  { href: "/admin/not-started", label: "未実施" },
  { href: "/admin/abnormal", label: "異常" },
  { href: "/admin/schedules", label: "予定管理" },
  { href: "/admin/equipments", label: "設備台帳" },
  { href: "/admin/templates", label: "点検票" },
  { href: "/admin/operators", label: "担当者" },
  { href: "/admin/audit-logs", label: "操作履歴" },
  { href: "/admin/operations/backups", label: "バックアップ状態" },
];

export default function AdminLayout({ children }: { children: React.ReactNode }) {
  return (
    <RequireRole role="MaintenanceManager">
      <AppShell title="設備点検（管理）" nav={nav}>
        {children}
      </AppShell>
    </RequireRole>
  );
}
