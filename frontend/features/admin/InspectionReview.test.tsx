import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { ApiError } from "@/lib/api/errors";
import type { InspectionDetail } from "@/lib/api/types";
import { airCompressorResults, makeDetail, renderWithProviders } from "@/test-utils";

const inspectionApi = vi.hoisted(() => ({ get: vi.fn(), approve: vi.fn(), returnForCorrection: vi.fn() }));
const auditApi = vi.hoisted(() => ({ search: vi.fn() }));
vi.mock("@/lib/api/endpoints", () => ({ inspectionApi, auditApi }));

const { InspectionReview } = await import("./InspectionReview");

/** 完了済み（承認待ち）。吐出圧力が基準外で異常1件 */
function completed(overrides: Partial<InspectionDetail> = {}): InspectionDetail {
  const results = airCompressorResults();
  results[0] = { ...results[0]!, checkValue: true };
  results[1] = { ...results[1]!, numericValue: 0.95, isAbnormal: true, comment: "負荷運転中に測定" };
  results[2] = { ...results[2]!, checkValue: true };
  return makeDetail({ status: "Completed", revision: 5, completedAtUtc: "2026-11-30T01:00:00Z", abnormalCount: 1, results, ...overrides });
}

async function renderReview(detail: InspectionDetail) {
  inspectionApi.get.mockResolvedValue(detail);
  renderWithProviders(<InspectionReview inspectionId="i1" backHref="/admin/approvals" backLabel="承認待ちへ戻る" />);
  await screen.findByRole("heading", { name: /AC-001/ });
}

const approveDialog = () => screen.getByRole("dialog", { name: "この点検を承認しますか？", hidden: true });
const returnDialog = () => screen.getByRole("dialog", { name: "差戻し", hidden: true });
const inDialog = (dialog: HTMLElement, name: string) => within(dialog).getByRole("button", { name, hidden: true });
const stale = () => new ApiError({ status: 409, code: "stale_revision", detail: "他の端末で更新されています。" });

beforeEach(() => {
  inspectionApi.get.mockReset();
  inspectionApi.approve.mockReset();
  inspectionApi.returnForCorrection.mockReset();
  auditApi.search.mockReset().mockResolvedValue({ items: [], page: 1, pageSize: 100, totalCount: 0, sort: "occurredAsc" });
});

