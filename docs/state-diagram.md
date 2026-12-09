# 状態遷移図

Facility Inspection Web で状態を持つデータの遷移をまとめた文書です。中心は点検（実績）の状態で、あわせて予定・点検票・設備・写真の状態を示します。

- 正本：ドメイン層の実装（`backend/src/FacilityInspection.Domain/`）。許されていない遷移はサーバーが拒否します（`409 invalid_transition`）
- 画面のボタンを隠すのは補助で、権限と状態の判定はすべて API で行います

テーブルと列は [ER 図](er-diagram.md)、全体構成は [アーキテクチャ](architecture.md) を参照してください。

## 目次

1. [点検（実績）](#1-点検実績)
2. [点検予定](#2-点検予定)
3. [点検票](#3-点検票)
4. [設備](#4-設備)
5. [写真の保存状態](#5-写真の保存状態)

---

## 1. 点検（実績）

`inspections.status`。予定を作ると同時に「未実施」の実績が 1 件作られます。

```mermaid
stateDiagram-v2
    direction LR
    state "未実施" as NotStarted
    state "実施中" as InProgress
    state "完了（承認待ち）" as Completed
    state "差戻し" as Returned
    state "承認済み" as Approved

    [*] --> NotStarted : 予定の作成
    NotStarted --> InProgress : 点検を開始
    InProgress --> NotStarted : 開始を取り消す
    InProgress --> Completed : 完了する
    Completed --> Approved : 承認する
    Completed --> Returned : 差し戻す
    Returned --> InProgress : 再開して修正
    Approved --> [*]

    note right of InProgress
        下書き保存・写真の追加/削除ができる
        （状態は変わらず更新番号だけ進む）
    end note
```

### 1.1 遷移の一覧

| # | 遷移 | 操作（画面のボタン） | 誰が | 条件・処理 |
|---|---|---|---|---|
| 1 | （開始）→ 未実施 | 予定の作成 | 管理者／一括登録 | 予定と実績を同じトランザクションで作る。`revision = 1` |
| 2 | 未実施 → 実施中 | 「点検を開始」 | 予定の担当者 | 確認ダイアログあり。初回は点検票の有効な項目から空の結果を作る（項目名・基準値の写しを含む）。実施者と開始日時を記録 |
| 3 | 実施中 → 実施中 | 「下書き保存」、写真の追加・削除 | 実施者 | 全項目をまとめて送る。必須が未入力でも保存できる。異常はサーバーで判定 |
| 4 | 実施中 → 未実施 | 「開始を取り消す」 | 実施者 | 初回の開始であること（差戻し後の再開ではない）、値・コメント・写真がどれも無いこと。空の結果を削除し、実施者・開始日時を外す |
| 5 | 実施中 → 完了 | 「完了する」 | 実施者 | 確認ダイアログあり。必須項目がすべて入力済み。未保存の変更があれば先に保存してから完了する |
| 6 | 完了 → 承認済み | 「承認する」 | 保全管理者 | 確認ダイアログあり。承認日時を記録 |
| 7 | 完了 → 差戻し | 「差し戻す」 | 保全管理者 | 理由は 1〜500 文字（前後の空白を除く）。担当者の画面に理由を表示 |
| 8 | 差戻し → 実施中 | 「差戻しを修正」「再開して修正」 | 実施者 | 確認なしで再開。前回の入力は残る。以後は開始の取消はできない |
| 9 | 承認済み | — | — | 終点。以後は誰も変更できない |

### 1.2 すべての遷移に共通する規則

| 規則 | 内容 |
|---|---|
| 更新番号（Revision） | 状態の変更、下書き保存、写真の追加・削除のたびに 1 増える。画面に表示したときの番号と一致しなければ `409 stale_revision` を返し、画面は「最新の内容を読み込む」を案内する |
| 担当者の確認 | 点検担当者が操作できるのは、自分に割り当てられた点検だけ。ほかの担当者が開始した点検は開始できない |
| 編集できる状態 | 結果と写真を変更できるのは「実施中」だけ |
| 同時操作 | 承認と差戻しが同時に送られても、成功するのはどちらか一方（もう一方は 409） |
| 監査 | すべての遷移を操作履歴に記録する（開始、開始取消、下書き保存、完了、承認、差戻し、再開、写真の追加・削除）。記録できなければ遷移も取り消す |

### 1.3 画面での見え方

| 状態 | 点検担当者の画面 | 保全管理者の画面 |
|---|---|---|
| 未実施 | 今日の点検に「点検を開始」 | 期限を過ぎると未実施一覧に出る |
| 実施中 | 「入力を再開」で入力画面へ。入力がなければ「開始を取り消す」も出る | 点検実施状況で確認できる |
| 完了 | 閲覧のみ（「結果を見る」） | 承認待ち一覧に出る（完了の古い順）。異常があれば異常一覧にも出る |
| 差戻し | 理由を表示し「差戻しを修正」 | ダッシュボードの差戻し件数に出る |
| 承認済み | 閲覧のみ | 閲覧のみ |

## 2. 点検予定

`inspection_schedules.is_cancelled`。予定は削除せず、取消として残します。

```mermaid
stateDiagram-v2
    direction LR
    state "有効" as Active
    state "取消済み" as Cancelled

    [*] --> Active : 予定を追加
    Active --> Cancelled : 取り消す
    Cancelled --> [*]

    note right of Active
        変更・取消は実績が未実施のときだけ
    end note
```

| 規則 | 内容 |
|---|---|
| 変更・取消の条件 | 実績が「未実施」のときだけ。点検を開始した後は変更も取消もできない |
| 開始との競合 | 予定の変更・取消は実績の更新番号も進める。担当者の開始と同時に起きた場合は、どちらか一方が 409 になる |
| 取消後 | 取消済みの予定は変更できない。同じ設備・同じ日に新しい予定を作れる（一意制約は有効な予定だけが対象） |
| 予定を作れる設備 | 稼働中の設備だけ（4 章） |

## 3. 点検票

`inspection_templates.published_at_utc`（NULL は下書き）と `is_active`（使用中）。

```mermaid
stateDiagram-v2
    direction LR
    state "下書き" as Draft
    state "公開済み" as Published {
        state "使用中" as InUse
        state "使用停止" as NotInUse
        InUse --> NotInUse : 使用をやめる
        NotInUse --> InUse : この版を使用中にする
    }

    state "削除" as Deleted

    [*] --> Draft : 新規作成／新しい版を作成
    Draft --> InUse : 公開する（使用中にする）
    Draft --> NotInUse : 公開する（使用中にしない）
    Draft --> Deleted : 下書きを削除
    Deleted --> [*]

    note left of Draft
        下書き保存で項目を編集できる
    end note
```

| 規則 | 内容 |
|---|---|
| 公開の条件 | 有効な点検項目が 1 件以上あること |
| 公開後 | 項目・判定基準は変更できない。変える場合は「新しい版を作成」で次の版の下書きを作る |
| 使用中の版 | 同じ点検票（コード）で使用中にできる版は 1 つだけ（DB の部分一意制約で保証） |
| 予定との関係 | 予定は使用中の版から選び、その版を固定して参照する。版を使用停止にしても、作成済みの予定と過去の点検はその版のまま |
| 削除 | 削除できるのは下書きだけ（予定や結果から参照されないため） |

## 4. 設備

`equipments.status`。

```mermaid
stateDiagram-v2
    state "稼働中" as InService
    state "整備中" as UnderMaintenance
    state "停止" as Suspended
    state "廃止" as Retired

    [*] --> InService : 設備を追加
    InService --> UnderMaintenance
    UnderMaintenance --> InService
    InService --> Suspended
    Suspended --> InService
    UnderMaintenance --> Suspended
    Suspended --> UnderMaintenance
    InService --> Retired
    UnderMaintenance --> Retired
    Suspended --> Retired
    Retired --> [*]
```

| 規則 | 内容 |
|---|---|
| 変更 | 設備台帳の編集で稼働状態を変える。稼働中・整備中・停止は相互に切り替えられる |
| 廃止 | 廃止にすると、以後は状態を変更できない |
| 予定 | 新しい予定を作れるのは稼働中の設備だけ。予定の変更画面では、稼働中でなくなった設備も「稼働中ではありません」と表示する |

## 5. 写真の保存状態

`inspection_photos.storage_state`。ファイルと DB は 1 つのトランザクションにできないため、状態と定期ジョブ（整合ジョブ）で整合を取ります。

```mermaid
stateDiagram-v2
    direction LR
    state "保存処理中（Staging）" as Staging
    state "表示可（Ready）" as Ready
    state "削除処理中（PendingDelete）" as PendingDelete

    [*] --> Staging : アップロード
    Staging --> Ready : active へ確定
    Ready --> PendingDelete : 削除する
    PendingDelete --> [*] : trash へ退避

    note right of Staging
        確定が途中で失敗しても
        整合ジョブが確定する
    end note
```

| 規則 | 内容 |
|---|---|
| 流れ | アップロード時に形式・サイズ・画像内容を検証して staging に保存し、DB に記録してから active へ確定する。削除はまず `PendingDelete` にして画面から外し、ファイルは trash へ退避して 30 日後に物理削除する |
| 表示 | 画面に出るのは `Ready` だけ。`Staging` のままのときは「写真を保存処理中です」と案内する |
| 整合ジョブ | API の中で定期実行する。`Staging` のまま残った写真の確定、`PendingDelete` のファイルの退避、DB から参照されない staging ファイルの整理（1 時間後）、trash の物理削除（30 日後） |
| 追加・削除の条件 | 点検が「実施中」のときだけ。どちらも点検の更新番号を進め、操作履歴に記録する |
| 上限 | 1 枚 10MB、1 項目 10 枚まで。同じ項目に同じ内容（SHA-256 が同じ）の写真は重ねて登録しない |
