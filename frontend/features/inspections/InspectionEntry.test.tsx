import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { ApiError } from "@/lib/api/errors";
import type { InspectionDetail } from "@/lib/api/types";
import { airCompressorResults, makeDetail, renderWithProviders } from "@/test-utils";

// API と画面遷移はモックにして、点検入力画面の振る舞い（詳細設計書 11.2）だけを確かめる
const api = vi.hoisted(() => ({
  get: vi.fn(),
  saveDraft: vi.fn(),
  complete: vi.fn(),
  cancelStart: vi.fn(),
  start: vi.fn(),
}));
const push = vi.fn();

vi.mock("next/navigation", () => ({ useRouter: () => ({ push, replace: vi.fn() }) }));
vi.mock("@/lib/api/endpoints", () => ({
  inspectionApi: { get: api.get, saveDraft: api.saveDraft, complete: api.complete, cancelStart: api.cancelStart },
  scheduleApi: { start: api.start },
  photoApi: { upload: vi.fn(), remove: vi.fn() },
}));

const { InspectionEntry } = await import("./InspectionEntry");

const state = (revision: number, status: InspectionDetail["status"] = "InProgress") => ({
  inspectionId: "i1",
  status,
  revision,
  savedAtUtc: "2026-11-30T01:00:00Z",
});
const stale = () => new ApiError({ status: 409, code: "stale_revision", detail: "他の端末で更新されています。" });

/** 項目（見出しで名前が付いた section）を探す */
const item = (name: string) => screen.getByRole("region", { name });

async function renderEntry(detail: InspectionDetail) {
  api.get.mockResolvedValue(detail);
  const view = renderWithProviders(<InspectionEntry inspectionId={detail.id} />);
  await screen.findByRole("heading", { name: /1号エアコンプレッサー/ });
  return view;
}

/** 必須3項目を正常で入力する */
function fillAll(pressure = "0.70") {
  fireEvent.click(within(item("外観・異音")).getByRole("radio", { name: "正常" }));
  fireEvent.change(within(item("吐出圧力")).getByRole("textbox", { name: "吐出圧力" }), { target: { value: pressure } });
  fireEvent.click(within(item("ドレン排出")).getByRole("radio", { name: "実施" }));
}

beforeEach(() => {
  Object.values(api).forEach((m) => m.mockReset());
  push.mockReset();
});

