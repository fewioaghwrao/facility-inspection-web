import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { ApiError } from "@/lib/api/errors";
import type { TemplateDetail } from "@/lib/api/types";
import { renderWithProviders } from "@/test-utils";

const templateApi = vi.hoisted(() => ({
  get: vi.fn(),
  search: vi.fn(),
  updateDraft: vi.fn(),
  publish: vi.fn(),
  deleteDraft: vi.fn(),
  createNextVersion: vi.fn(),
  setActive: vi.fn(),
}));
const push = vi.fn();
vi.mock("next/navigation", () => ({ useRouter: () => ({ push, replace: vi.fn() }) }));
vi.mock("@/lib/api/endpoints", () => ({ templateApi }));

const { TemplateEditor } = await import("./TemplateEditor");

function draft(overrides: Partial<TemplateDetail> = {}): TemplateDetail {
  return {
    id: "tp2",
    templateCode: "AIR-COMPRESSOR-DAILY",
    name: "エアコンプレッサー日常点検",
    equipmentType: "AirCompressor",
    version: 2,
    isActive: false,
    isPublished: false,
    publishedAtUtc: null,
    createdAtUtc: "2026-11-29T00:00:00Z",
    updatedAtUtc: null,
    items: [
      { id: "t1", itemName: "外観・異音", inputType: "NormalAbnormal", unit: null, minimumValue: null, maximumValue: null, displayOrder: 0, isRequired: true, isActive: true, description: null },
      { id: "t2", itemName: "吐出圧力", inputType: "Numeric", unit: "MPa", minimumValue: 0.6, maximumValue: 0.8, displayOrder: 1, isRequired: true, isActive: true, description: null },
    ],
    ...overrides,
  };
}
const published = (overrides: Partial<TemplateDetail> = {}) =>
  draft({ id: "tp1", version: 1, isPublished: true, isActive: true, publishedAtUtc: "2026-11-01T00:00:00Z", ...overrides });

async function renderEditor(t: TemplateDetail) {
  templateApi.get.mockResolvedValue(t);
  renderWithProviders(<TemplateEditor templateId={t.id} />);
  await screen.findByRole("heading", { name: new RegExp(`第${t.version}版`) });
}

const names = () => screen.getAllByLabelText("項目名") as HTMLInputElement[];
const button = (name: string) => screen.getByRole("button", { name }) as HTMLButtonElement;
const confirmIn = (title: string, name: string) =>
  fireEvent.click(within(screen.getByRole("dialog", { name: title, hidden: true })).getByRole("button", { name, hidden: true }));

beforeEach(() => {
  for (const fn of Object.values(templateApi)) fn.mockReset();
  templateApi.search.mockResolvedValue({ items: [], page: 1, pageSize: 50, totalCount: 0, sort: "code" });
  push.mockReset();
});

