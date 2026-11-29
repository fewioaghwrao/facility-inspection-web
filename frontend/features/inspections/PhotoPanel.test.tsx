import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { ApiError } from "@/lib/api/errors";
import type { InspectionPhoto } from "@/lib/api/types";
import { renderWithProviders } from "@/test-utils";

const photoApi = vi.hoisted(() => ({ upload: vi.fn(), remove: vi.fn() }));
vi.mock("@/lib/api/endpoints", () => ({ photoApi }));

const { PhotoPanel } = await import("./PhotoPanel");

const photo: InspectionPhoto = {
  id: "p1",
  caption: "圧力計の指示",
  contentType: "image/jpeg",
  fileSize: 1000,
  displayOrder: 0,
  capturedAtUtc: "2026-11-30T00:10:00Z",
  contentUrl: "/api/v1/photos/p1/content",
};
const uploaded = (state: "Ready" | "Staging") => ({
  photoId: "p2",
  inspectionId: "i1",
  inspectionResultId: "r2",
  revision: 4,
  storageState: state,
  contentType: "image/jpeg",
  fileSize: 2000,
  width: 3,
  height: 2,
  contentUrl: "/api/v1/photos/p2/content",
});

function renderPanel(props: Partial<React.ComponentProps<typeof PhotoPanel>> = {}) {
  const onChanged = vi.fn().mockResolvedValue(undefined);
  renderWithProviders(
    <PhotoPanel inspectionId="i1" resultId="r2" itemName="吐出圧力" photos={[]} revision={3} editable onChanged={onChanged} {...props} />,
  );
  return { onChanged };
}

const choose = (file: File) =>
  fireEvent.change(screen.getByLabelText("吐出圧力の写真を追加"), { target: { files: [file] } });

beforeEach(() => {
  photoApi.upload.mockReset();
  photoApi.remove.mockReset();
});

describe("PhotoPanel", () => {
  it("選んだ写真を今の Revision で送り、終わったら詳細を読み直す", async () => {
    const { onChanged } = renderPanel();
    const input = screen.getByLabelText("吐出圧力の写真を追加") as HTMLInputElement;
    expect(input.accept).toBe("image/jpeg,image/png,image/webp");
    expect(input.getAttribute("capture")).toBe("environment"); // スマートフォンはカメラが開く

    photoApi.upload.mockResolvedValue(uploaded("Ready"));
    const file = new File(["x"], "現場.jpg", { type: "image/jpeg" });
    choose(file);

    await waitFor(() => expect(onChanged).toHaveBeenCalled());
    expect(photoApi.upload).toHaveBeenCalledWith("i1", "r2", file, 3);
    expect(screen.queryByRole("alert")).toBeNull();
  });

  it("保存処理中の写真は、しばらくすると表示される旨を出す", async () => {
    renderPanel();
    photoApi.upload.mockResolvedValue(uploaded("Staging"));
    choose(new File(["x"], "a.jpg", { type: "image/jpeg" }));
    expect((await screen.findByRole("alert")).textContent).toBe("写真を保存処理中です。しばらくすると表示されます。");
  });

  it("送信に失敗したらサーバーの理由を表示する", async () => {
    renderPanel();
    photoApi.upload.mockRejectedValue(new ApiError({ status: 413, code: "photo_too_large", detail: "写真は10MBまでです。" }));
    choose(new File(["x"], "big.jpg", { type: "image/jpeg" }));
    expect((await screen.findByRole("alert")).textContent).toBe("写真は10MBまでです。");
  });

  it("削除は確認してから、今の Revision で行う", async () => {
    const { onChanged } = renderPanel({ photos: [photo] });
    expect(screen.getByRole("img", { name: "圧力計の指示" }).getAttribute("src")).toBe(photo.contentUrl);
    expect(screen.getByText("1枚")).toBeTruthy();

    fireEvent.click(screen.getByRole("button", { name: "吐出圧力の写真を削除" }));
    expect(photoApi.remove).not.toHaveBeenCalled();
    photoApi.remove.mockResolvedValue(undefined);
    const dialog = screen.getByRole("dialog", { name: "写真を削除しますか？", hidden: true });
    fireEvent.click(within(dialog).getByRole("button", { name: "削除する", hidden: true }));

    await waitFor(() => expect(onChanged).toHaveBeenCalled());
    expect(photoApi.remove).toHaveBeenCalledWith("p1", 3);
  });

  it("閲覧のみでは追加・削除できず、写真が無ければ何も表示しない", () => {
    const { unmount } = renderWithProviders(
      <PhotoPanel inspectionId="i1" resultId="r2" itemName="吐出圧力" photos={[photo]} revision={3} editable={false} onChanged={vi.fn()} />,
    );
    expect(screen.getByRole("img", { name: "圧力計の指示" })).toBeTruthy();
    expect(screen.queryByLabelText("吐出圧力の写真を追加")).toBeNull();
    expect(screen.queryByRole("button", { name: "吐出圧力の写真を削除" })).toBeNull();
    unmount();

    const { container } = renderWithProviders(
      <PhotoPanel inspectionId="i1" resultId="r2" itemName="吐出圧力" photos={[]} revision={3} editable={false} onChanged={vi.fn()} />,
    );
    expect(container.innerHTML).toBe("");
  });
});
