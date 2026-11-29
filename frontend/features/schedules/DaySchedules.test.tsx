import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { ApiError } from "@/lib/api/errors";
import type { Schedule } from "@/lib/api/types";
import { makeDetail, makeSchedule, renderWithProviders } from "@/test-utils";

const scheduleApi = vi.hoisted(() => ({ search: vi.fn(), start: vi.fn() }));
const push = vi.fn();
vi.mock("next/navigation", () => ({ useRouter: () => ({ push, replace: vi.fn() }) }));
vi.mock("@/lib/api/endpoints", () => ({ scheduleApi }));

const { DaySchedules } = await import("./DaySchedules");

async function renderDay(items: Schedule[], date = "2026-11-30") {
  scheduleApi.search.mockResolvedValue({ items, page: 1, pageSize: 100, totalCount: items.length, sort: "equipment" });
  renderWithProviders(<DaySchedules date={date} today="2026-11-30" />);
  await screen.findByRole("heading", { name: /の点検/ });
  await waitFor(() => expect(screen.queryByText(/読み込んでいます|確認しています/)).toBeNull());
}

const card = (code: string) => screen.getByText(code).closest("article") as HTMLElement;

beforeEach(() => {
  scheduleApi.search.mockReset();
  scheduleApi.start.mockReset();
  push.mockReset();
});

describe("DaySchedules", () => {
  it("今日の点検を件数つきで並べ、状態ごとに操作の名前を変える", async () => {
    await renderDay([
      makeSchedule({ id: "s1", equipmentCode: "AC-001", inspectionStatus: "NotStarted" }),
      makeSchedule({ id: "s2", equipmentCode: "AC-002", inspectionStatus: "InProgress", inspectionId: "i2" }),
      makeSchedule({ id: "s3", equipmentCode: "CWP-001", inspectionStatus: "Returned", inspectionId: "i3" }),
      makeSchedule({ id: "s4", equipmentCode: "CWP-002", inspectionStatus: "Approved", inspectionId: "i4" }),
    ]);
    expect(screen.getByRole("heading", { name: /今日の点検\s*4件/ })).toBeTruthy();
    expect(within(card("AC-001")).getByRole("button", { name: "点検を開始" })).toBeTruthy();
    expect(within(card("AC-002")).getByRole("button", { name: "入力を再開" })).toBeTruthy();
    expect(within(card("CWP-001")).getByRole("button", { name: "差戻しを修正" })).toBeTruthy();
    expect(within(card("CWP-002")).getByRole("button", { name: "結果を見る" })).toBeTruthy();
    expect(scheduleApi.search).toHaveBeenCalledWith({ from: "2026-11-30", to: "2026-11-30", pageSize: 100, sort: "equipment" });
  });

  it("未実施は確認してから開始し、開始した点検の画面へ移る", async () => {
    await renderDay([makeSchedule({ inspectionStatus: "NotStarted", inspectionRevision: 1 })]);
    fireEvent.click(screen.getByRole("button", { name: "点検を開始" }));
    const dialog = screen.getByRole("dialog", { name: "点検を開始しますか？", hidden: true });
    expect(within(dialog).getByText("AC-001 1号エアコンプレッサー")).toBeTruthy();
    expect(scheduleApi.start).not.toHaveBeenCalled();

    scheduleApi.start.mockResolvedValue(makeDetail({ id: "i1" }));
    fireEvent.click(within(dialog).getByRole("button", { name: "開始する", hidden: true }));
    await waitFor(() => expect(push).toHaveBeenCalledWith("/member/inspections/i1"));
    expect(scheduleApi.start).toHaveBeenCalledWith("s1", 1);
  });

  it("確認で「やめる」を選べば開始しない", async () => {
    await renderDay([makeSchedule({ inspectionStatus: "NotStarted" })]);
    fireEvent.click(screen.getByRole("button", { name: "点検を開始" }));
    const dialog = screen.getByRole("dialog", { name: "点検を開始しますか？", hidden: true });
    fireEvent.click(within(dialog).getByRole("button", { name: "やめる", hidden: true }));
    expect(scheduleApi.start).not.toHaveBeenCalled();
    expect(push).not.toHaveBeenCalled();
  });

  it("実施中・承認済みは開始せずにそのまま開く", async () => {
    await renderDay([
      makeSchedule({ id: "s2", equipmentCode: "AC-002", inspectionStatus: "InProgress", inspectionId: "i2" }),
      makeSchedule({ id: "s4", equipmentCode: "CWP-002", inspectionStatus: "Approved", inspectionId: "i4" }),
    ]);
    fireEvent.click(within(card("AC-002")).getByRole("button", { name: "入力を再開" }));
    fireEvent.click(within(card("CWP-002")).getByRole("button", { name: "結果を見る" }));
    expect(push).toHaveBeenNthCalledWith(1, "/member/inspections/i2");
    expect(push).toHaveBeenNthCalledWith(2, "/member/inspections/i4");
    expect(scheduleApi.start).not.toHaveBeenCalled();
  });

  it("差戻しは確認なしで再開する", async () => {
    await renderDay([makeSchedule({ inspectionStatus: "Returned", inspectionId: "i3", inspectionRevision: 7 })]);
    scheduleApi.start.mockResolvedValue(makeDetail({ id: "i3" }));
    fireEvent.click(screen.getByRole("button", { name: "差戻しを修正" }));
    await waitFor(() => expect(push).toHaveBeenCalledWith("/member/inspections/i3"));
    expect(scheduleApi.start).toHaveBeenCalledWith("s1", 7);
  });

  it("開始に失敗したら札の中に理由を出し、移動しない", async () => {
    await renderDay([makeSchedule({ inspectionStatus: "NotStarted" })]);
    scheduleApi.start.mockRejectedValue(new ApiError({ status: 409, code: "stale_revision", detail: "他の端末で開始されています。" }));
    fireEvent.click(screen.getByRole("button", { name: "点検を開始" }));
    fireEvent.click(
      within(screen.getByRole("dialog", { name: "点検を開始しますか？", hidden: true })).getByRole("button", { name: "開始する", hidden: true }),
    );
    expect((await within(card("AC-001")).findByRole("alert")).textContent).toBe("他の端末で開始されています。");
    expect(push).not.toHaveBeenCalled();
  });

  it("予定が無い日は、別の日を選ぶよう案内する", async () => {
    await renderDay([], "2026-12-01");
    expect(screen.getByText(/12月1日.*に割り当てられた点検はありません/)).toBeTruthy();
    expect(screen.getByText("カレンダーで別の日を選んでください。")).toBeTruthy();
  });
});
