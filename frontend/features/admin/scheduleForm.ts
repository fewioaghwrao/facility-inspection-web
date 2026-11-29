import type { DateString, EquipmentType } from "@/lib/api/types";

type HasType = { equipmentType: EquipmentType };
type TemplateOption = HasType & { id: string };

/** 新規作成の初期日付。過去の日を開いていても予定は当日以降しか作れないので当日にする */
export const initialScheduleDate = (defaultDate: DateString, today: DateString): DateString => (defaultDate < today ? today : defaultDate);

/** 設備に合う点検票（設備未選択なら全件） */
export const templatesFor = <T extends HasType>(templates: T[], equipment: HasType | undefined): T[] =>
  templates.filter((t) => !equipment || t.equipmentType === equipment.equipmentType);

/**
 * 設備を選び直したときの点検票の選択。
 * 今の点検票が新しい設備の種別に合えばそのまま、合わなければ外す。ただし合う有効版が1つだけならそれを選ぶ。
 */
export function templateAfterEquipmentChange(templates: TemplateOption[], currentTemplateId: string, next: HasType | undefined): string {
  if (!next) return "";
  const current = templates.find((t) => t.id === currentTemplateId);
  if (current && current.equipmentType === next.equipmentType) return currentTemplateId;
  const matching = templatesFor(templates, next);
  return matching.length === 1 ? matching[0]!.id : "";
}
