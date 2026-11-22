"use client";

import { useMutation } from "@tanstack/react-query";
import { useRef, useState } from "react";
import { photoApi } from "@/lib/api/endpoints";
import { errorMessage } from "@/lib/api/errors";
import type { InspectionPhoto } from "@/lib/api/types";
import { ConfirmDialog } from "@/components/ConfirmDialog";

/**
 * 項目ごとの写真（WEB-MEM-008）。追加・削除はその場で保存され、点検の Revision が進む。
 * 画像は認可付き API（/photos/{id}/content）から表示する。
 */
export function PhotoPanel({
  inspectionId,
  resultId,
  itemName,
  photos,
  revision,
  editable,
  onChanged,
}: {
  inspectionId: string;
  resultId: string;
  itemName: string;
  photos: InspectionPhoto[];
  revision: number;
  editable: boolean;
  /** Revision が変わったので詳細を読み直す */
  onChanged: () => Promise<unknown>;
}) {
  const input = useRef<HTMLInputElement>(null);
  const [error, setError] = useState<string | null>(null);
  const [toDelete, setToDelete] = useState<InspectionPhoto | null>(null);

  const upload = useMutation({
    mutationFn: (file: File) => photoApi.upload(inspectionId, resultId, file, revision),
    onSuccess: async (uploaded) => {
      setError(uploaded.storageState === "Ready" ? null : "写真を保存処理中です。しばらくすると表示されます。");
      await onChanged();
    },
    onError: (e) => setError(errorMessage(e)),
  });

  const remove = useMutation({
    mutationFn: (photo: InspectionPhoto) => photoApi.remove(photo.id, revision),
    onSuccess: async () => {
      setToDelete(null);
      await onChanged();
    },
    onError: (e) => {
      setToDelete(null);
      setError(errorMessage(e));
    },
  });

  if (!editable && photos.length === 0) return null;

  return (
    <div className="mt-4 border-t border-line pt-3">
      <div className="flex items-center gap-3">
        <p className="text-sm font-bold">写真 {photos.length > 0 && <span className="font-normal text-ink-muted">{photos.length}枚</span>}</p>
        {editable && (
          <>
            <input
              ref={input}
              type="file"
              accept="image/jpeg,image/png,image/webp"
              capture="environment"
              className="sr-only"
              aria-label={`${itemName}の写真を追加`}
              onChange={(e) => {
                const file = e.target.files?.[0];
                e.target.value = "";
                if (file) {
                  setError(null);
                  upload.mutate(file);
                }
              }}
            />
            <button type="button" className="btn ml-auto" onClick={() => input.current?.click()} disabled={upload.isPending}>
              {upload.isPending ? "送信しています…" : "写真を追加"}
            </button>
          </>
        )}
      </div>

      {photos.length > 0 && (
        <ul className="mt-3 grid grid-cols-3 gap-2 sm:grid-cols-4">
          {photos.map((p) => (
            <li key={p.id} className="relative">
              <a href={p.contentUrl} target="_blank" rel="noreferrer" className="block overflow-hidden rounded-md border border-line bg-steel">
                {/* 認可付き API の画像なので next/image の最適化は使わない */}
                {/* eslint-disable-next-line @next/next/no-img-element */}
                <img src={p.contentUrl} alt={p.caption ?? `${itemName}の写真`} className="aspect-square w-full object-cover" loading="lazy" />
              </a>
              {editable && (
                <button
                  type="button"
                  className="absolute top-1 right-1 rounded bg-surface/90 px-2 py-0.5 text-xs font-bold text-danger"
                  onClick={() => setToDelete(p)}
                  aria-label={`${itemName}の写真を削除`}
                >
                  削除
                </button>
              )}
            </li>
          ))}
        </ul>
      )}

      {error && (
        <p role="alert" className="mt-2 text-sm font-bold text-danger">
          {error}
        </p>
      )}

      <ConfirmDialog
        open={toDelete !== null}
        title="写真を削除しますか？"
        confirmLabel="削除する"
        danger
        busy={remove.isPending}
        onConfirm={() => toDelete && remove.mutate(toDelete)}
        onCancel={() => setToDelete(null)}
      >
        削除した写真は点検結果から外れます。
      </ConfirmDialog>
    </div>
  );
}
