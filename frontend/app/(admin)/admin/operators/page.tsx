"use client";

import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { operatorApi } from "@/lib/api/endpoints";
import { errorMessage } from "@/lib/api/errors";
import type { Operator, Role } from "@/lib/api/types";
import { formatDateTimeJa } from "@/lib/format";
import { roleLabels } from "@/lib/labels";
import { ConfirmDialog } from "@/components/ConfirmDialog";
import { Field, fieldError, FormDialog } from "@/components/FormDialog";
import { PageHeader } from "@/components/PageHeader";
import { Pagination } from "@/components/Pagination";
import { EmptyState, ErrorState, LoadingState } from "@/components/StateViews";
import { useAuth } from "@/features/auth/AuthProvider";
import { ActiveBadge } from "@/features/admin/masters/ActiveBadge";

const PASSWORD_HINT = "10文字以上で、数字と英小文字を含めてください。";

/** 担当者管理（ADM-211 / WEB-ADM-012） */
export default function OperatorsPage() {
  const { me } = useAuth();
  const queryClient = useQueryClient();
  const [role, setRole] = useState<Role | "">("");
  const [q, setQ] = useState("");
  const [includeInactive, setIncludeInactive] = useState(true);
  const [page, setPage] = useState(1);
  const [dialog, setDialog] = useState<{ kind: "create" } | { kind: "edit" | "password" | "toggle"; op: Operator } | null>(null);
  const [notice, setNotice] = useState<{ kind: "info" | "error"; text: string } | null>(null);
  const query = { role: role || undefined, q: q || undefined, includeInactive, page, pageSize: 20 };
  const { data, error, isPending, isFetching, refetch } = useQuery({
    queryKey: ["masters", "operators", query],
    queryFn: () => operatorApi.search(query),
    placeholderData: keepPreviousData,
  });
  const done = async (text: string) => {
    setDialog(null);
    setNotice({ kind: "info", text });
    await Promise.all([queryClient.invalidateQueries({ queryKey: ["masters"] }), queryClient.invalidateQueries({ queryKey: ["options"] })]);
  };
  const toggle = useMutation({
    mutationFn: (op: Operator) => operatorApi.setActive(op.id, !op.isActive),
    onSuccess: (op) => done(`${op.displayName}を${op.isActive ? "有効" : "無効"}にしました。${op.isActive ? "" : "ログイン中の場合も次の操作からログアウトされます。"}`),
    onError: (e) => {
      setDialog(null);
      setNotice({ kind: "error", text: errorMessage(e) });
    },
  });

  return (
    <div className="space-y-5">
      <PageHeader
        title="担当者"
        description="ログインできる担当者を管理します。削除はせず、不要になったら無効にします。"
        actions={
          <button type="button" className="btn btn-primary" onClick={() => setDialog({ kind: "create" })}>
            担当者を追加
          </button>
        }
      />
      <div className="flex flex-wrap items-end gap-3">
        <div className="w-full sm:w-48">
          <label htmlFor="op-role" className="label">
            ロール
          </label>
          <select id="op-role" className="field" value={role} onChange={(e) => (setRole(e.target.value as Role | ""), setPage(1))}>
            <option value="">すべて</option>
            <option value="Inspector">{roleLabels.Inspector}</option>
            <option value="MaintenanceManager">{roleLabels.MaintenanceManager}</option>
          </select>
        </div>
        <div className="w-full sm:w-64">
          <label htmlFor="op-q" className="label">
            ログインID・表示名
          </label>
          <input id="op-q" className="field" value={q} onChange={(e) => (setQ(e.target.value), setPage(1))} />
        </div>
        <label className="flex min-h-11 items-center gap-2 text-sm">
          <input type="checkbox" className="h-5 w-5" checked={includeInactive} onChange={(e) => (setIncludeInactive(e.target.checked), setPage(1))} />
          無効も表示
        </label>
      </div>
      {notice && (
        <p
          role={notice.kind === "info" ? "status" : "alert"}
          className={`rounded-[10px] border px-4 py-3 font-bold ${notice.kind === "info" ? "border-safe bg-safe-soft text-safe" : "border-danger bg-danger-soft text-danger"}`}
        >
          {notice.text}
        </p>
      )}
      {isPending ? (
        <LoadingState />
      ) : error ? (
        <ErrorState error={error} onRetry={() => refetch()} />
      ) : data.items.length === 0 ? (
        <div className="panel">
          <EmptyState title="条件に合う担当者はいません" />
        </div>
      ) : (
        <>
          <ul className="panel divide-y divide-line" aria-busy={isFetching}>
            {data.items.map((op) => {
              const self = op.id === me?.operatorId;
              return (
                <li key={op.id} className="flex flex-wrap items-center gap-x-4 gap-y-2 px-4 py-3">
                  <div className="min-w-0 flex-1">
                    <p>
                      <span className="font-bold">{op.displayName}</span>
                      <span className="ml-2 text-ink-muted">{op.loginId}</span>
                      {self && <span className="ml-2 text-sm text-ink-muted">（自分）</span>}
                    </p>
                    <p className="text-sm text-ink-muted">
                      {op.role ? roleLabels[op.role] : "ロールなし"}・最終ログイン {formatDateTimeJa(op.lastLoginAtUtc)}
                      {op.isLockedOut && <span className="ml-2 font-bold text-danger">ロック中（パスワード再設定で解除）</span>}
                    </p>
                  </div>
                  <ActiveBadge active={op.isActive} />
                  <div className="flex flex-wrap gap-2">
                    <button type="button" className="btn" onClick={() => setDialog({ kind: "edit", op })}>
                      編集
                    </button>
                    <button type="button" className="btn" onClick={() => setDialog({ kind: "password", op })}>
                      パスワード再設定
                    </button>
                    <button type="button" className="btn" onClick={() => setDialog({ kind: "toggle", op })} disabled={self && op.isActive}>
                      {op.isActive ? "無効にする" : "有効にする"}
                    </button>
                  </div>
                </li>
              );
            })}
          </ul>
          <Pagination page={data.page} pageSize={data.pageSize} totalCount={data.totalCount} onChange={setPage} disabled={isFetching} />
        </>
      )}

      {dialog?.kind === "create" && <CreateDialog onClose={() => setDialog(null)} onDone={(op) => done(`${op.displayName}（${op.loginId}）を追加しました。`)} />}
      {dialog?.kind === "edit" && <EditDialog op={dialog.op} onClose={() => setDialog(null)} onDone={(op) => done(`${op.displayName}を保存しました。`)} />}
      {dialog?.kind === "password" && (
        <PasswordDialog op={dialog.op} onClose={() => setDialog(null)} onDone={() => done(`${dialog.op.displayName}のパスワードを再設定しました。新しいパスワードを本人に伝えてください。`)} />
      )}
      <ConfirmDialog
        open={dialog?.kind === "toggle"}
        title={dialog?.kind === "toggle" ? `${dialog.op.displayName}を${dialog.op.isActive ? "無効" : "有効"}にしますか？` : ""}
        confirmLabel={dialog?.kind === "toggle" && dialog.op.isActive ? "無効にする" : "有効にする"}
        danger={dialog?.kind === "toggle" && dialog.op.isActive}
        busy={toggle.isPending}
        onConfirm={() => dialog?.kind === "toggle" && toggle.mutate(dialog.op)}
        onCancel={() => setDialog(null)}
      >
        {dialog?.kind === "toggle" && dialog.op.isActive
          ? "無効にするとログインできなくなり、ログイン中の場合も次の操作からログアウトされます。割り当て済みの予定はそのまま残ります。"
          : "有効にするとログインできるようになります。"}
      </ConfirmDialog>
    </div>
  );
}

