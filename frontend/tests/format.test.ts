import { describe, expect, it } from "vitest";
import { addDays, dayOfWeek, formatDateJa, todayInBusinessZone } from "@/lib/format";

describe("業務日（Asia/Tokyo）", () => {
  it("UTC 15:00 以降は日本では翌日", () => {
    expect(todayInBusinessZone(new Date("2026-11-22T14:59:00Z"))).toBe("2026-11-22");
    expect(todayInBusinessZone(new Date("2026-11-22T15:00:00Z"))).toBe("2026-11-23");
  });

  it("日付計算はタイムゾーンの影響を受けない", () => {
    expect(addDays("2026-12-31", 1)).toBe("2027-01-01");
    expect(addDays("2026-03-01", -1)).toBe("2026-02-28");
    expect(dayOfWeek("2026-11-23")).toBe(1);
    expect(formatDateJa("2026-11-23")).toBe("11月23日（月）");
  });
});
