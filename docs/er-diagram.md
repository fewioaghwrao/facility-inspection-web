# ER 図

Facility Inspection Web のデータモデルです。業務テーブル 11 個と、認証に使う ASP.NET Core Identity のテーブル 7 個からなります。

- DB：PostgreSQL 16（`facility_inspection_db`）
- 正本：EF Core のモデル（`backend/src/FacilityInspection.Infrastructure/Persistence/Migrations/InspectionDbContextModelSnapshot.cs`）。モデルと Migration の食い違いは CI で検査しています
- 列名・テーブル名はスネークケース。主キーは UUID（Identity の一部を除く）、日時はすべて UTC（`timestamptz`）

全体の構成は [アーキテクチャ](architecture.md)、状態の変わり方は [状態遷移図](state-diagram.md)、列ごとの業務上の意味は [詳細設計書 4 章](design/FacilityInspection_詳細設計書.md) を参照してください。

## 目次

1. [全体図](#1-全体図)
2. [マスタと点検票](#2-マスタと点検票)
3. [予定・点検・結果・写真](#3-予定点検結果写真)
4. [担当者・認証・監査](#4-担当者認証監査)
5. [制約](#5-制約)
6. [区分値](#6-区分値)
7. [設計上のポイント](#7-設計上のポイント)

---

## 1. 全体図

テーブル同士の関係だけを示します。列は 2〜4 章の図を参照してください。

```mermaid
erDiagram
    factory_sites ||--o{ locations : "設置場所"
    locations ||--o{ equipments : "設備"
    inspection_templates ||--o{ inspection_template_items : "点検項目"

    equipments ||--o{ inspection_schedules : "予定"
    inspection_templates ||--o{ inspection_schedules : "使う点検票"
    operators ||--o{ inspection_schedules : "担当"

    inspection_schedules ||--|| inspections : "実績（1件）"
    operators |o--o{ inspections : "実施者"
    inspections ||--o{ inspection_results : "項目ごとの結果"
    inspection_template_items ||--o{ inspection_results : "元の項目"
    inspections ||--o{ inspection_photos : "写真"
    inspection_results |o--o{ inspection_photos : "項目の写真"

    asp_net_users ||--|| operators : "ログイン"
    operators |o--o{ audit_logs : "操作者"
```

| 記号 | 意味 |
|---|---|
| `\|\|--\|\|` | 1 対 1 |
| `\|\|--o{` | 1 対 0 件以上 |
| `\|o--o{` | 0 または 1 対 0 件以上（参照する側の外部キーが NULL 可） |

## 2. マスタと点検票

```mermaid
erDiagram
    factory_sites ||--o{ locations : ""
    locations ||--o{ equipments : ""
    inspection_templates ||--o{ inspection_template_items : ""

    factory_sites {
        uuid id PK
        varchar code UK "工場コード（20）"
        varchar name "工場名（100）"
        varchar description "説明（500）"
        boolean is_active "有効"
        timestamptz created_at_utc
        timestamptz updated_at_utc
    }

    locations {
        uuid id PK
        uuid factory_site_id FK "工場"
        varchar code "場所コード（30）。工場内で一意"
        varchar name "場所名（100）"
        varchar floor "階（20）"
        varchar description "説明（500）"
        boolean is_active "有効"
        timestamptz created_at_utc
        timestamptz updated_at_utc
    }

    equipments {
        uuid id PK
        uuid location_id FK "設置場所"
        varchar equipment_code UK "設備コード（30）"
        varchar name "設備名（100）"
        smallint equipment_type "設備種別"
        smallint status "稼働状態（既定：稼働中）"
        varchar manufacturer "メーカー（100）"
        varchar model_number "型式（100）"
        varchar serial_number "製造番号（100）"
        date installed_on "設置日"
        varchar notes "備考（1000）"
        timestamptz created_at_utc
        timestamptz updated_at_utc
    }

    inspection_templates {
        uuid id PK
        varchar template_code "点検票コード（50）"
        int version "版（1 以上）"
        varchar name "点検票名（100）"
        smallint equipment_type "対象の設備種別"
        boolean is_active "使用中"
        timestamptz published_at_utc "公開日時（NULL は下書き）"
        timestamptz created_at_utc
        timestamptz updated_at_utc
    }

    inspection_template_items {
        uuid id PK
        uuid inspection_template_id FK "点検票"
        int display_order "表示順（0 以上）"
        varchar item_name "項目名（150）"
        smallint input_type "入力種別"
        boolean is_required "必須"
        boolean is_active "有効"
        varchar unit "単位（20）。数値のみ"
        numeric minimum_value "下限（18,4）。数値のみ"
        numeric maximum_value "上限（18,4）。数値のみ"
        varchar description "説明（500）"
        timestamptz created_at_utc
        timestamptz updated_at_utc
    }
```

## 3. 予定・点検・結果・写真

```mermaid
erDiagram
    inspection_schedules ||--|| inspections : ""
    inspections ||--o{ inspection_results : ""
    inspections ||--o{ inspection_photos : ""
    inspection_results |o--o{ inspection_photos : ""

    inspection_schedules {
        uuid id PK
        date scheduled_date "予定日"
        uuid equipment_id FK "設備"
        uuid inspection_template_id FK "点検票（版まで固定）"
        uuid assigned_operator_id FK "担当者"
        boolean is_cancelled "取消済み"
        varchar notes "備考（500）"
        timestamptz created_at_utc
        timestamptz updated_at_utc
    }

    inspections {
        uuid id PK
        uuid inspection_schedule_id FK, UK "予定（1 予定に 1 件）"
        smallint status "状態（既定：未実施）"
        bigint revision "更新番号（1 以上）。楽観的排他"
        uuid performed_by_operator_id FK "実施者"
        timestamptz started_at_utc "開始日時"
        timestamptz completed_at_utc "完了日時"
        timestamptz reviewed_at_utc "承認・差戻し日時"
        varchar return_reason "差戻し理由（500）"
        timestamptz created_at_utc
        timestamptz updated_at_utc
    }

    inspection_results {
        uuid id PK
        uuid inspection_id FK "点検"
        uuid inspection_template_item_id FK "元の点検項目"
        int display_order "表示順"
        varchar item_name "項目名の写し（200）"
        smallint input_type "入力種別の写し"
        varchar unit "単位の写し（50）"
        numeric minimum_value_snapshot "下限の写し（18,4）"
        numeric maximum_value_snapshot "上限の写し（18,4）"
        boolean check_value "正常／実施"
        numeric numeric_value "数値（18,4）"
        varchar text_value "テキスト（1000）"
        varchar comment "コメント（1000）"
        boolean is_abnormal "異常（サーバーで判定）"
        timestamptz created_at_utc
        timestamptz updated_at_utc
    }

    inspection_photos {
        uuid id PK
        uuid inspection_id FK "点検"
        uuid inspection_result_id FK "項目（NULL 可）"
        varchar storage_key UK "保存先のキー（255）"
        varchar storage_state "保存状態（24）"
        varchar content_type "MIME（100）"
        bigint file_size "バイト数（1 以上）"
        char content_hash_sha256 "SHA-256（64）"
        varchar original_file_name "元のファイル名（255）。保存パスには使わない"
        varchar caption "説明（200）"
        int display_order "表示順（0 以上）"
        timestamptz captured_at_utc "撮影日時"
        timestamptz created_at_utc
        timestamptz updated_at_utc
    }
```

`inspection_schedules` は `equipments`・`inspection_templates`・`operators` を、`inspection_results` は `inspection_template_items` を参照します（全体図を参照）。

## 4. 担当者・認証・監査

```mermaid
erDiagram
    asp_net_users ||--|| operators : ""
    asp_net_users ||--o{ asp_net_user_roles : ""
    asp_net_roles ||--o{ asp_net_user_roles : ""
    asp_net_users ||--o{ asp_net_user_tokens : ""
    asp_net_users ||--o{ asp_net_user_claims : ""
    asp_net_users ||--o{ asp_net_user_logins : ""
    asp_net_roles ||--o{ asp_net_role_claims : ""
    operators |o--o{ audit_logs : ""

    operators {
        uuid id PK
        uuid auth_user_id FK, UK "認証ユーザー（1 対 1）"
        varchar display_name "表示名（100）"
        boolean is_active "有効（無効はログイン不可）"
        timestamptz last_login_at_utc "最終ログイン"
        timestamptz created_at_utc
        timestamptz updated_at_utc
    }

    asp_net_users {
        uuid id PK
        varchar user_name "ログインID（256）"
        varchar normalized_user_name UK "正規化したログインID"
        text password_hash "パスワードのハッシュ"
        text security_stamp "変更検知用（ロール・パスワード変更で更新）"
        int access_failed_count "連続失敗回数"
        timestamptz lockout_end "ロックの解除日時"
        boolean lockout_enabled "ロックアウト有効"
        text concurrency_stamp
    }

    asp_net_roles {
        uuid id PK
        varchar name "Inspector / MaintenanceManager"
        varchar normalized_name UK
        text concurrency_stamp
    }

    asp_net_user_roles {
        uuid user_id PK, FK
        uuid role_id PK, FK
    }

    asp_net_user_tokens {
        uuid user_id PK, FK
        text login_provider PK "fi:session はサーバー側セッション"
        text name PK "セッション ID"
        text value "最終利用日時"
    }

    asp_net_user_claims {
        int id PK
        uuid user_id FK
        text claim_type
        text claim_value
    }

    asp_net_user_logins {
        text login_provider PK
        text provider_key PK
        uuid user_id FK
        text provider_display_name
    }

    asp_net_role_claims {
        int id PK
        uuid role_id FK
        text claim_type
        text claim_value
    }

    audit_logs {
        uuid id PK
        timestamptz occurred_at_utc "発生日時"
        uuid operator_id FK "操作者（DB 保守・システムは NULL）"
        smallint action_type "操作の種類"
        smallint entity_type "対象の種類"
        uuid entity_id "対象の ID（外部キーなし）"
        jsonb before_value "変更前"
        jsonb after_value "変更後"
        varchar reason "理由（1000）"
        varchar correlation_id "相関 ID（100）"
        boolean succeeded "成否"
    }
```

- `asp_net_users` の列は主なものだけを示しています（メール・電話番号・二要素認証の列は未使用）。
- `asp_net_user_claims`・`asp_net_user_logins`・`asp_net_role_claims` は Identity の標準構成で、このアプリでは使っていません。

## 5. 制約

### 5.1 一意制約

| テーブル | 列 | 条件 | 目的 |
|---|---|---|---|
| `factory_sites` | `code` | | 工場コードの重複防止 |
| `locations` | `factory_site_id`, `code` | | 工場内で場所コードの重複防止 |
| `equipments` | `equipment_code` | | 設備コードの重複防止 |
| `inspection_templates` | `template_code`, `version` | | 同じ点検票の同じ版は 1 つ |
| `inspection_templates` | `template_code` | `is_active = true` | 使用中の版は点検票ごとに 1 つ |
| `inspection_template_items` | `inspection_template_id`, `display_order` | | 点検票内で表示順の重複防止 |
| `inspection_schedules` | `equipment_id`, `scheduled_date` | `is_cancelled = false` | 同じ設備・同じ日の有効な予定は 1 件（取消済みは除く） |
| `inspections` | `inspection_schedule_id` | | 1 予定につき実績は 1 件 |
| `inspection_results` | `inspection_id`, `inspection_template_item_id` | | 1 点検の同じ項目の結果は 1 件 |
| `inspection_photos` | `storage_key` | | 保存先の重複防止 |
| `operators` | `auth_user_id` | | 認証ユーザーと担当者は 1 対 1 |
| `asp_net_users` | `normalized_user_name` | | ログイン ID の重複防止（大文字小文字を区別しない） |

### 5.2 チェック制約

| テーブル | 制約 | 内容 |
|---|---|---|
| `inspection_templates` | `ck_inspection_templates_version` | `version >= 1` |
| `inspection_template_items` | `ck_template_items_display_order` | `display_order >= 0` |
| `inspection_template_items` | `ck_template_items_min_le_max` | 下限・上限がどちらもあるときは下限 ≦ 上限 |
| `inspection_template_items` | `ck_template_items_threshold_numeric_only` | 単位・下限・上限は入力種別が数値（3）のときだけ |
| `inspections` | `ck_inspections_revision` | `revision >= 1` |
| `inspection_photos` | `ck_inspection_photos_display_order` | `display_order >= 0` |
| `inspection_photos` | `ck_inspection_photos_file_size` | `file_size > 0` |

### 5.3 削除時の動作

- **業務テーブルの外部キーはすべて `RESTRICT`**（参照されている行は削除できない）。マスタは原則として物理削除せず、`is_active` やステータスで無効にします（使われていない下書きの点検票だけは削除できます）。予定も削除ではなく取消（`is_cancelled`）です。点検の記録を後から辿れなくなることを防ぐためです。
- Identity のテーブル同士（ユーザーとロール・トークンなど）は標準どおり `CASCADE` です。

### 5.4 主なインデックス（一意制約以外）

| テーブル | 列 | 用途 |
|---|---|---|
| `inspection_schedules` | `assigned_operator_id`, `scheduled_date` | 担当者の今日の点検・カレンダー |
| `inspection_schedules` | `scheduled_date` | 予定管理・未実施の抽出 |
| `inspections` | `status` | 承認待ち・未実施などの一覧 |
| `inspection_results` | `inspection_id`（`is_abnormal = true` のみ） | 異常一覧（部分インデックス） |
| `inspection_photos` | `inspection_id`, `display_order` / `storage_state` | 写真の表示順・整合ジョブ |
| `audit_logs` | `occurred_at_utc` / `operator_id` / `action_type` / `entity_type`, `entity_id` | 操作履歴の検索 |
| `equipments` | `location_id` / `equipment_type` / `status` | 設備台帳の絞り込み |

## 6. 区分値

DB には数値（`smallint`）で保存します。写真の保存状態だけは文字列です。

| 列 | 値 |
|---|---|
| `equipments.equipment_type`<br>`inspection_templates.equipment_type` | 1 エアコンプレッサー、2 冷却水ポンプ、3 換気設備、4 集じん機、99 その他 |
| `equipments.status` | 1 稼働中、2 整備中、3 停止、4 廃止 |
| `inspection_template_items.input_type`<br>`inspection_results.input_type` | 1 正常／異常、2 実施／未実施、3 数値、4 テキスト |
| `inspections.status` | 1 未実施、2 実施中、3 完了（承認待ち）、4 差戻し、5 承認済み（遷移は [状態遷移図](state-diagram.md)） |
| `inspection_photos.storage_state` | `Staging`（保存処理中）、`Ready`（表示可）、`PendingDelete`（削除処理中） |
| `audit_logs.action_type` | 1 作成、2 変更、3 削除、4 取消、10 点検開始、11 点検完了、12 下書き保存、13 写真追加、14 写真削除、15 点検再開、16 開始取消、20 承認、21 差戻し、30 ログイン、31 ログアウト、32 ログイン失敗、40 バックアップ、41 復元 |
| `audit_logs.entity_type` | 1 点検、2 点検予定、3 設備、4 点検票、5 担当者、6 写真、7 工場、8 設置場所、90 DB、99 システム |

## 7. 設計上のポイント

| ポイント | 内容 |
|---|---|
| 予定と実績を分ける | 予定（いつ・どの設備を・誰が・どの点検票で）と実績（状態・結果）を別テーブルにし、1 対 1 で結ぶ。予定を作ると未実施の実績も同時に作るため、未実施一覧は実績の状態だけで抽出できる |
| 点検票は版で固定 | 予定は点検票の特定の版を参照する。公開後の版は変更せず、変更は新しい版として作る。過去の点検は当時の点検票のまま残る |
| 結果に項目の写しを持つ | 項目名・入力種別・単位・基準値を結果に写して保存する。点検票が後で変わっても、当時の基準で異常判定した理由を説明できる |
| Revision による楽観的排他 | 点検の更新のたびに `revision` を増やし、古い番号での更新を拒否する（409）。結果と写真の変更も点検の `revision` を増やす |
| 異常はサーバーで判定 | `is_abnormal` はクライアントの値を使わず、入力値と基準値の写しからサーバーで決める |
| 写真はファイルと状態 | ファイル本体はストレージに置き、DB には保存先のキー・ハッシュ・状態を持つ。表示するのは `Ready` だけ |
| 監査は外部キーを持たない | `audit_logs.entity_id` は対象の種類ごとに別テーブルを指すため外部キーにしない。対象の行が無効になっても履歴は残る |
| 担当者と認証を分ける | 認証（パスワード・ロック・ロール）は Identity、業務上の担当者（表示名・有効状態）は `operators`。ロールの正本は Identity 側に一本化する |
| サーバー側セッション | ログイン中のセッションを `asp_net_user_tokens`（`login_provider = 'fi:session'`）に記録する。ログアウトで削除し、写し取られた Cookie を無効にする |