function CreateDialog({ onClose, onDone }: { onClose: () => void; onDone: (op: Operator) => void }) {
  const [form, setForm] = useState({ loginId: "", displayName: "", role: "Inspector" as Role, password: "" });
  const create = useMutation({ mutationFn: () => operatorApi.create(form), onSuccess: onDone });
  const err = create.error;
  return (
    <FormDialog open title="担当者を追加" submitLabel="追加する" busy={create.isPending} error={err} onSubmit={() => create.mutate()} onClose={onClose}>
      <Field id="op-c-login" label="ログインID" required hint="英数字と - . _ @ が使えます。" error={fieldError(err, "loginId")}>
        <input id="op-c-login" className="field" autoComplete="off" value={form.loginId} onChange={(e) => setForm({ ...form, loginId: e.target.value })} maxLength={256} />
      </Field>
      <Field id="op-c-name" label="表示名" required error={fieldError(err, "displayName")}>
        <input id="op-c-name" className="field" value={form.displayName} onChange={(e) => setForm({ ...form, displayName: e.target.value })} maxLength={100} />
      </Field>
      <RoleSelect id="op-c-role" value={form.role} onChange={(role) => setForm({ ...form, role })} />
      <Field id="op-c-pass" label="初期パスワード" required hint={PASSWORD_HINT} error={fieldError(err, "password")}>
        <input id="op-c-pass" type="text" className="field" autoComplete="new-password" value={form.password} onChange={(e) => setForm({ ...form, password: e.target.value })} />
      </Field>
    </FormDialog>
  );
}

