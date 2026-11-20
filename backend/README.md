# Backend（ASP.NET Core / .NET 10）

設計書 `docs/design/` に基づく API サーバー。4層のモジュラーモノリス（Domain / Application / Infrastructure / Api）。

## 前提

- .NET 10 SDK
- Docker Desktop（ローカル PostgreSQL 16 用）
- PowerShell（Windows PowerShell 5.1 / PowerShell 7 どちらでも可）

スクリプトが実行できない場合は、そのターミナルだけ一時的に許可する：

```powershell
Set-ExecutionPolicy -Scope Process Bypass
```

## ローカル起動手順

`backend/` で実行する。

```powershell
# 1. PostgreSQL を起動（localhost:15432、初回はロールも作成される）
./scripts/db-up.ps1

# 2. 初回のみ：初期 Migration を作成（作成されたファイルはコミットする）
./scripts/db-add-migration.ps1 InitialCreate

# 3. Migration を適用
./scripts/db-update.ps1

# 4. デモデータを投入（架空の工場・設備・予定・ユーザー）
./scripts/seed-demo.ps1

# 5. API を起動 → http://localhost:5080
dotnet run --project src/FacilityInspection.Api --launch-profile http

# 6. 別ターミナルで動作確認（CSRF → ログイン → me → ログアウト）
./scripts/smoke-auth.ps1

# テスト（単体＋統合。統合テストは Docker で PostgreSQL を一時起動する）
dotnet test

# 単体テストだけ
dotnet test tests/FacilityInspection.UnitTests
```

### Swagger UI（開発時のみ）

API 起動後に <http://localhost:5080/swagger> を開く（`--launch-profile http` なら自動で開く）。OpenAPI 定義は `/openapi/v1.json`。

1. `POST /api/v1/auth/login` を Try it out で実行（例：`{"loginId":"admin","password":"demo-pass-2026"}`）
2. 以降は同じブラウザで保護 API をそのまま試せる（認証は Cookie）
3. CSRF トークンは POST/PUT/PATCH/DELETE の前に Swagger UI が自動で取得して付ける

本番（Development 以外）では Swagger UI も `/openapi/v1.json` も公開しない。

DB を作り直すときは `./scripts/db-reset.ps1`（ボリュームごと削除 → Migration → Seed）。

### デモユーザー

| ログインID | ロール | パスワード |
|---|---|---|
| `admin` | MaintenanceManager | `demo-pass-2026` |
| `inspector1` | Inspector | `demo-pass-2026` |
| `inspector2` | Inspector | `demo-pass-2026` |

パスワードは `appsettings.Development.json` の `DemoSeed:Password`。ローカル専用で、本番では `DemoSeed:Enabled=false` のため投入できない。

### ローカル DB の接続情報

| 用途 | ユーザー | パスワード | 権限 |
|---|---|---|---|
| アプリ（API） | `facility_app` | `app_local_only` | DML のみ。`audit_logs` の UPDATE/DELETE 不可 |
| Migration | `facility_migrator` | `migrator_local_only` | DDL（DB とスキーマの所有者） |
| 管理 | `postgres` | `postgres_local_only` | スーパーユーザー |

Host `localhost` / Port `15432` / Database `facility_inspection_db`。ポートやパスワードは `deploy/local/.env.example` を `.env` にコピーして変更できる（変更した場合は `appsettings.Development.json` の接続文字列も合わせる）。

## 構成

```text
backend/
├── FacilityInspection.slnx
├── Directory.Build.props / Directory.Packages.props   # net10.0・中央パッケージ管理
├── .config/dotnet-tools.json                          # dotnet-ef
├── scripts/                                           # ローカル用 PowerShell
├── src/
│   ├── FacilityInspection.Domain/          # Entity・状態遷移・異常判定（外部依存なし）
│   ├── FacilityInspection.Application/     # ユースケース（Masters/*Service）・抽象（IAppDbContext ほか）・例外・ページング
│   ├── FacilityInspection.Infrastructure/  # EF Core + Npgsql、Identity、監査書込、デモSeed
│   └── FacilityInspection.Api/             # Controllers、認証Cookie、CSRF、ProblemDetails、health
└── tests/
    ├── FacilityInspection.UnitTests/        # Domain の単体テスト（詳細設計書 15.1 D-01～D-10 ほか）
    └── FacilityInspection.IntegrationTests/ # API＋PostgreSQL（Testcontainers）の統合テスト
```

