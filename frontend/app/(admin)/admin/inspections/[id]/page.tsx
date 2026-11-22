"use client";

import { useParams } from "next/navigation";
import { InspectionReview } from "@/features/admin/InspectionReview";

/** 点検実施詳細（ADM-203） */
export default function AdminInspectionDetailPage() {
  const { id } = useParams<{ id: string }>();
  return <InspectionReview key={id} inspectionId={id} backHref="/admin/inspections" backLabel="点検実施状況へ戻る" />;
}