describe("InspectionReview（承認・差戻し）", () => {
  it("承認待ちでは結果と異常件数を示し、承認・差戻しの操作を出す", async () => {
    await renderReview(completed());
    expect(screen.getByText(/異常が 1 件あります/)).toBeTruthy();
    expect(screen.getByText("負荷運転中に測定", { exact: false })).toBeTruthy();
    expect(screen.getByRole("button", { name: "承認する" })).toBeTruthy();
    expect(screen.getByRole("button", { name: "差し戻す" })).toBeTruthy();
    expect(screen.getByRole("link", { name: /承認待ちへ戻る/ }).getAttribute("href")).toBe("/admin/approvals");
  });

  it.each([
    ["実施中", { status: "InProgress" as const }],
    ["差戻し中", { status: "Returned" as const }],
    ["承認済み", { status: "Approved" as const }],
    ["予定が取消済み", { isScheduleCancelled: true }],
  ])("%sは判断の操作を出さない", async (_, overrides) => {
    await renderReview(completed(overrides));
    expect(screen.queryByRole("button", { name: "承認する" })).toBeNull();
    expect(screen.queryByRole("button", { name: "差し戻す" })).toBeNull();
  });

  it("承認は確認してから、表示したときの Revision で送る", async () => {
    await renderReview(completed());
    fireEvent.click(screen.getByRole("button", { name: "承認する" }));
    expect(within(approveDialog()).getByText("異常が 1 件含まれています。")).toBeTruthy();
    expect(inspectionApi.approve).not.toHaveBeenCalled();

    inspectionApi.approve.mockResolvedValue({ id: "i1", status: "Approved", revision: 6 });
    inspectionApi.get.mockResolvedValue(completed({ status: "Approved", revision: 6 }));
    fireEvent.click(inDialog(approveDialog(), "承認する"));

    expect((await screen.findByRole("status")).textContent).toBe("承認しました。");
    expect(inspectionApi.approve).toHaveBeenCalledWith("i1", 5);
    await waitFor(() => expect(screen.queryByRole("button", { name: "承認する" })).toBeNull());
  });

  it("確認で「やめる」を選べば承認しない", async () => {
    await renderReview(completed());
    fireEvent.click(screen.getByRole("button", { name: "承認する" }));
    fireEvent.click(inDialog(approveDialog(), "やめる"));
    expect(inspectionApi.approve).not.toHaveBeenCalled();
  });

  it("他の管理者が先に処理していたら警告し、最新を読み込める", async () => {
    await renderReview(completed());
    inspectionApi.approve.mockRejectedValue(stale());
    fireEvent.click(screen.getByRole("button", { name: "承認する" }));
    fireEvent.click(inDialog(approveDialog(), "承認する"));

    const alert = await screen.findByRole("alert");
    expect(alert.textContent).toContain("この点検は他の操作で更新されています。");

    inspectionApi.get.mockResolvedValue(completed({ status: "Returned", revision: 6, returnReason: "再測定してください" }));
    fireEvent.click(within(alert).getByRole("button", { name: "最新の内容を読み込む" }));
    expect((await screen.findByRole("note")).textContent).toContain("再測定してください");
    expect(screen.queryByRole("button", { name: "承認する" })).toBeNull();
  });

  it("状態が変わっていて操作できない（invalid_transition）ときも同じ警告にする", async () => {
    await renderReview(completed());
    inspectionApi.approve.mockRejectedValue(new ApiError({ status: 409, code: "invalid_transition" }));
    fireEvent.click(screen.getByRole("button", { name: "承認する" }));
    fireEvent.click(inDialog(approveDialog(), "承認する"));
    expect((await screen.findByRole("alert")).textContent).toContain("最新の内容を読み込んでから判断してください。");
  });

  it("差戻しは理由（前後の空白を除く）と Revision を送る", async () => {
    await renderReview(completed());
    fireEvent.click(screen.getByRole("button", { name: "差し戻す" }));
    const reason = within(returnDialog()).getByLabelText(/差戻し理由/) as HTMLTextAreaElement;
    fireEvent.change(reason, { target: { value: "  吐出圧力を負荷運転中に再測定してください。 " } });
    expect(within(returnDialog()).getByText("担当者に表示されます。21／500文字")).toBeTruthy();

    inspectionApi.returnForCorrection.mockResolvedValue({ id: "i1", status: "Returned", revision: 6 });
    fireEvent.click(inDialog(returnDialog(), "差し戻す"));

    expect((await screen.findByRole("status")).textContent).toContain("差し戻しました。");
    expect(inspectionApi.returnForCorrection).toHaveBeenCalledWith("i1", 5, "吐出圧力を負荷運転中に再測定してください。");
  });

  it("理由が500文字を超えたら、その場で知らせる", async () => {
    await renderReview(completed());
    fireEvent.click(screen.getByRole("button", { name: "差し戻す" }));
    const reason = within(returnDialog()).getByLabelText(/差戻し理由/);
    fireEvent.change(reason, { target: { value: "あ".repeat(501) } });
    expect(reason.getAttribute("aria-invalid")).toBe("true");
    expect(within(returnDialog()).getByRole("alert", { hidden: true }).textContent).toBe("500文字以内で入力してください。");

    fireEvent.change(reason, { target: { value: "あ".repeat(500) } });
    expect(reason.getAttribute("aria-invalid")).toBe("false");
  });

  it("理由の不備（422）はダイアログの中に出し、ダイアログは閉じない", async () => {
    await renderReview(completed());
    fireEvent.click(screen.getByRole("button", { name: "差し戻す" }));
    inspectionApi.returnForCorrection.mockRejectedValue(new ApiError({ status: 422, code: "validation_failed", detail: "差戻し理由を入力してください。" }));
    fireEvent.click(inDialog(returnDialog(), "差し戻す"));

    expect((await within(returnDialog()).findByRole("alert", { hidden: true })).textContent).toBe("差戻し理由を入力してください。");
    expect((returnDialog() as HTMLDialogElement).open).toBe(true);
    // 画面上部の警告には出さない（警告はダイアログ内の1つだけ）
    expect(screen.getAllByRole("alert", { hidden: true }).every((a) => returnDialog().contains(a))).toBe(true);
  });

  it("差戻しで先に処理されていたら、ダイアログを閉じて警告する", async () => {
    await renderReview(completed());
    fireEvent.click(screen.getByRole("button", { name: "差し戻す" }));
    fireEvent.change(within(returnDialog()).getByLabelText(/差戻し理由/), { target: { value: "再測定" } });
    inspectionApi.returnForCorrection.mockRejectedValue(stale());
    fireEvent.click(inDialog(returnDialog(), "差し戻す"));

    expect((await screen.findByRole("alert")).textContent).toContain("この点検は他の操作で更新されています。");
    expect(screen.queryByRole("dialog", { name: "差戻し", hidden: true })).toBeNull(); // 閉じると中身も消える
  });

  it("再完了した点検には前回の差戻し理由を出す", async () => {
    await renderReview(completed({ returnReason: "写真を追加してください" }));
    const note = screen.getByRole("note");
    expect(note.textContent).toContain("前回の差戻し理由");
    expect(note.textContent).toContain("写真を追加してください");
  });
});
