"use client";

import { useParams } from "next/navigation";
import { TemplateEditor } from "@/features/admin/masters/TemplateEditor";

/** 点検票の編集・閲覧（ADM-209） */
export default function TemplateDetailPage() {
  const { id } = useParams<{ id: string }>();
  return <TemplateEditor key={id} templateId={id} />;
}
