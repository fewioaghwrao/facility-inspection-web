import type { EquipmentType } from "@/lib/api/types";
import { equipmentTypeMeta } from "@/lib/equipment";

/** 設備コードを主役にした見出し（現場では名称より銘板のコードで照合するため）。 */
export function EquipmentTitle({
  code,
  name,
  type,
  as: Heading = "h3",
}: {
  code: string;
  name: string;
  type?: EquipmentType;
  as?: "h1" | "h2" | "h3";
}) {
  return (
    <div>
      <Heading className="leading-tight">
        <span className="block text-[1.375rem] font-bold tracking-wide tabular-nums">{code}</span>
        <span className="block text-base font-bold">{name}</span>
      </Heading>
      {type && <p className="text-sm text-ink-muted">{equipmentTypeMeta[type].label}</p>}
    </div>
  );
}