describe("TemplateEditor（点検票の編集）", () => {
  describe("下書き", () => {
    it("保存は変更があるときだけ、公開は保存済みのときだけ押せる", async () => {
      await renderEditor(draft());
      expect(button("下書き保存").disabled).toBe(true);
      expect(button("公開する").disabled).toBe(false);
      expect(screen.getByText("保存済み")).toBeTruthy();

      fireEvent.change(names()[0]!, { target: { value: "外観・異音・振動" } });
      expect(button("下書き保存").disabled).toBe(false);
      expect(button("公開する").disabled).toBe(true);
      expect(screen.getByText("未保存の変更があります")).toBeTruthy();
    });

    it("項目の追加・並べ替え・削除をして、その順で保存する", async () => {
      await renderEditor(draft());
      fireEvent.click(button("項目を追加"));
      fireEvent.change(names()[2]!, { target: { value: "ドレン排出" } });
      fireEvent.change(screen.getAllByLabelText("入力種別")[2]!, { target: { value: "DoneNotDone" } });
      fireEvent.click(button("3番目を上へ"));
      expect(names().map((n) => n.value)).toEqual(["外観・異音", "ドレン排出", "吐出圧力"]);
      expect(button("1番目を上へ").disabled).toBe(true);
      expect(button("3番目を下へ").disabled).toBe(true);

      fireEvent.click(screen.getAllByRole("button", { name: "削除" })[0]!);
      expect(names().map((n) => n.value)).toEqual(["ドレン排出", "吐出圧力"]);

      templateApi.updateDraft.mockResolvedValue(draft({ updatedAtUtc: "2026-11-30T00:00:00Z" }));
      fireEvent.click(button("下書き保存"));
      expect((await screen.findByRole("status")).textContent).toBe("下書きを保存しました。");
      const [id, body] = templateApi.updateDraft.mock.calls[0]!;
      expect(id).toBe("tp2");
      expect(body.items.map((i: { itemName: string; inputType: string; displayOrder: number }) => [i.itemName, i.inputType, i.displayOrder])).toEqual([
        ["ドレン排出", "DoneNotDone", 0],
        ["吐出圧力", "Numeric", 1],
      ]);
    });

    it("数値を選ぶと下限・上限・単位の欄が出て、数値以外に戻すと消える", async () => {
      await renderEditor(draft());
      expect(screen.getAllByLabelText("下限")).toHaveLength(1);
      fireEvent.change(screen.getAllByLabelText("入力種別")[0]!, { target: { value: "Numeric" } });
      expect(screen.getAllByLabelText("下限")).toHaveLength(2);
      fireEvent.change(screen.getAllByLabelText("入力種別")[1]!, { target: { value: "Text" } });
      expect(screen.getAllByLabelText("下限")).toHaveLength(1);
    });

    it("下限が上限より大きいと保存せず、その行に理由を出す", async () => {
      await renderEditor(draft());
      fireEvent.change(screen.getByLabelText("下限"), { target: { value: "0.9" } });
      fireEvent.click(button("下書き保存"));

      const alerts = await screen.findAllByRole("alert");
      expect(alerts.map((a) => a.textContent)).toEqual([
        "入力内容に誤りがあります。赤く表示された項目を確認してください。",
        "下限は上限以下にしてください。",
      ]);
      expect(templateApi.updateDraft).not.toHaveBeenCalled();
    });

    it("項目名が空・数値でない基準も保存しない", async () => {
      await renderEditor(draft());
      fireEvent.change(names()[0]!, { target: { value: " " } });
      fireEvent.change(screen.getByLabelText("上限"), { target: { value: "0.8MPa" } });
      fireEvent.click(button("下書き保存"));
      expect(await screen.findByText("項目名を入力してください。")).toBeTruthy();
      expect(screen.getByText("下限・上限は数値で入力してください。")).toBeTruthy();
      expect(templateApi.updateDraft).not.toHaveBeenCalled();
    });

    it("保存の失敗はサーバーの理由を出す", async () => {
      await renderEditor(draft());
      fireEvent.change(names()[0]!, { target: { value: "外観" } });
      templateApi.updateDraft.mockRejectedValue(new ApiError({ status: 409, code: "template_published", detail: "公開済みの版は変更できません。" }));
      fireEvent.click(button("下書き保存"));
      expect((await screen.findByRole("alert")).textContent).toBe("公開済みの版は変更できません。");
    });

    it("公開は確認してから。既定は「公開と同時に使用中にする」", async () => {
      await renderEditor(draft());
      fireEvent.click(button("公開する"));
      const dialog = screen.getByRole("dialog", { name: "この版を公開しますか？", hidden: true });
      const activate = within(dialog).getByRole("checkbox", { hidden: true }) as HTMLInputElement;
      expect(activate.checked).toBe(true);

      templateApi.publish.mockResolvedValue(published({ id: "tp2", version: 2 }));
      confirmIn("この版を公開しますか？", "公開する");
      expect((await screen.findByRole("status")).textContent).toContain("公開して使用中にしました。");
      expect(templateApi.publish).toHaveBeenCalledWith("tp2", true);
    });

    it("使用中にせずに公開することもできる", async () => {
      await renderEditor(draft());
      fireEvent.click(button("公開する"));
      const dialog = screen.getByRole("dialog", { name: "この版を公開しますか？", hidden: true });
      fireEvent.click(within(dialog).getByRole("checkbox", { hidden: true }));
      templateApi.publish.mockResolvedValue(published({ id: "tp2", version: 2, isActive: false }));
      confirmIn("この版を公開しますか？", "公開する");
      expect((await screen.findByRole("status")).textContent).toBe("公開しました。");
      expect(templateApi.publish).toHaveBeenCalledWith("tp2", false);
    });

    it("有効な項目が1つも無ければ公開できない", async () => {
      await renderEditor(draft({ items: draft().items.map((i) => ({ ...i, isActive: false })) }));
      expect(button("公開する").disabled).toBe(true);
    });

    it("下書きの削除は確認してから行い、一覧へ戻る", async () => {
      await renderEditor(draft());
      fireEvent.click(button("下書きを削除"));
      expect(templateApi.deleteDraft).not.toHaveBeenCalled();
      templateApi.deleteDraft.mockResolvedValue(undefined);
      confirmIn("この下書きを削除しますか？", "削除する");
      await waitFor(() => expect(push).toHaveBeenCalledWith("/admin/templates"));
      expect(templateApi.deleteDraft).toHaveBeenCalledWith("tp2");
    });
  });

  describe("公開済みの版", () => {
    it("編集欄は出さず、判定基準を読める形で表示する", async () => {
      await renderEditor(published());
      expect(screen.queryAllByLabelText("項目名")).toHaveLength(0);
      expect(screen.queryByRole("button", { name: "下書き保存" })).toBeNull();
      expect(screen.getByText(/数値 0\.6～0\.8 MPa・必須/)).toBeTruthy();
    });

    it("新しい版を作って、その編集画面へ移る", async () => {
      await renderEditor(published());
      templateApi.createNextVersion.mockResolvedValue(draft({ id: "tp3", version: 3 }));
      fireEvent.click(button("新しい版を作成"));
      await waitFor(() => expect(push).toHaveBeenCalledWith("/admin/templates/tp3"));
      expect(templateApi.createNextVersion).toHaveBeenCalledWith("tp1");
    });

    it("使用をやめるのは確認してから", async () => {
      await renderEditor(published());
      fireEvent.click(button("使用をやめる"));
      expect(templateApi.setActive).not.toHaveBeenCalled();
      templateApi.setActive.mockResolvedValue(published({ isActive: false }));
      confirmIn("この版の使用をやめますか？", "使用をやめる");
      expect((await screen.findByRole("status")).textContent).toBe("この版を使わないようにしました。");
      expect(templateApi.setActive).toHaveBeenCalledWith("tp1", false);
    });

    it("使っていない版は確認なしで使用中に戻せる", async () => {
      await renderEditor(published({ isActive: false }));
      templateApi.setActive.mockResolvedValue(published({ isActive: true }));
      fireEvent.click(button("この版を使用中にする"));
      expect((await screen.findByRole("status")).textContent).toBe("この版を使用中にしました。");
      expect(templateApi.setActive).toHaveBeenCalledWith("tp1", true);
    });
  });
});
