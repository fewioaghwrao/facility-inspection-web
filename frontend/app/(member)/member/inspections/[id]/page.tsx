"use client";

import { useParams } from "next/navigation";
import { InspectionEntry } from "@/features/inspections/InspectionEntry";

/** 点検入力（MEM-103） */
export default function InspectionEntryPage() {
  const { id } = useParams<{ id: string }>();
  return <InspectionEntry key={id} inspectionId={id} />;
}