## 実装済み（認証・基盤）

- **DB**：業務11テーブル＋Identity を `InspectionDbContext` で定義。snake_case、FK は Restrict、主要な制約を Migration に含める
  - 部分UNIQUE：`ux_schedules_equipment_date_active`（同設備同日の有効予定1件）、`ux_template_code_active`（系列で有効版1件）
  - UNIQUE：`ux_inspections_schedule`、`ux_results_inspection_item`、`ux_template_code_version`、`ux_photos_storage_key` など
  - CHECK：閾値 min≦max、非数値項目に閾値なし、revision≧1、file_size＞0 など
  - `inspections.revision` を ConcurrencyToken に設定
- **Domain**：点検の状態遷移（NotStarted→InProgress→Completed→Approved / Returned→InProgress）、Revision 照合、開始時の結果スナップショット生成（閾値含む）、下書きの全項目検証、完了時の必須検証、サーバー側の異常判定、テンプレートの公開後ロックと版複製、予定の開始後ロック
- **認証 API**：`GET /api/v1/auth/csrf`、`POST /api/v1/auth/login`、`POST /api/v1/auth/logout`、`GET /api/v1/auth/me`
  - Identity Cookie（HttpOnly / SameSite=Lax / 本番 Secure）、未認証は 302 ではなく 401
  - 状態変更リクエストはすべて `X-CSRF-TOKEN` を検証（ログイン・ログアウト含む）
  - ログインのレート制限（IP 単位 10回/分）、5回失敗で15分ロックアウト、失敗メッセージは共通
  - 毎リクエストで担当者の有効状態を確認し、無効化されたらセッションを破棄
  - ログイン成功・失敗・ログアウトを監査ログへ記録（失敗は独立トランザクション）
- **共通**：ProblemDetails（`code` / `traceId` / `correlationId`）、例外→HTTP 変換（409 stale_revision・schedule_duplicate 等）、`X-Correlation-Id`、`/health/live`・`/health/ready`、OpenAPI（開発時 `/openapi/v1.json`）

### CSRF の使い方（フロント実装時）

1. `GET /api/v1/auth/csrf` で `token` を取得
2. POST/PUT/PATCH/DELETE に `X-CSRF-TOKEN: <token>` を付ける
3. **ログイン直後はトークンを取り直す**（トークンがユーザーに紐づくため）

## マスタAPI

すべて `MaintenanceManager` のみ（Inspector は 403）。状態変更には `X-CSRF-TOKEN` が必要。一覧は `page`（1～）・`pageSize`（1～100、既定20）・`sort` を受け付け、`{ items, page, pageSize, totalCount, sort }` を返す。

| リソース | エンドポイント | 補足 |
|---|---|---|
| 工場 | `GET/POST /api/v1/factory-sites`、`GET/PUT /{id}`、`PATCH /{id}/active` | コードは Trim＋大文字化して一意。`q`・`includeInactive` |
| 設置場所 | `GET/POST /api/v1/locations`、`GET/PUT /{id}`、`PATCH /{id}/active` | 有効な工場にのみ作成可。コードは工場内で一意。`factorySiteId` で絞り込み |
| 設備 | `GET/POST /api/v1/equipments`、`GET/PUT /{id}` | 有効な場所・工場にのみ配置可。無効化は PUT の `status`（`Suspended`/`Retired`）。`Retired` からは戻せない |
| テンプレート | `GET/POST /api/v1/templates`、`GET/PUT/DELETE /{id}`、`POST /{id}/versions`、`POST /{id}/publish`、`PATCH /{id}/active` | 下記の版管理 |
| 担当者 | `GET/POST /api/v1/operators`、`GET/PUT /{id}`、`PATCH /{id}/active`、`POST /{id}/password` | Identity ユーザーと Operator を同一トランザクションで作成 |

