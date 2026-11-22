import type { DateString, UtcString } from "./api/types";

/** 業務タイムゾーン（要件定義書 8章） */
export const BUSINESS_TIME_ZONE = "Asia/Tokyo";

const ymd = new Intl.DateTimeFormat("en-CA", { timeZone: BUSINESS_TIME_ZONE, year: "numeric", month: "2-digit", day: "2-digit" });

/** 業務日の今日（YYYY-MM-DD）。端末のタイムゾーンに依存しない。 */
export function todayInBusinessZone(now: Date = new Date()): DateString {
  return ymd.format(now);
}

/** YYYY-MM-DD をタイムゾーン変換なしで分解する（予定日が前日にずれないように：詳細設計書 11.3）。 */
export function parseDate(date: DateString): { y: number; m: number; d: number } {
  const [y, m, d] = date.split("-").map(Number);
  return { y: y!, m: m!, d: d! };
}

export function toDateString(y: number, m: number, d: number): DateString {
  return `${y}-${String(m).padStart(2, "0")}-${String(d).padStart(2, "0")}`;
}

export function addDays(date: DateString, days: number): DateString {
  const { y, m, d } = parseDate(date);
  const t = new Date(Date.UTC(y, m - 1, d + days));
  return toDateString(t.getUTCFullYear(), t.getUTCMonth() + 1, t.getUTCDate());
}

/** 日曜=0 */
export function dayOfWeek(date: DateString): number {
  const { y, m, d } = parseDate(date);
  return new Date(Date.UTC(y, m - 1, d)).getUTCDay();
}

export function daysInMonth(y: number, m: number): number {
  return new Date(Date.UTC(y, m, 0)).getUTCDate();
}

const weekdays = ["日", "月", "火", "水", "木", "金", "土"];

/** 11月23日（月） */
export function formatDateJa(date: DateString, withWeekday = true): string {
  const { m, d } = parseDate(date);
  return withWeekday ? `${m}月${d}日（${weekdays[dayOfWeek(date)]}）` : `${m}月${d}日`;
}

const dateTimeJa = new Intl.DateTimeFormat("ja-JP", {
  timeZone: BUSINESS_TIME_ZONE,
  month: "numeric",
  day: "numeric",
  hour: "2-digit",
  minute: "2-digit",
});

/** UTC の日時を業務タイムゾーンで表示する。 */
export function formatDateTimeJa(utc: UtcString | null | undefined): string {
  return utc ? dateTimeJa.format(new Date(utc)) : "—";
}

export function formatNumber(value: number | null | undefined, unit?: string | null): string {
  if (value === null || value === undefined) return "—";
  const text = value.toLocaleString("ja-JP", { maximumFractionDigits: 4 });
  return unit ? `${text} ${unit}` : text;
}

export function formatBytes(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(0)} KB`;
  return `${(bytes / 1024 / 1024).toFixed(1)} MB`;
}
