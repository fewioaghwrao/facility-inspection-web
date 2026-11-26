import { render } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { inspectionStatuses, statusMeta } from "@/lib/status";
import { StatusBadge } from "./StatusBadge";

describe("StatusBadge", () => {
  it.each(inspectionStatuses)("%s は色だけでなく記号と文言で示す", (status) => {
    const { container } = render(<StatusBadge status={status} />);
    const meta = statusMeta[status];
    expect(container.textContent).toBe(meta.mark + meta.label);
    expect(container.querySelector('[aria-hidden="true"]')?.textContent).toBe(meta.mark);
  });

  it("状態ごとに文言と記号が重複しない", () => {
    const labels = inspectionStatuses.map((s) => statusMeta[s].label);
    const marks = inspectionStatuses.map((s) => statusMeta[s].mark);
    expect(new Set(labels).size).toBe(labels.length);
    expect(new Set(marks).size).toBe(marks.length);
  });
});