describe("InspectionEntry", () => {
  it("入力すると「未保存の変更」になり、下書き保存で入力値と Revision を送る", async () => {
    await renderEntry(makeDetail());
    expect(screen.getByText("変更はありません")).toBeTruthy();
    expect((screen.getByRole("button", { name: "下書き保存" }) as HTMLButtonElement).disabled).toBe(true);

    fillAll("0.72");
    expect(screen.getByText("未保存の変更があります")).toBeTruthy();

    api.saveDraft.mockResolvedValue(state(3));
    fireEvent.click(screen.getByRole("button", { name: "下書き保存" }));

    expect(await screen.findByText("下書きを保存しました。")).toBeTruthy();
    const [id, revision, items] = api.saveDraft.mock.calls[0]!;
    expect(id).toBe("i1");
    expect(revision).toBe(2);
    expect(items).toEqual([
      { templateItemId: "t1", checkValue: true, numericValue: null, textValue: null, comment: null },
      { templateItemId: "t2", checkValue: null, numericValue: 0.72, textValue: null, comment: null },
      { templateItemId: "t3", checkValue: true, numericValue: null, textValue: null, comment: null },
      { templateItemId: "t4", checkValue: null, numericValue: null, textValue: null, comment: null },
    ]);
  });

  it("数値として読めない入力があれば送らずに案内する", async () => {
    await renderEntry(makeDetail());
    fireEvent.change(within(item("吐出圧力")).getByRole("textbox", { name: "吐出圧力" }), { target: { value: "abc" } });
    fireEvent.click(screen.getByRole("button", { name: "下書き保存" }));

    expect(await screen.findByText("入力内容に誤りがあります。赤く表示された項目を確認してください。")).toBeTruthy();
    expect(api.saveDraft).not.toHaveBeenCalled();
  });

  it("未保存のまま完了すると、先に下書き保存してその Revision で完了する", async () => {
    await renderEntry(makeDetail());
    fillAll();
    api.saveDraft.mockResolvedValue(state(3));
    api.complete.mockResolvedValue(state(4, "Completed"));

    fireEvent.click(screen.getByRole("button", { name: "完了する" }));
    const dialog = screen.getByRole("dialog", { name: "点検を完了しますか？", hidden: true });
    expect(within(dialog).getByText("未保存の変更は、完了の前に保存します。")).toBeTruthy();
    api.get.mockResolvedValue(makeDetail({ status: "Completed", revision: 4 }));
    fireEvent.click(within(dialog).getByRole("button", { name: "完了する", hidden: true }));

    expect(await screen.findByText("点検を完了しました。管理者の承認を待っています。")).toBeTruthy();
    expect(api.saveDraft).toHaveBeenCalledTimes(1);
    expect(api.complete).toHaveBeenCalledWith("i1", 3);
    expect(api.saveDraft.mock.invocationCallOrder[0]).toBeLessThan(api.complete.mock.invocationCallOrder[0]!);
  });

  it("必須の未入力があると、完了の確認に項目名を出す", async () => {
    await renderEntry(makeDetail());
    expect(screen.getByText("必須の未入力 3件")).toBeTruthy();
    fireEvent.click(screen.getByRole("button", { name: "完了する" }));
    const dialog = screen.getByRole("dialog", { name: "点検を完了しますか？", hidden: true });
    expect(within(dialog).getByText("必須の未入力があります：外観・異音、吐出圧力、ドレン排出")).toBeTruthy();
  });

  it("他の端末で更新されていたら止めて、最新を読み込むと入力欄も最新になる", async () => {
    await renderEntry(makeDetail());
    fillAll("0.71");
    api.saveDraft.mockRejectedValue(stale());
    fireEvent.click(screen.getByRole("button", { name: "下書き保存" }));

    const alert = await screen.findByRole("alert");
    expect(alert.textContent).toContain("他の端末でこの点検が更新されました。");

    // 別端末で 0.65 が保存されていた
    const fresh = makeDetail({
      revision: 5,
      results: airCompressorResults().map((r) => (r.templateItemId === "t2" ? { ...r, numericValue: 0.65 } : r)),
    });
    api.get.mockResolvedValue(fresh);
    fireEvent.click(within(alert).getByRole("button", { name: "最新の内容を読み込む" }));

    await waitFor(() =>
      expect((within(item("吐出圧力")).getByRole("textbox", { name: "吐出圧力" }) as HTMLInputElement).value).toBe("0.65"),
    );
    expect(screen.queryByRole("alert")).toBeNull();
    expect(screen.getByText("変更はありません")).toBeTruthy();
  });

  it("完了時の競合も同じ案内になり、点検は完了しない", async () => {
    await renderEntry(makeDetail());
    fillAll();
    api.saveDraft.mockResolvedValue(state(3));
    api.complete.mockRejectedValue(stale());
    fireEvent.click(screen.getByRole("button", { name: "完了する" }));
    fireEvent.click(
      within(screen.getByRole("dialog", { name: "点検を完了しますか？", hidden: true })).getByRole("button", { name: "完了する", hidden: true }),
    );

    expect((await screen.findByRole("alert")).textContent).toContain("他の端末でこの点検が更新されました。");
    expect(screen.queryByText("点検を完了しました。管理者の承認を待っています。")).toBeNull();
  });

  it("開始の取消は、何も入力していない間だけ表示し、取り消すと予定画面へ戻る", async () => {
    await renderEntry(makeDetail());
    expect(screen.getByRole("button", { name: "開始を取り消す" })).toBeTruthy();

    // 入力すると消え、元に戻すと再び出る
    fireEvent.click(within(item("外観・異音")).getByRole("radio", { name: "正常" }));
    expect(screen.queryByRole("button", { name: "開始を取り消す" })).toBeNull();
    fireEvent.click(within(item("外観・異音")).getByRole("radio", { name: "正常" }));
    expect(screen.getByRole("button", { name: "開始を取り消す" })).toBeTruthy();

    api.cancelStart.mockResolvedValue(state(3, "NotStarted"));
    fireEvent.click(screen.getByRole("button", { name: "開始を取り消す" }));
    fireEvent.click(
      within(screen.getByRole("dialog", { name: "開始を取り消しますか？", hidden: true })).getByRole("button", { name: "取り消す", hidden: true }),
    );

    await waitFor(() => expect(push).toHaveBeenCalledWith("/member"));
    expect(api.cancelStart).toHaveBeenCalledWith("i1", 2);
  });

  it("保存済みの値・写真がある、または差戻し後の再開なら開始の取消は出さない", async () => {
    const withValue = airCompressorResults().map((r) => (r.templateItemId === "t1" ? { ...r, checkValue: true } : r));
    const { unmount } = await renderEntry(makeDetail({ results: withValue }));
    expect(screen.queryByRole("button", { name: "開始を取り消す" })).toBeNull();
    unmount();

    await renderEntry(makeDetail({ completedAtUtc: "2026-11-29T03:00:00Z", returnReason: "再測定してください。" }));
    expect(screen.queryByRole("button", { name: "開始を取り消す" })).toBeNull();
  });

  it("差戻し中は理由を表示し、「再開して修正」で再開する（確認なし）", async () => {
    const returned = makeDetail({
      status: "Returned",
      completedAtUtc: "2026-11-29T03:00:00Z",
      returnReason: "吐出圧力を再測定してください。",
      results: airCompressorResults().map((r) => (r.templateItemId === "t2" ? { ...r, numericValue: 0.85, isAbnormal: true } : r)),
    });
    await renderEntry(returned);
    expect(screen.getByRole("note").textContent).toContain("吐出圧力を再測定してください。");
    expect((within(item("吐出圧力")).getByRole("textbox", { name: "吐出圧力" }) as HTMLInputElement).readOnly).toBe(true);
    expect(screen.queryByRole("button", { name: "完了する" })).toBeNull();

    api.start.mockResolvedValue({ ...returned, status: "InProgress", revision: 6 });
    fireEvent.click(screen.getByRole("button", { name: "再開して修正" }));

    await waitFor(() => expect(api.start).toHaveBeenCalledWith("s1", 2));
    expect(await screen.findByRole("button", { name: "完了する" })).toBeTruthy();
    expect((within(item("吐出圧力")).getByRole("textbox", { name: "吐出圧力" }) as HTMLInputElement).readOnly).toBe(false);
  });

  it("未実施の点検はこの画面からも確認してから開始する", async () => {
    await renderEntry(makeDetail({ status: "NotStarted", startedAtUtc: null, performedByOperatorId: null, results: [] }));
    fireEvent.click(screen.getByRole("button", { name: "点検を開始" }));
    expect(api.start).not.toHaveBeenCalled();

    api.start.mockResolvedValue(makeDetail({ revision: 2 }));
    fireEvent.click(
      within(screen.getByRole("dialog", { name: "点検を開始しますか？", hidden: true })).getByRole("button", { name: "開始する", hidden: true }),
    );
    await waitFor(() => expect(api.start).toHaveBeenCalledWith("s1", 2));
    expect(await screen.findByRole("region", { name: "吐出圧力" })).toBeTruthy();
  });

  it("承認済みは閲覧のみ（保存・完了のボタンなし）", async () => {
    await renderEntry(makeDetail({ status: "Approved", completedAtUtc: "2026-11-29T03:00:00Z" }));
    expect(screen.queryByRole("button", { name: "下書き保存" })).toBeNull();
    expect(screen.queryByRole("button", { name: "完了する" })).toBeNull();
    expect(screen.queryByRole("button", { name: "開始を取り消す" })).toBeNull();
  });
});
