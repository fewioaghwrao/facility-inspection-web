import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { ApiError } from "@/lib/api/errors";
import type { Equipment, EquipmentType, Operator, Schedule, TemplateSummary } from "@/lib/api/types";
import { makeSchedule, renderWithProviders } from "@/test-utils";

const scheduleApi = vi.hoisted(() => ({ create: vi.fn(), update: vi.fn() }));
const equipmentApi = vi.hoisted(() => ({ search: vi.fn() }));
const templateApi = vi.hoisted(() => ({ search: vi.fn() }));
const operatorApi = vi.hoisted(() => ({ search: vi.fn() }));
const siteApi = vi.hoisted(() => ({ search: vi.fn() }));
vi.mock("@/lib/api/endpoints", () => ({ scheduleApi, equipmentApi, templateApi, operatorApi, siteApi }));

const { ScheduleFormDialog } = await import("./ScheduleFormDialog");

const paged = <T,>(items: T[]) => ({ items, page: 1, pageSize: 100, totalCount: items.length, sort: "" });
const equipment = (id: string, code: string, name: string, equipmentType: EquipmentType) =>
  ({ id, equipmentCode: code, name, equipmentType, factorySiteName: "第1工場", locationName: "機械室", status: "InService" }) as Equipment;
const template = (id: string, name: string, equipmentType: EquipmentType, version = 1) =>
  ({ id, templateCode: id.toUpperCase(), name, equipmentType, version, isActive: true, isPublished: true }) as TemplateSummary;

const AC1 = equipment("e1", "AC-001", "1号エアコンプレッサー", "AirCompressor");
const AC2 = equipment("e2", "AC-002", "2号エアコンプレッサー", "AirCompressor");
const CWP = equipment("e3", "CWP-001", "1号冷却水ポンプ", "CoolingWaterPump");
const DC = equipment("e4", "DC-001", "1号集塵機", "DustCollector");
const airDaily = template("air-d", "エアコンプレッサー日常点検", "AirCompressor");
const airWeekly = template("air-w", "エアコンプレッサー週次点検", "AirCompressor");
const pumpDaily = template("pump-d", "冷却水ポンプ日常点検", "CoolingWaterPump", 2);
const taro = { id: "o1", loginId: "inspector1", displayName: "点検 太郎" } as Operator;

function renderForm(props: { schedule?: Schedule | null; defaultDate?: string } = {}) {
  const onSaved = vi.fn();
  const onClose = vi.fn();
  renderWithProviders(
    <ScheduleFormDialog open schedule={props.schedule ?? null} defaultDate={props.defaultDate ?? "2026-12-01"} today="2026-11-30" onClose={onClose} onSaved={onSaved} />,
  );
  return { onSaved, onClose };
}

const dialog = (name = "予定を追加") => screen.getByRole("dialog", { name, hidden: true });
const field = (label: RegExp) => within(dialog(screen.queryByRole("dialog", { name: "予定を変更", hidden: true }) ? "予定を変更" : "予定を追加")).getByLabelText(label) as HTMLSelectElement & HTMLInputElement;
const optionsOf = (select: HTMLSelectElement) => Array.from(select.options).map((o) => o.textContent);
const choose = (label: RegExp, value: string) => fireEvent.change(field(label), { target: { value } });
const waitOptions = () => waitFor(() => expect(field(/担当者/).options.length).toBeGreaterThan(1));

beforeEach(() => {
  scheduleApi.create.mockReset();
  scheduleApi.update.mockReset();
  equipmentApi.search.mockReset().mockResolvedValue(paged([AC1, AC2, CWP, DC]));
  templateApi.search.mockReset().mockResolvedValue(paged([airDaily, airWeekly, pumpDaily]));
  operatorApi.search.mockReset().mockResolvedValue(paged([taro]));
});