function EditDialog({ op, onClose, onDone }: { op: Operator; onClose: () => void; onDone: (op: Operator) => void }) {
  const [form, setForm] = useState({ displayName: op.displayName, role: op.role ?? ("Inspector" as Role) });
  const save = useMutation({ mutationFn: () => operatorApi.update(op.id, form), onSuccess: onDone });
  return (
    <FormDialog open title={`${op.loginId} を編集`} submitLabel="保存" busy={save.isPending} error={save.error} onSubmit={() => save.mutate()} onClose={onClose}>
      <Field id="op-e-name" label="表示名" required error={fieldError(save.error, "displayName")}>
        <input id="op-e-name" className="field" value={form.displayName} onChange={(e) => setForm({ ...form, displayName: e.target.value })} maxLength={100} />
      </Field>
      <RoleSelect id="op-e-role" value={form.role} onChange={(role) => setForm({ ...form, role })} />
      <p className="text-sm text-ink-muted">
        ロールの変更はログイン中の端末にも反映されます。保全管理者が0人になる変更と、未完了の点検が割り当てられた点検担当者のロール変更はできません。
      </p>
    </FormDialog>
  );
}

function PasswordDialog({ op, onClose, onDone }: { op: Operator; onClose: () => void; onDone: () => void }) {
  const [password, setPassword] = useState("");
  const reset = useMutation({ mutationFn: () => operatorApi.resetPassword(op.id, password), onSuccess: onDone });
  return (
    <FormDialog open title={`${op.displayName} のパスワード再設定`} submitLabel="再設定する" busy={reset.isPending} error={reset.error} onSubmit={() => reset.mutate()} onClose={onClose}>
      <Field id="op-p-pass" label="新しいパスワード" required hint={`${PASSWORD_HINT} ログイン中の端末は次の確認時にログアウトされ、ロックも解除されます。`} error={fieldError(reset.error, "password")}>
        <input id="op-p-pass" type="text" className="field" autoComplete="new-password" value={password} onChange={(e) => setPassword(e.target.value)} />
      </Field>
    </FormDialog>
  );
}

function RoleSelect({ id, value, onChange }: { id: string; value: Role; onChange: (role: Role) => void }) {
  return (
    <fieldset>
      <legend className="label">ロール</legend>
      <div className="grid grid-cols-2 gap-2">
        {(["Inspector", "MaintenanceManager"] as const).map((r) => (
          <label key={r} htmlFor={`${id}-${r}`} className={`flex min-h-11 items-center gap-2 rounded-md border px-3 ${value === r ? "border-primary bg-steel font-bold" : "border-line-strong"}`}>
            <input id={`${id}-${r}`} type="radio" name={id} className="h-5 w-5" checked={value === r} onChange={() => onChange(r)} />
            {roleLabels[r]}
          </label>
        ))}
      </div>
    </fieldset>
  );
}
