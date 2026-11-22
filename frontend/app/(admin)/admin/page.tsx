import { AdminDashboard } from "@/features/dashboard/AdminDashboard";

export const metadata = { title: "ダッシュボード" };

/** 管理者ダッシュボード（ADM-201） */
export default function AdminHomePage() {
  return <AdminDashboard />;
}
