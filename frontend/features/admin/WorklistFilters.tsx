"use client";

import { useSiteOptions } from "./useSiteOptions";

export interface WorklistFilterValue {
  from: string;
  to: string;
  factorySiteId: string;
}

/** 期間・工場の絞り込み（未実施・承認待ち・異常・実施状況で共通）。 */
export function WorklistFilters({
  value,
  onChange,
  children,
}: {
  value: WorklistFilterValue;
  onChange: (value: WorklistFilterValue) => void;
  children?: React.ReactNode;
}) {
  const sites = useSiteOptions();
  return (
    <form className="panel grid gap-4 p-4 sm:grid-cols-2 lg:grid-cols-4" onSubmit={(e) => e.preventDefault()} aria-label="絞り込み">
      {children}
      <div>
        <label htmlFor="f-site" className="label">
          工場
        </label>
        <select id="f-site" className="field" value={value.factorySiteId} onChange={(e) => onChange({ ...value, factorySiteId: e.target.value })}>
          <option value="">すべて</option>
          {sites.data?.items.map((s) => (
            <option key={s.id} value={s.id}>
              {s.name}（{s.code}）
            </option>
          ))}
        </select>
      </div>
      <div>
        <label htmlFor="f-from" className="label">
          予定日（から）
        </label>
        <input id="f-from" type="date" className="field" value={value.from} onChange={(e) => onChange({ ...value, from: e.target.value })} />
      </div>
      <div>
        <label htmlFor="f-to" className="label">
          予定日（まで）
        </label>
        <input id="f-to" type="date" className="field" value={value.to} onChange={(e) => onChange({ ...value, to: e.target.value })} />
      </div>
    </form>
  );
}

export const emptyWorklistFilter: WorklistFilterValue = { from: "", to: "", factorySiteId: "" };

export function toWorklistQuery(v: WorklistFilterValue) {
  return { from: v.from || undefined, to: v.to || undefined, factorySiteId: v.factorySiteId || undefined };
}