### テンプレートの版管理

1. `POST /templates` で系列（`templateCode`）の Version 1 を**未公開ドラフト**として作る
2. `PUT /templates/{id}` でドラフトの名称・項目を丸ごと置き換える（`DELETE` でドラフト削除も可）
3. `POST /templates/{id}/publish`（本文 `{ "activate": true }` が既定）で公開。以後その版は変更不可
4. 変更するときは `POST /templates/{id}/versions` で「最大版＋1」のドラフトを作り、2→3 を繰り返す。公開・有効化すると同系列の旧版は自動で無効になる（予定は旧版IDを保持し続ける）
5. 有効版を戻すときは `PATCH /templates/{旧版id}/active`

### 担当者管理のルール

- 有効な `MaintenanceManager` を0名にする降格・無効化は 409 `last_manager`（advisory lock で同時実行も直列化）
- 自分自身の無効化は 409 `cannot_deactivate_self`
- 未完了の点検（未実施・実施中・差戻し）が割り当てられた Inspector のロール変更は 409 `operator_has_open_inspections`
- 無効化・ロール変更・パスワード再設定は SecurityStamp を更新し、既存セッションにも反映する。無効化した担当者は次のリクエストから 401
- パスワード再設定はロックアウトも解除する

### エラーコード（マスタAPI）

| HTTP | code | 状況 |
|---|---|---|
| 409 | `factory_site_code_exists` / `location_code_exists` / `equipment_code_exists` / `template_code_exists` / `login_id_exists` | コード重複 |
| 409 | `template_draft_exists` | 同系列に未公開ドラフトがあるのに新版を作ろうとした |
| 409 | `template_locked` | 公開済みテンプレートの編集・削除 |
| 409 | `inactive_reference` | 無効な工場・場所への追加 |
| 409 | `invalid_transition` | 廃止済み設備の状態変更 |
| 422 | `validation_failed` | 入力値不正（閾値の範囲、非数値項目への閾値、パスワードポリシー、表示順重複など） |

## 設計書からの補足・決定事項

実装にあたり設計書で未確定だった点を以下のように決めた。

| 項目 | 決定 |
|---|---|
| AuditActionType の追加値 | DraftSave=12, PhotoAdded=13, PhotoDeleted=14, InspectionResume=15, LoginFailed=32 |
| AuditEntityType の追加値 | InspectionPhoto=6, FactorySite=7, Location=8 |
| Identity テーブル名 | snake_case（`asp_net_users` など） |
| Migration 履歴テーブル | `__ef_migrations_history` |
| パスワードポリシー | 10文字以上、数字と小文字を含む |
| CSRF 不正時 | 400 `csrf_invalid` |
| ローカル DB ポート | 15432（既存の PostgreSQL と衝突させない） |
| 工場・場所の API | 設計書 7.2 に無いため追加（`/factory-sites`、`/locations`） |
| テンプレートの公開・ドラフト編集/削除 | 設計書 7.2 に無いため追加（`POST /{id}/publish`、`PUT /{id}`、`DELETE /{id}`） |
| 担当者のパスワード再設定 | `POST /operators/{id}/password` を追加 |
| マスタの同時更新 | Revision は持たせない（設計書どおり点検のみ）。後勝ち |
| Application 層の EF Core 参照 | `DbSet`・非同期 LINQ のためだけに `Microsoft.EntityFrameworkCore` を参照（Npgsql・Identity は Infrastructure） |

## 次のステップ（README の推奨順：認証→マスタ→予定→点検→承認→写真→運用）

1. 予定 API（作成時に `Inspection(NotStarted)` を同一トランザクションで生成、重複は 409 `schedule_duplicate`）
2. 点検 API（開始・下書き・完了・承認・差戻し、Revision 409）
3. 統合テストに DB-01～DB-10 を追加
