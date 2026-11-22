"use client";

import { useQuery } from "@tanstack/react-query";
import { scheduleApi } from "@/lib/api/endpoints";
import type { DateString, ScheduleCalendarDay } from "@/lib/api/types";
import { dayOfWeek, daysInMonth, parseDate, toDateString } from "@/lib/format";
import { ErrorState } from "@/components/StateViews";

/** 月間予定カレンダー（WEB-MEM-001）。日ごとに件数と未着手の有無を出す。 */
export function MonthCalendar({
  month,
  onMonthChange,
  selected,
  onSelect,
  today,
}: {
  month: { y: number; m: number };
  onMonthChange: (month: { y: number; m: number }) => void;
  selected: DateString;
  onSelect: (date: DateString) => void;
  today: DateString;
}) {
  const last = daysInMonth(month.y, month.m);
  const from = toDateString(month.y, month.m, 1);
  const to = toDateString(month.y, month.m, last);
  const { data, error, refetch, isFetching } = useQuery({
    queryKey: ["schedules", "calendar", from, to],
    queryFn: () => scheduleApi.calendar(from, to),
  });
  const byDate = new Map<DateString, ScheduleCalendarDay>((data ?? []).map((d) => [d.date, d]));

  const leading = dayOfWeek(from);
  const cells: (DateString | null)[] = [
    ...Array.from({ length: leading }, () => null),
    ...Array.from({ length: last }, (_, i) => toDateString(month.y, month.m, i + 1)),
  ];

  const move = (delta: number) => {
    const t = new Date(Date.UTC(month.y, month.m - 1 + delta, 1));
    onMonthChange({ y: t.getUTCFullYear(), m: t.getUTCMonth() + 1 });
  };

  return (
    <section className="panel p-4" aria-labelledby="calendar-title">
      <div className="mb-3 flex items-center gap-2">
        <h2 id="calendar-title" className="text-lg font-bold" aria-live="polite">
          {month.y}年{month.m}月
        </h2>
        {isFetching && <span className="text-sm text-ink-muted">更新中…</span>}
        <div className="ml-auto flex gap-2">
          <button type="button" className="btn" onClick={() => move(-1)} aria-label="前の月">
            ‹
          </button>
          <button
            type="button"
            className="btn"
            onClick={() => {
              const t = parseDate(today);
              onMonthChange({ y: t.y, m: t.m });
              onSelect(today);
            }}
          >
            今日
          </button>
          <button type="button" className="btn" onClick={() => move(1)} aria-label="次の月">
            ›
          </button>
        </div>
      </div>

      {error ? (
        <ErrorState error={error} onRetry={() => refetch()} />
      ) : (
        <div role="grid" aria-labelledby="calendar-title" className="grid grid-cols-7 gap-1 text-center">
          {["日", "月", "火", "水", "木", "金", "土"].map((w, i) => (
            <div key={w} role="columnheader" className={`pb-1 text-xs font-bold ${i === 0 ? "text-danger" : i === 6 ? "text-primary" : "text-ink-muted"}`}>
              {w}
            </div>
          ))}
          {cells.map((date, i) => {
            if (!date) return <div key={`blank-${i}`} aria-hidden />;
            const day = byDate.get(date);
            const isSelected = date === selected;
            const isToday = date === today;
            const open = day ? day.notStarted + day.inProgress + day.returned : 0;
            const label = `${parseDate(date).d}日${day ? `、予定${day.total}件${open ? `、未完了${open}件` : ""}` : "、予定なし"}`;
            return (
              <button
                key={date}
                type="button"
                role="gridcell"
                aria-selected={isSelected}
                aria-label={label}
                onClick={() => onSelect(date)}
                className={`flex min-h-14 flex-col items-center justify-start rounded-md border px-0.5 pt-1 text-sm tabular-nums ${
                  isSelected ? "border-primary bg-primary text-white" : isToday ? "border-ink bg-surface" : "border-transparent hover:bg-steel"
                }`}
              >
                <span className={isToday && !isSelected ? "font-bold" : undefined}>{parseDate(date).d}</span>
                {day && (
                  <span className={`mt-0.5 text-[0.6875rem] leading-tight ${isSelected ? "text-white" : open ? "font-bold text-ink" : "text-ink-muted"}`}>
                    {open ? `残${open}` : `${day.total}件`}
                  </span>
                )}
              </button>
            );
          })}
        </div>
      )}
      <p className="mt-3 text-xs text-ink-muted">数字の下は、未着手・実施中・差戻しの件数（残）または予定件数です。</p>
    </section>
  );
}
