import type { InspectionStatus } from "@/lib/api/types";
import { statusMeta } from "@/lib/status";

export function StatusBadge({ status }: { status: InspectionStatus }) {
  const meta = statusMeta[status];
  return (
    <span className={`chip ${meta.tone}`}>
      <span aria-hidden>{meta.mark}</span>
      {meta.label}
    </span>
  );
}
