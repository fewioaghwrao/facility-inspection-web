import type { EquipmentType } from "./api/types";

/**
 * 設備種別の識別帯。JIS Z 9102（配管系の識別表示）の識別色にならい、扱う流体の系統で色を分ける：
 * 圧縮空気＝白、冷却水＝青、換気（空気）＝白に近い青灰、集塵（粉じんを含む空気）＝砂色、その他＝灰紫。
 * 色だけで判断させないよう、種別名を必ず併記する。
 */
export const equipmentTypeMeta: Record<EquipmentType, { label: string; band: string }> = {
  AirCompressor: { label: "エアコンプレッサー", band: "var(--band-air)" },
  CoolingWaterPump: { label: "冷却水ポンプ", band: "var(--band-water)" },
  Ventilation: { label: "換気設備", band: "var(--band-vent)" },
  DustCollector: { label: "集塵機", band: "var(--band-dust)" },
  Other: { label: "その他", band: "var(--band-other)" },
};
