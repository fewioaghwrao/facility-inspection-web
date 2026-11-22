"use client";

import { useParams } from "next/navigation";
import { InspectionReview } from "@/features/admin/InspectionReview";

/** 承認・差戻し詳細（ADM-207） */
export default function ApprovalDetailPage() {
  const { id } = useParams<{ id: string }>();
  return <InspectionReview key={id} inspectionId={id} backHref="/admin/approvals" backLabel="承認待ちへ戻る" />;
}
