# Backend（ASP.NET Core / .NET 10）

設計書 `docs/design/` に基づく API サーバー。4層のモジュラーモノリス（Domain / Application / Infrastructure / Api）。

## 本番環境

| 項目 | 内容 |
|---|---|
| API | <https://facility-api.oybusin.com>（`/api/v1`）。ヘルスチェック：`/health/live`、`/health/ready` |
| 構成 | `deploy/vps/compose.prod.yml`：`api`（.NET 10、内部 8080）、`db`（PostgreSQL 16）、`migrate`（Migration 専用。`tools` プロファイル） |
| 永続化 | 認証キー（Data Protection）は永続ボリューム、写真はホストのディレクトリ |
| デモデータ | 通常の起動では投入しない（`DemoSeed__Enabled=false`）。初期構築時だけ明示的に投入する |

見学用アカウントはルートの [README](../README.md#デモ) を参照。構築・運用の手順は [VPS 構築・運用手順](../docs/deployment/VPS-setup.md) にまとめている。開発用の Swagger とローカルの初期パスワードは本番では使わない。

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
# 1. PostgreSQL を起動（127.0.0.1:15432、初回はロールも作成される）
./scripts/db-up.ps1

# 2. Migration を適用（初期 Migration はコミット済み。モデルを変えたときだけ db-add-migration.ps1 で追加する）
./scripts/db-update.ps1

# 3. デモデータを投入（架空の工場・設備・ユーザー、約6週間分の点検、サンプル写真）
./scripts/seed-demo.ps1

# 4. API を起動 → http://localhost:5080
dotnet run --project src/FacilityInspection.Api --launch-profile http

# 5. 別ターミナルで動作確認（CSRF → ログイン → me → ログアウト）
./scripts/smoke-auth.ps1

# テスト（単体＋統合。統合テストは Docker で PostgreSQL を一時起動する）
dotnet test

# 単体テストだけ
dotnet test tests/FacilityInspection.UnitTests
```

| テスト | 主な内容 |
|---|---|
| UnitTests（87件） | 状態遷移、異常判定、マスタの規則、入力の境界値（文字数の上限ちょうど／+1、空白、numeric(18,4)） |
| IntegrationTests（56件） | 点検・予定・写真・マスタの各 API、認証（ログイン失敗の文言、ロック、CSRF、ログアウト〔写し取った Cookie も以後 401、ほかの端末は継続〕、再設定・ロール変更でのセッション失効、回数制限、Cookie 属性、期限切れ）、ダッシュボード集計、操作履歴の絞り込み、デモデータ、リリース前の必須項目（DB の UNIQUE 制約、写真追加と完了の競合、監査が書けないときのロールバック） |

網羅率は `dotnet test --collect:"XPlat Code Coverage"` で各テストの `TestResults/<id>/coverage.cobertura.xml` に出る（CI ではまとめてジョブの概要に表示）。

統合テストは1つの API ホストと PostgreSQL を全テストで共有し、順に実行する。データはテストごとに新しい設備・担当者を作って使い、デモユーザーの状態（ロックなど）は変えない。

### Swagger UI（開発時のみ）

API 起動後に <http://localhost:5080/swagger> を開く（`--launch-profile http` なら自動で開く）。OpenAPI 定義は `/openapi/v1.json`。

1. `POST /api/v1/auth/login` を Try it out で実行（例：`{"loginId":"admin","password":"Admin1234!"}`）
2. 以降は同じブラウザで保護 API をそのまま試せる（認証は Cookie）
3. CSRF トークンは POST/PUT/PATCH/DELETE の前に Swagger UI が自動で取得して付ける

本番（Development 以外）では Swagger UI も `/openapi/v1.json` も公開しない。

DB を作り直すときは `./scripts/db-reset.ps1`（ボリュームと写真を削除 → Migration → Seed）。バックアップと復元訓練は「バックアップ（ローカル）」を参照。

### デモユーザー（ローカル専用）

| ログインID | ロール | パスワード |
|---|---|---|
| `admin` | MaintenanceManager | `Admin1234!` |
| `inspector1`～`inspector3` | Inspector | `Inspector1234!` |
| `inspector9` | Inspector（無効） | `Inspector1234!`（ログイン不可） |

パスワードは `appsettings.Development.json` の `DemoSeed:ManagerPassword` / `DemoSeed:InspectorPassword`。上の値はローカル専用で、本番では初期構築時に環境変数で別の値を指定する。

#### デモデータの内容

今日を中心に「過去4週間の実績＋今後2週間の予定」を作る（実行した日によって日付が変わる）。

| 種類 | 内容 |
|---|---|
| 工場・場所 | デモ第1工場・デモ第2工場、設置場所5か所 |
| 設備 | 11台（エアコンプレッサー3、冷却水ポンプ3、換気ファン3、集じん機1、純水製造装置1）。整備中・停止・廃止の設備を1台ずつ含む |
| 点検票 | 設備種別ごとに5種類（使用中）＋エアコンプレッサーの次の版の下書き |
| 予定・点検 | 約150件。コンプレッサー・ポンプは平日毎日（inspector1・inspector2）、換気ファン・集じん機・純水装置は週1回（inspector3） |
| 状態 | 承認済み、承認待ち（直近3日）、差戻し中2件、期限切れの未実施2件、今日の入力途中・完了、今後の予定、取消済み1件 |
| 異常・写真 | 異常は約1割。異常の項目と一部の外観にサンプル写真（コンプレッサー・ポンプ・換気ファン）約20枚 |
| 操作履歴 | 予定作成・開始・完了・差戻し・承認・写真追加を、実際の日時で記録（約400件） |

サンプル写真は `Seed/SamplePhotos/` の6枚（「Sample」の透かし入り）。

デモデータは `src/FacilityInspection.Infrastructure/Seed/DemoDataBuilder.cs` が組み立てる（状態遷移はドメインのメソッドを通す）。サンプル写真は `Seed/SamplePhotos/*.jpg` を埋め込みリソースとして持ち、通常のアップロードと同じく写真ストレージ（`.local-storage/photos`）へ保存する。シードは工場が1件でもあればユーザー以外を追加しないので、入れ直すときは `./scripts/db-reset.ps1` を使う（DB と一緒に `.local-storage/photos` も削除してから入れ直す）。

### ローカル DB の接続情報

| 用途 | ユーザー | パスワード | 権限 |
|---|---|---|---|
| アプリ（API） | `facility_app` | `app_local_only` | DML のみ。`audit_logs` の UPDATE/DELETE 不可 |
| Migration | `facility_migrator` | `migrator_local_only` | DDL（DB とスキーマの所有者） |
| 管理 | `postgres` | `postgres_local_only` | スーパーユーザー |

Host `127.0.0.1` / Port `15432` / Database `facility_inspection_db`。ポートやパスワードは `deploy/local/.env.example` を `.env` にコピーして変更できる（変更した場合は `appsettings.Development.json` の接続文字列も合わせる）。

Host は `localhost` ではなく `127.0.0.1` を指定する。DB は `127.0.0.1` だけに公開しているため、`localhost` だと Windows では先に IPv6（`::1`）へ接続を試み、接続のたびに約2秒待ってから IPv4 に切り替わる。

実行される SQL をコンソールで見たいときは、`appsettings.Development.json` の `Microsoft.EntityFrameworkCore.Database.Command` を `Information` にする（既定は `Warning`。大量に出力されて遅くなるため）。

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

## 予定API

| Method | Path | ロール | 内容 |
|---|---|---|---|
| GET | `/api/v1/schedules` | Manager / Inspector（自分の予定のみ） | 一覧。`from`・`to`（YYYY-MM-DD）・`factorySiteId`・`equipmentId`・`assignedOperatorId`（Manager のみ有効）・`status`・`includeCancelled`。sort: `dateAsc`（既定）/ `dateDesc` / `equipment` / `operator` |
| GET | `/api/v1/schedules/calendar` | 同上 | `from`〜`to`（最大62日）の日別件数（状態別、取消済みは除外） |
| GET | `/api/v1/schedules/{id}` | 同上 | 担当外の Inspector には 404 |
| POST | `/api/v1/schedules` | Manager | 作成。**同じ保存処理で `Inspection(NotStarted, revision=1)` も作る** |
| PUT | `/api/v1/schedules/{id}` | Manager | 開始前（NotStarted）のみ変更可 |
| POST | `/api/v1/schedules/{id}/cancel` | Manager | 開始前のみ取消可（本文 `{ "reason": "..." }` は任意、監査ログに記録） |

### 予定のルール（要件定義書 5.1 / 詳細設計書 6.1・6.2）

- 予定日は業務日（Asia/Tokyo）で当日以降
- 設備は `InService` で、その設置場所・工場が有効であること（それ以外は 409 `equipment_not_in_service` / `inactive_reference`）
- テンプレートは公開済みの有効版で、設備種別が一致すること（無効・未公開は 409 `template_not_active`、種別不一致は 422）
- 担当者は有効な `Inspector`（それ以外は 422）
- 同じ設備・同じ日の取消されていない予定は1件だけ。事前チェックに加え、部分UNIQUE `ux_schedules_equipment_date_active` で同時作成も 409 `schedule_duplicate` になる
- 取消はフラグで記録し、取消後は同じ設備・同日に新しい予定を作れる
- 変更・取消は点検の Revision を進める。点検開始と同時に走った場合はどちらか一方が 409 になる（開始済みなら 409 `schedule_locked`）
- 点検実績が欠損した移行データも `inspectionStatus = NotStarted`（`inspectionId = null`）として扱い、`status=NotStarted` の絞り込みに含める

### 本番での予定の一括登録（A5:SQL Mk-2）

保守用の A5:SQL Mk-2（A5M2）から SSH トンネル経由で、保守ロール `facility_maintenance` で接続する。点検予定の期間一括追加は `public.bulk_create_inspection_schedules(date,date,boolean,integer)` を呼び出し、予定・未着手実績・監査ログを同一トランザクションで作成する。取消済みを含む既存設備・日付は再登録しない。状態遷移、写真登録はAPI経由とする。

- 導入：`deploy/vps/sql/bulk-create-inspection-schedules.sql`（postgres管理者で実行）。
- テスト：`test-bulk-inspection-schedules.sql`（すべて ROLLBACK で、異常系・重複・3表の整合を確認する）。
- 登録の例：`register-inspection-schedules-2026-12-18-to-2027-03-31.sql`（A5M2 の保守ロールで実行）。
- 一括登録用のNOLOGINロール `facility_schedule_importer` が限定権限で処理する。任意SQLや認証テーブルの参照権限を保守ロールへ付与しない。
- 日次4設備は月～金、週次4設備は木曜、祝日除外なし。期間はJSTの当日以降・最大366日。事前確認後の本登録は想定件数指定必須。
- 実績は `NotStarted=1`、`revision=1`。点検結果・写真は生成しない。監査は `Create=1` / `InspectionSchedule=2`、操作者IDはNULL、理由にDBの `session_user`、共通correlation_idを記録。
- 保守ロールには点検予定への直接 INSERT 権限が残っている。今後取り消し、`post-migrate.sql` にも反映する。

## 点検API

| Method | Path | ロール | 内容 |
|---|---|---|---|
| POST | `/api/v1/schedules/{id}/start` | Inspector（割当本人） | 開始・再開。NotStarted / Returned → InProgress（`expectedRevision` 必須）。初回は有効項目の空の結果スナップショット（判定基準含む）を作る。実施中なら変更せず内容を返す |
| GET | `/api/v1/inspections` | Manager / Inspector（自分の担当のみ） | 点検一覧。`status`・`from`・`to`・`factorySiteId`・`equipmentId`・`assignedOperatorId`（Manager のみ）。既定 `pageSize=5`、sort: `dateDesc`（既定）/ `dateAsc` / `completedAsc` / `equipment` |
| GET | `/api/v1/inspections/{id}` | 同上（担当外は 404） | 詳細。結果・判定基準・必須設定・写真メタデータ（`contentUrl` のみ、パスは返さない） |
| PUT | `/api/v1/inspections/{id}/draft` | Inspector（割当本人） | 下書き。**全項目を送る**。必須未入力は可、型の不一致・重複・欠落・余剰は 422 |
| POST | `/api/v1/inspections/{id}/cancel-start` | Inspector（割当本人） | 開始の取消（誤って開始したとき）。InProgress → NotStarted。初回の開始で、値・コメント・写真が何もない場合だけ（それ以外は 409 `invalid_transition`） |
| POST | `/api/v1/inspections/{id}/complete` | Inspector（割当本人） | 完了（承認待ち）。保存済みの結果で必須入力を検証するため、先に下書き保存する |
| POST | `/api/v1/inspections/{id}/approve` | Manager | Completed → Approved |
| POST | `/api/v1/inspections/{id}/return` | Manager | Completed → Returned（理由 1～500 文字） |
| GET | `/api/v1/inspections/not-started` | Manager | 未実施（未取消かつ「実績なし または NotStarted」）。既定 sort `dateAsc` |
| GET | `/api/v1/inspections/approval-pending` | Manager | 承認待ち（Completed）。既定 sort `completedAsc`（古い順） |
| GET | `/api/v1/inspections/abnormal` | Manager | 異常（結果単位）。完了以降（Completed / Returned / Approved）の点検が対象 |

### 点検のルール（要件定義書 5.2・5.3 / 詳細設計書 6.3～6.6）

- 更新系はすべて `expectedRevision` を照合し、古ければ 409 `stale_revision`（他端末の値を上書きしない）。成功時は新しい `revision` を返すので、画面は次の更新にそれを使う
- 状態遷移外の操作は 409 `invalid_transition`（例：承認済みの再承認、完了後の下書き）
- 異常判定はサーバーで再計算する（false 選択・閾値外。境界値は正常。テキストは自動判定しない）
- 状態変更・結果・監査ログは1回の保存（同一トランザクション）で記録する。監査には入力値そのものは残さない（項目数・Revision・異常数のみ）
- 取消済み予定の点検は開始できない（409 `schedule_cancelled`）。開始後の予定は変更・取消できない（409 `schedule_locked`）
- 同じ点検を別端末が同時に開始した場合も、UNIQUE 制約で二重作成を防ぎ 409 `stale_revision` を返す
- 開始の取消は実施者・開始日時を外し、空の結果スナップショットを削除する（再開始時に、その時点の予定のテンプレートから作り直す）。差戻し後に再開した点検は取り消せない

### 画面側の手順（点検入力）

1. `POST /schedules/{id}/start` → 返ってきた `results[].templateItemId` と `revision` を保持
2. 「下書き保存」：全項目を `PUT /inspections/{id}/draft` → 新しい `revision` を保持
3. 「完了」：未保存の変更があれば先に 2 を実行し、そのレスポンスの `revision` で `POST /complete`
4. 409 `stale_revision` が返ったら処理を止めて再読込（`GET /inspections/{id}`）

## 写真API

| Method | Path | ロール | 内容 |
|---|---|---|---|
| POST | `/api/v1/inspections/{id}/results/{resultId}/photos` | Inspector（割当本人・実施中） | `multipart/form-data`：`file`・`expectedRevision`（必須）・`caption`・`capturedAtUtc`。201 で `photoId`・新しい `revision`・`contentUrl` を返す |
| GET | `/api/v1/photos/{id}/content` | Manager / 担当の Inspector | 認可付きで画像を返す（`X-Content-Type-Options: nosniff`、`Cache-Control: private`、ETag）。権限外・未確定・削除済みは 404 |
| DELETE | `/api/v1/photos/{id}?expectedRevision=n` | Inspector（割当本人・実施中） | 画面から外し（PendingDelete）、ファイルを trash へ退避。新しい `revision` を返す |

### 写真のルール（要件定義書 5.4 / 詳細設計書 9章）

- 形式はクライアントの Content-Type・拡張子を信用せず、**ファイルの中身**で JPEG / PNG / WebP を判定する。拡張子が付いていれば形式と一致すること（不一致・非画像は 422 `photo_invalid`）
- 上限（`Storage:*` で変更可、DEC-02）：1枚 10MB（超過は 413 `photo_too_large`）、縦横 12,000px・4,000万画素、1項目 10枚（超過は 422 `photo_limit_exceeded`）。画素データは展開しない
- 同じ項目に同じ内容の写真を再送すると 409 `photo_duplicate`（二重送信対策）
- 追加・削除は点検の Revision を進める（古い Revision は 409 `stale_revision`）。完了後・承認後は追加・削除できない（409 `invalid_transition`）
- 保存は「staging に保存（SHA-256 計算）→ 検査 → DB に Staging で登録 → active へ移動 → Ready」。DB登録前に失敗したファイルは即削除する
- 保存処理中（Staging）の写真がある点検は完了できない（409 `photos_not_ready`）
- ストレージキーはサーバー生成のランダム値（32桁16進）のみ。元ファイル名は表示専用で、パスには使わない。DB・API にパスは出さない

### ストレージと整理ジョブ

```text
{Storage:RootPath}/
├── staging/   受信直後（未確定）
├── active/    確定済み（Ready）
└── trash/     削除・未参照の退避先
```

ローカルでは `backend/.local-storage/photos`（Git 管理外）。API プロセス内の整理ジョブ（`PhotoReconcileWorker`、既定5分ごと）が次を冪等に行う：

1. DB が Staging のまま残った写真を active へ確定して Ready にする（ファイル欠損はログに残し、調査用にそのまま）
2. PendingDelete の写真のファイルが active に残っていれば trash へ
3. DB から参照されない staging ファイルを1時間後に trash へ
4. trash のファイルを30日後に物理削除（DB の写真メタデータは履歴として残す。DEC-07）

本番では Nginx の `client_max_body_size` を `Storage:MaxUploadBytes` より大きくし（例：`12m`）、写真フォルダーを静的配信の対象にしないこと。

## 管理者向けAPI（ダッシュボード・監査ログ・バックアップ状態）

バックアップ状態は v0.2 で管理画面から外した（WEB-ADM-014 廃止）。API はサーバー管理者の確認・監視用に残している。

すべて `MaintenanceManager` のみ。

| Method | Path | 内容 |
|---|---|---|
| GET | `/api/v1/dashboard` | WEB-ADM-001。`date`（既定は業務日の今日）・`abnormalDays`（既定30）・`trendDays`（既定7） |
| GET | `/api/v1/audit-logs` | WEB-ADM-013。`from`・`to`（業務日、両端含む）・`operatorId`・`actionType`・`entityType`・`entityId`・`succeeded`。既定 `pageSize=10`、sort `occurredDesc`（既定）/ `occurredAsc` |
| GET | `/api/v1/operations/backups` | WEB-ADM-014。バックアップ状態（`Ok` / `Stale` / `Failed` / `None`）・最終成功日時・直近10回の履歴。実行・復元は提供しない |

### ダッシュボードの集計定義

取消済みの予定は数えない。状態は一覧 API と同じ定義（実績欠損は未実施扱い）。

| 項目 | 定義 |
|---|---|
| `today` | 対象日の予定数と状態別件数。`progressRate` ＝（Completed＋Approved）÷ 予定数（0件なら null） |
| `overdueNotStarted` / `overdueInProgress` | 対象日より前の予定で、未実施／実施中のまま |
| `approvalPending` / `awaitingRework` | 承認待ち（Completed）／差戻し中（Returned）の総数 |
| `abnormal` | 対象日までの `abnormalDays` 日間の異常結果数と異常のあった点検数（完了以降の点検のみ） |
| `trend` | 対象日までの `trendDays` 日間の日別予定数と実施済み数 |
| `pendingApprovals` / `recentAbnormal` | 承認待ち（古い順）・異常（新しい順）の先頭5件。一覧 API と同じ形 |

### 監査ログ

- 期間は業務日（Asia/Tokyo）で指定し、内部で UTC の範囲に変換する
- `before` / `after` は変更内容の要約（JSON）。パスワード・Cookie・写真本体・点検の入力値は記録していない
- アプリには更新・削除の API がなく、DB でもアプリ用ロールから UPDATE / DELETE を外している

### バックアップ（ローカル）

```powershell
./scripts/backup-local.ps1                       # → backend/.local-backups/{BackupSetId}/
./scripts/restore-local.ps1 -BackupSetId 20261123T001500Z   # 復元訓練（API は停止しておく）
```

バックアップセットの中身：

| ファイル | 内容 |
|---|---|
| `db.dump` | `pg_dump -Fc`（オンラインでも整合したスナップショット） |
| `photos-manifest.csv` | ダンプ直後の DB 上の Ready 写真（storage_key, file_size, sha256）＝DB と写真の整合点 |
| `photos.zip` | マニフェストの写真ファイル（ハッシュ検証済みのものだけ。欠損があればバックアップ失敗） |
| `manifest.json` | 結果（開始・終了日時、成否、各ファイルのサイズと SHA-256）。`GET /operations/backups` が読む |

- `restore-local.ps1` はハッシュを確認してから DB（`pg_restore --clean`）と写真を戻し、DB 上の Ready 写真がすべて存在しサイズ・ハッシュが一致するかを検証する
- 状態は「最新の実行が失敗 → `Failed`」「最後の成功から `Backup:WarnAfterHours`（既定26時間）超 → `Stale`」で判定する
- 本番では `deploy/vps/scripts/backup.sh --maintenance-window` で DB と Ready 写真を取得する。DB のロールと認証キーは同じ停止時間中に別途取得する（[VPS 構築・運用手順](../docs/deployment/VPS-setup.md) 6章）。

## 設計書からの補足・決定事項

実装にあたり設計書で未確定だった点を以下のように決めた。

| 項目 | 決定 |
|---|---|
| AuditActionType の追加値 | DraftSave=12, PhotoAdded=13, PhotoDeleted=14, InspectionResume=15, InspectionStartCancel=16, LoginFailed=32 |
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
| 予定の変更・取消と点検開始の競合 | 行ロックではなく、予定変更時に点検の Revision を進める楽観的制御で検出 |
| 予定の月カレンダー | `GET /schedules/calendar`（日別・状態別件数）を追加 |
| 異常一覧の対象 | 実施中の下書きは含めず、Completed / Returned / Approved の現在の結果で判定 |
| 点検開始の expectedRevision | NotStarted / Returned からの開始では必須、実施中の再開では不要 |
| 完了時の写真 Ready 照合（詳細設計書 6.5 の 5） | Staging の写真があれば 409 `photos_not_ready` |
| 写真の削除 API の Revision | DELETE に本文を付けないため `?expectedRevision=` で受け取る |
| 写真の二重送信対策 | Idempotency-Key ではなく、同じ項目・同じ SHA-256 の再登録を 409 にする |
| 写真の形式判定 | 外部ライブラリを使わず、ヘッダー（JPEG SOF / PNG IHDR / WebP VP8・VP8L・VP8X）から形式と寸法を読む |
| ダッシュボード API（DEC-09） | `GET /dashboard` に当日・期限超過・承認待ち・差戻し中・異常・推移・先頭5件をまとめた |
| バックアップ状態の情報源 | バックアップスクリプトが書く `manifest.json` を読む（API から DB サーバーやバックアップ先へは接続しない） |
| デモデータ | `--seed-demo` で明示実行（`DemoSeed:Enabled` が true の環境のみ）。ロール別パスワード、今日を中心に過去4週間＋今後2週間、サンプル写真は埋め込みリソース |
| Application 層の EF Core 参照 | `DbSet`・非同期 LINQ のためだけに `Microsoft.EntityFrameworkCore` を参照（Npgsql・Identity は Infrastructure） |

## 今後の課題

1. 保守ロールの点検予定への直接 INSERT 権限を取り消す（`post-migrate.sql` も合わせる）
2. バックアップの自動化（DB のロール・認証キーを含めた統合、暗号化、世代管理）
3. 隔離した環境での復元試験（DB・DB のロール・写真・認証キー・ファンクション）
