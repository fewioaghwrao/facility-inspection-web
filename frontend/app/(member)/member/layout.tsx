"use client";

import { AppShell, type NavItem } from "@/components/AppShell";
import { RequireRole } from "@/features/auth/RequireRole";

const nav: NavItem[] = [
  { href: "/member", label: "点検予定", exact: true },
  { href: "/member/inspections", label: "担当点検一覧" },
];

export default function MemberLayout({ children }: { children: React.ReactNode }) {
  return (
    <RequireRole role="Inspector">
      <AppShell title="設備点検" nav={nav}>
        {children}
      </AppShell>
    </RequireRole>
  );
}
