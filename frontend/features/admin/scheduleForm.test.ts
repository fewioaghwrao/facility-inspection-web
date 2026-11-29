import { describe, expect, it } from "vitest";
import { initialScheduleDate, templateAfterEquipmentChange, templatesFor } from "./scheduleForm";

const airDaily = { id: "air-d", equipmentType: "AirCompressor" as const };
const airWeekly = { id: "air-w", equipmentType: "AirCompressor" as const };
const pump = { id: "pump", equipmentType: "CoolingWaterPump" as const };
const AIR = { equipmentType: "AirCompressor" as const };
const PUMP = { equipmentType: "CoolingWaterPump" as const };
const DUST = { equipmentType: "DustCollector" as const };

describe("予定の作成・変更の判断", () => {
  it("過去の日を開いて作成するときは当日にする（予定は当日以降のみ）", () => {
    expect(initialScheduleDate("2026-11-29", "2026-11-30")).toBe("2026-11-30");
    expect(initialScheduleDate("2026-11-30", "2026-11-30")).toBe("2026-11-30");
    expect(initialScheduleDate("2026-12-03", "2026-11-30")).toBe("2026-12-03");
  });

  it("点検票は設備の種別に合うものだけを出す（設備未選択なら全件）", () => {
    const all = [airDaily, pump, airWeekly];
    expect(templatesFor(all, AIR)).toEqual([airDaily, airWeekly]);
    expect(templatesFor(all, undefined)).toEqual(all);
    expect(templatesFor(all, DUST)).toEqual([]);
  });

  describe("設備を選び直したときの点検票", () => {
    it("同じ種別の設備なら、選んでいた点検票をそのまま使う", () => {
      expect(templateAfterEquipmentChange([airDaily, airWeekly, pump], "air-w", AIR)).toBe("air-w");
    });
    it("種別が変わって合う点検票が1つだけなら、それを選ぶ", () => {
      expect(templateAfterEquipmentChange([airDaily, airWeekly, pump], "air-d", PUMP)).toBe("pump");
      expect(templateAfterEquipmentChange([airDaily, pump], "", AIR)).toBe("air-d");
    });
    it("合う点検票が複数なら、選び直してもらう（空にする）", () => {
      expect(templateAfterEquipmentChange([airDaily, airWeekly, pump], "pump", AIR)).toBe("");
    });
    it("合う点検票が無い・設備を外したときは空にする", () => {
      expect(templateAfterEquipmentChange([airDaily, pump], "air-d", DUST)).toBe("");
      expect(templateAfterEquipmentChange([airDaily, pump], "air-d", undefined)).toBe("");
    });
  });
});
