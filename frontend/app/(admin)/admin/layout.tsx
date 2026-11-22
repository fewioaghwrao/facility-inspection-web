"use client";

import { AppShell, type NavItem } from "@/components/AppShell";
import { RequireRole } from "@/features/auth/RequireRole";

// 画面を作ったものから有効にしていく（基本設計書 4.1 の画面一覧）
const nav: NavItem[] = [
  { href: "/admin", label: "ダッシュボード", exact: true },
  { href: "/admin/inspections", label: "点検実施状況", disabled: true },
  { href: "/admin/approvals", label: "承認待ち", disabled: true },
  { href: "/admin/not-started", label: "未実施", disabled: true },
  { href: "/admin/abnormal", label: "異常", disabled: true },
  { href: "/admin/schedules", label: "予定管理", disabled: true },
  { href: "/admin/equipments", label: "設備台帳", disabled: true },
  { href: "/admin/templates", label: "点検票", disabled: true },
  { href: "/admin/operators", label: "担当者", disabled: true },
  { href: "/admin/audit-logs", label: "操作履歴", disabled: true },
  { href: "/admin/operations/backups", label: "バックアップ状態", disabled: true },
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