describe("ScheduleFormDialog（予定の登録・変更）", () => {
  it("選択肢は稼働中の設備・有効な点検票・有効な点検担当者だけを取得する", async () => {
    renderForm();
    await waitOptions();
    expect(equipmentApi.search).toHaveBeenCalledWith(expect.objectContaining({ status: "InService" }));
    expect(templateApi.search).toHaveBeenCalledWith(expect.objectContaining({ activeOnly: true }));
    expect(operatorApi.search).toHaveBeenCalledWith(expect.objectContaining({ role: "Inspector", includeInactive: false }));
  });

  it("設備を選ぶまで点検票は選べず、選ぶと種別に合う点検票だけになる", async () => {
    renderForm();
    await waitOptions();
    expect(field(/点検票/).disabled).toBe(true);
    expect(within(dialog()).getByText("先に設備を選んでください。")).toBeTruthy();

    choose(/設備/, "e1");
    expect(field(/点検票/).disabled).toBe(false);
    expect(optionsOf(field(/点検票/))).toEqual(["選択してください", "エアコンプレッサー日常点検（AIR-D 第1版）", "エアコンプレッサー週次点検（AIR-W 第1版）"]);
    expect(field(/点検票/).value).toBe(""); // 2つあるので選び直してもらう
  });

  it("合う点検票が1つだけなら自動で選び、種別が変わったら合わない選択を外す", async () => {
    renderForm();
    await waitOptions();
    choose(/設備/, "e3");
    expect(field(/点検票/).value).toBe("pump-d");

    choose(/設備/, "e1");
    expect(field(/点検票/).value).toBe("");
    choose(/点検票/, "air-w");
    choose(/設備/, "e2"); // 同じ種別なら選択を保つ
    expect(field(/点検票/).value).toBe("air-w");
  });

  it("その種別の有効な点検票が無いときは、点検票の画面での公開を案内する", async () => {
    renderForm();
    await waitOptions();
    choose(/設備/, "e4");
    expect(within(dialog()).getByText(/この設備種別の有効な点検票がありません。/)).toBeTruthy();
  });

  it("過去の日から開いても予定日は当日になり、当日より前は選べない", async () => {
    renderForm({ defaultDate: "2026-11-20" });
    await waitOptions();
    expect(field(/予定日/).value).toBe("2026-11-30");
    expect(field(/予定日/).min).toBe("2026-11-30");
  });

  it("入力した内容で作成し、空の備考は null で送る", async () => {
    const { onSaved } = renderForm();
    await waitOptions();
    choose(/設備/, "e3");
    choose(/担当者/, "o1");
    fireEvent.change(field(/備考/), { target: { value: "   " } });
    const saved = makeSchedule({ id: "s9" });
    scheduleApi.create.mockResolvedValue(saved);
    fireEvent.click(within(dialog()).getByRole("button", { name: "予定を追加", hidden: true }));

    await waitFor(() => expect(onSaved).toHaveBeenCalledWith(saved));
    expect(scheduleApi.create).toHaveBeenCalledWith({
      scheduledDate: "2026-12-01",
      equipmentId: "e3",
      inspectionTemplateId: "pump-d",
      assignedOperatorId: "o1",
      notes: null,
    });
    expect(scheduleApi.update).not.toHaveBeenCalled();
  });

  it("サーバーの検証エラーは、全体の案内と各項目の下に出す", async () => {
    const { onSaved } = renderForm();
    await waitOptions();
    scheduleApi.create.mockRejectedValue(
      new ApiError({
        status: 422,
        code: "validation_failed",
        detail: "入力内容を確認してください。",
        errors: { EquipmentId: ["設備を選んでください。"], AssignedOperatorId: ["担当者を選んでください。"] },
      }),
    );
    fireEvent.click(within(dialog()).getByRole("button", { name: "予定を追加", hidden: true }));

    await within(dialog()).findByText("設備を選んでください。");
    const alerts = within(dialog()).getAllByRole("alert", { hidden: true }).map((a) => a.textContent);
    expect(alerts).toEqual(["入力内容を確認してください。", "設備を選んでください。", "担当者を選んでください。"]);
    expect(onSaved).not.toHaveBeenCalled();
  });

  it("同じ日・同じ設備の重複（409）はダイアログ内に理由を出す", async () => {
    renderForm();
    await waitOptions();
    scheduleApi.create.mockRejectedValue(new ApiError({ status: 409, code: "duplicate_schedule", detail: "同じ日に同じ設備・点検票の予定があります。" }));
    fireEvent.click(within(dialog()).getByRole("button", { name: "予定を追加", hidden: true }));
    expect((await within(dialog()).findByRole("alert", { hidden: true })).textContent).toBe("同じ日に同じ設備・点検票の予定があります。");
  });

  it("変更では今の内容を表示し、変更 API で保存する", async () => {
    const schedule = makeSchedule({ id: "s5", scheduledDate: "2026-12-02", equipmentId: "e1", inspectionTemplateId: "air-d", assignedOperatorId: "o1", notes: "朝一番" });
    const { onSaved } = renderForm({ schedule });
    await waitOptions();
    expect(field(/予定日/).value).toBe("2026-12-02");
    expect(field(/設備/).value).toBe("e1");
    expect(field(/点検票/).value).toBe("air-d");
    expect(field(/備考/).value).toBe("朝一番");

    choose(/点検票/, "air-w");
    scheduleApi.update.mockResolvedValue(schedule);
    fireEvent.click(within(dialog("予定を変更")).getByRole("button", { name: "変更を保存", hidden: true }));
    await waitFor(() => expect(onSaved).toHaveBeenCalled());
    expect(scheduleApi.update).toHaveBeenCalledWith("s5", expect.objectContaining({ inspectionTemplateId: "air-w", notes: "朝一番" }));
    expect(scheduleApi.create).not.toHaveBeenCalled();
  });

  it("設備が稼働中でなくなっていても、変更画面では今の設備を表示する", async () => {
    const schedule = makeSchedule({ equipmentId: "e9", equipmentCode: "AC-009", equipmentName: "9号エアコンプレッサー", inspectionTemplateId: "air-d" });
    renderForm({ schedule });
    await waitOptions();
    expect(field(/設備/).value).toBe("e9");
    expect(optionsOf(field(/設備/))).toContain("AC-009 9号エアコンプレッサー（稼働中ではありません）");
  });

  it("「やめる」で閉じる", async () => {
    const { onClose } = renderForm();
    await waitOptions();
    fireEvent.click(within(dialog()).getByRole("button", { name: "やめる", hidden: true }));
    expect(onClose).toHaveBeenCalled();
  });
});
