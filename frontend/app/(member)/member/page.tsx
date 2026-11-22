"use client";

import { useState } from "react";
import { parseDate, todayInBusinessZone } from "@/lib/format";
import { DaySchedules } from "@/features/schedules/DaySchedules";
import { MonthCalendar } from "@/features/schedules/MonthCalendar";

/** 点検担当ダッシュボード／予定カレンダー（MEM-101） */
export default function MemberHomePage() {
  const [today] = useState(() => todayInBusinessZone());
  const [selected, setSelected] = useState(today);
  const [month, setMonth] = useState(() => {
    const t = parseDate(today);
    return { y: t.y, m: t.m };
  });

  return (
    // スマートフォンでは当日の点検を先に、PC では左にカレンダーを置く
    <div className="grid gap-6 lg:grid-cols-[22rem_minmax(0,1fr)] lg:items-start">
      <div className="order-2 lg:order-1">
        <MonthCalendar month={month} onMonthChange={setMonth} selected={selected} onSelect={setSelected} today={today} />
      </div>
      <div className="order-1 lg:order-2">
        <DaySchedules date={selected} today={today} />
      </div>
    </div>
  );
}
