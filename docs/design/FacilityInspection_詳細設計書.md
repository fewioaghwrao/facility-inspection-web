# Facility Inspection Web 詳細設計書

| 項目 | 内容 |
|---|---|
| 文書ID | FIW-DETAIL |
| 文書版 | 0.11 |
| 作成日 | 2026-11-21 |
| 更新日 | 2026-12-18 |
| 上位文書 | `FacilityInspection_要件定義書.md` / `FacilityInspection_基本設計書.md` |
| 関連文書 | `FacilityInspection_デスクトップクライアント設計書.md`（本書のAPI・認証を使うデスクトップクライアント） |
| 開発対象 | Facility Inspection Web（`facility-inspection-web`） |
| プラットフォーム | Next.js 16 / ASP.NET Core 10 / EF Core 10 / PostgreSQL 16 |
| 原典 | Desktop版の要件定義・基本設計・詳細設計 v1.0（2026-08-21） |

> 本書はWeb版の物理DB・処理契約・API・クラス責務・検証・試験観点を定義する。型・制約はDesktop版の定義を尊重しつつ、Web用に明示的に変更した点を含む（18章末尾）。保留中の事項は18章にまとめる。

## 1. 文書体系・前提

- 業務要件・受入条件は要件定義書、システム・画面・方式は基本設計書、本書は物理DB、処理契約、API、クラス責務、検証、試験観点を担当する。
- アプリは**新規独立リポジトリ**で作り、Desktop版から実行時依存しない。
- 同じリポジトリの `desktop/` に、本書のAPI（7章）・認証（10章）・エラー（13章）をそのまま使うデスクトップクライアントを置く。クライアント側の設計は [デスクトップクライアント設計書](FacilityInspection_デスクトップクライアント設計書.md) に定め、本書のAPI・DBは変えない。
- Facility専用PostgreSQL 16コンテナに専用DB `facility_inspection_db` とアプリ専用DBロールを用意する。Invoice/FAQのDBとは分離する。
- 認証は`IdentityUser<Guid>`と`IdentityRole<Guid>`、業務上の`Operator`とは1対1。
- クライアントから送る権限情報・異常フラグ・監査時刻・写真パスは信頼しない。

## 2. プロジェクト/クラス配置

```text
backend/
  FacilityInspection.slnx
  Directory.Packages.props
  src/
    FacilityInspection.Domain/
      Common/{EntityBase,DomainException}.cs
      Sites/FactorySite.cs
      Locations/Location.cs
      Equipments/{Equipment,EquipmentType,EquipmentStatus}.cs
      Operators/Operator.cs
      InspectionTemplates/{InspectionTemplate,InspectionTemplateItem}.cs
      Inspections/{InspectionSchedule,Inspection,InspectionResult,InspectionPhoto}.cs
      AuditLogs/AuditLog.cs
    FacilityInspection.Application/
      Abstractions/{IClock,ICurrentUser,IDbUnitOfWork,IPhotoStore}.cs
      Schedules/{CreateSchedule,UpdateSchedule,CancelSchedule,GetSchedules}.cs
      Inspections/{StartInspection,SaveDraft,CompleteInspection,ApproveInspection,ReturnInspection}.cs
      Inspections/Queries/{GetInspectionDetail,GetAssigned,GetNotStarted,GetAbnormal}.cs
      Templates/{CreateTemplate,PublishTemplateVersion,SetTemplateActive}.cs
      Equipment/{CreateEquipment,UpdateEquipment,GetEquipment}.cs
      Operators/{CreateOperator,UpdateOperator,SetOperatorActive}.cs
      Photos/{UploadPhoto,DeletePhoto,GetPhoto}.cs
      AuditLogs/GetAuditLogs.cs
    FacilityInspection.Infrastructure/
      Persistence/{InspectionDbContext,Configurations,Migrations,Repositories}.cs
      Identity/{ApplicationUser,IdentityService}.cs
      Seed/{DemoDataSeeder,DemoDataBuilder}.cs, Seed/SamplePhotos/*.jpg（埋め込みリソース）
      Storage/{LocalPhotoStore,PhotoReconcileWorker}.cs
      Observability/{SystemClock,AuditWriter}.cs
    FacilityInspection.Api/
      Controllers/{Auth,Equipment,Templates,Schedules,Inspections,Photos,Operators,AuditLogs}.cs
      Authorization/{PolicyRegistration,InspectionAuthorization}.cs
      Middleware/{ExceptionHandling,CorrelationId}.cs
      Contracts/{Requests,Responses}.cs
      Program.cs
  tests/
    FacilityInspection.UnitTests/
    FacilityInspection.IntegrationTests/
frontend/
  app/(auth)/login/page.tsx
  app/(member)/member/
  app/(admin)/admin/
  components/
  features/{auth,equipment,inspections,schedules,templates,operators,audit}/
  lib/api/
  e2e/                     # Playwright（単体・部品テストは対象ファイルの隣に *.test.ts(x)）
```

**参照方向**：Domainは外部層に依存しない。ApplicationはDomainと抽象に依存。Infrastructureは抽象を実装し、Api起動時にDI登録する。FrontはHTTP契約のみを知る。業務判断をReactへ分散しない。

## 3. 共通ドメイン・型

### 3.1 EntityBase

```csharp
public abstract class EntityBase
{
    public Guid Id { get; protected set; }
    public DateTimeOffset CreatedAtUtc { get; protected set; }
    public DateTimeOffset? UpdatedAtUtc { get; protected set; }
}
```

`Id`は`Guid.Empty`を禁止。DBは`uuid`。時刻は`IClock`経由でUTCで取得し、Npgsqlの`timestamptz`にUTC値を渡す。画面の「今日」は`Asia/Tokyo`へ変換して判定。点検予定日は`DateOnly`とPostgreSQL`date`。フィールド名はC#ではPascalCase、PostgreSQLは`snake_case`を推奨しEF設定で一貫化する。

### 3.2 列挙型

Desktop版の識別値を継承し、API上の名称を一定にする。

| Enum | 値 | 説明 |
|---|---|---|
| `OperatorRole` | Inspector=1, MaintenanceManager=2 | API表示の論理値。Identityロール文字列へのマッピングに利用 |
| `EquipmentType` | AirCompressor=1, CoolingWaterPump=2, Ventilation=3, DustCollector=4, Other=99 | 設備種別 |
| `EquipmentStatus` | InService=1, UnderMaintenance=2, Suspended=3, Retired=4 | 設備状態 |
| `InspectionInputType` | NormalAbnormal=1, DoneNotDone=2, Numeric=3, Text=4 | 入力型 |
| `InspectionStatus` | NotStarted=1, InProgress=2, Completed=3, Returned=4, Approved=5 | 点検状態 |
| `AuditActionType` | Create=1, Update=2, Delete=3, Cancel=4, InspectionStart=10, InspectionComplete=11, DraftSave=12, PhotoAdded=13, PhotoDeleted=14, InspectionResume=15, InspectionStartCancel=16, Approve=20, ReturnForCorrection=21, Login=30, Logout=31, LoginFailed=32, Backup=40, Restore=41 | 主要操作。12～16・32はWebで追加（16はv0.2の開始取消）。値は永続化されるため変更しない |
| `AuditEntityType` | Inspection=1, InspectionSchedule=2, Equipment=3, InspectionTemplate=4, Operator=5, Database=90, System=99 | 監査対象 |

業務列挙型のDB格納は`smallint`を基本とし、既存SQLiteで文字列格納だった列の移行時に**明示的に変換**する。APIには文字列名を返し、数値依存をフロントへ露出しない。未定義値は受信拒否する。

### 3.3 ドメインの不変条件

- `Equipment`: `Retired`から通常状態へ直接戻せない（新規状態変更の方針はDesktopと一致させる）。
- `InspectionSchedule`: 有効な設備・テンプレート・Inspector・予定日でのみ登録可能、開始後編集・取消不可。
- `Inspection`: 状態遷移は定義された遷移のみ。更新は`Revision`を使う。開始取消（`InProgress`→`NotStarted`）は`CancelStart`だけが行い、初回開始（`CompletedAtUtc`なし）かつ全結果が未入力（値・コメントなし）であること。
- `InspectionResult`: 型別に値の排他性を保証。異常判定はDomainで計算。
- `InspectionPhoto`: 対応点検に紐づき、保存先ルートを超えない。写真所属先の整合はApplicationで検証。
- `AuditLog`: 作成後変更を許可しない。削除権限は通常アプリへ与えない。

## 4. PostgreSQLスキーマ設計

### 4.1 データベース・スキーマと命名

- データベース：`facility_inspection_db`。
- スキーマ：`public`を初期採用（専用DBなので他アプリとの混在なし）。
- ロール：`facility_app`（通常操作）、`facility_migrator`（DDL専用）、`facility_maintenance`（A5M2保守）、`facility_schedule_importer`（一括登録ファンクション所有者、NOLOGIN）、`postgres`（DB管理）。資格情報はSecrets/環境変数で渡す。
- Identityテーブル：ASP.NET Core Identityが生成する`AspNetUsers`、`AspNetRoles`、`AspNetUserRoles`、`AspNetUserClaims`、`AspNetUserLogins`、`AspNetUserTokens`、`AspNetRoleClaims`等。
- 業務テーブル：旧版の11種類を継承。`AuthUserId`、`Revision`、写真状態、テンプレートコード等を追加・変更。
- UUIDはアプリ側生成が基本。RDBMSで発行する場合は`gen_random_uuid()`利用方針を統一。

### 4.2 主要共通列

原則、主要11業務テーブルには下記を用意する。監査・一部の技術テーブルは必要に応じて例外とする。

| 論理列 | PostgreSQL | 必須 | 意味 |
|---|---|---|---|
| `Id` | `uuid` | ○ | PK |
| `CreatedAtUtc` | `timestamptz` | ○ | 作成日時 |
| `UpdatedAtUtc` | `timestamptz` | - | 更新日時 |

### 4.3 FactorySites（工場）

| 列 | 型 | ルール |
|---|---|---|
| Id | uuid | PK |
| Code | varchar(20) | NOT NULL / UNIQUE、Trim＋UpperInvariant |
| Name | varchar(100) | NOT NULL |
| Description | varchar(500) | NULL |
| IsActive | boolean | NOT NULL、default true |

FK：`Locations.FactorySiteId`から参照。関連Locationがあれば物理削除禁止。

### 4.4 Locations（設置場所）

| 列 | 型 | ルール |
|---|---|---|
| Id | uuid | PK |
| FactorySiteId | uuid | NOT NULL / FK→FactorySites, Restrict |
| Code | varchar(30) | NOT NULL、Trim＋UpperInvariant |
| Name | varchar(100) | NOT NULL |
| Floor | varchar(20) | NULL |
| Description | varchar(500) | NULL |
| IsActive | boolean | NOT NULL、default true |

UNIQUE `(FactorySiteId, Code)`、検索用`FactorySiteId`インデックス。

### 4.5 Equipments（設備）

| 列 | 型 | ルール |
|---|---|---|
| Id | uuid | PK |
| LocationId | uuid | NOT NULL / FK→Locations, Restrict |
| EquipmentCode | varchar(30) | NOT NULL / UNIQUE、Trim＋UpperInvariant |
| Name | varchar(100) | NOT NULL |
| EquipmentType | smallint | NOT NULL（EquipmentType） |
| Manufacturer | varchar(100) | NULL |
| ModelNumber | varchar(100) | NULL |
| SerialNumber | varchar(100) | NULL |
| InstalledOn | date | NULL |
| Status | smallint | NOT NULL、default InService |
| Notes | varchar(1000) | NULL |

Index：`LocationId`、`EquipmentType`、`Status`。設備作成時に場所が有効であることをApplicationでも確認する。

### 4.6 Operators（業務担当者）

| 列 | 型 | ルール |
|---|---|---|
| Id | uuid | PK。旧版Operator IDを移行時に保持可能 |
| AuthUserId | uuid | NOT NULL、UNIQUE、FK→AspNetUsers(Id) |
| DisplayName | varchar(100) | NOT NULL |
| IsActive | boolean | NOT NULL |
| LastLoginAtUtc | timestamptz | NULL |

**Desktopとの差**：`LoginId`、`NormalizedLoginId`、`PasswordHash`、`Role`はOperatorsへ重複保存しない。LoginId/NormalizedUserName/PasswordHashはIdentityユーザー、ロールはAspNetUserRolesを参照する。表示用RoleはDTOで集約する。

### 4.7 InspectionTemplates（点検票）

| 列 | 型 | ルール |
|---|---|---|
| Id | uuid | PK |
| TemplateCode | varchar(50) | NOT NULL、正規化、一意バージョンの系列識別 |
| Name | varchar(100) | NOT NULL |
| EquipmentType | smallint | NOT NULL |
| Version | integer | NOT NULL、1以上 |
| IsActive | boolean | NOT NULL、1系列で有効版1件 |
| PublishedAtUtc | timestamptz | NULL、利用開始の固定化判定 |

UNIQUE `(TemplateCode, Version)`。`(TemplateCode) WHERE IsActive=true`の部分UNIQUEは本設計では採用する。同種設備に複数種類の点検票を持てるよう、旧版の`(EquipmentType,Version)`UNIQUEから**仕様変更**する。

原典の`CreatedAt`/`UpdatedAt`と`CreatedAtUtc`/`UpdatedAtUtc`の二重日時はWeb版で整理し、共通UTC日時＋公開日時に統一する。使用開始済み版は項目と判定基準を変更しない。更新時は新しいVersionを発行し、旧版を非アクティブにする。

### 4.8 InspectionTemplateItems（点検項目）

| 列 | 型 | ルール |
|---|---|---|
| Id | uuid | PK |
| InspectionTemplateId | uuid | NOT NULL / FK→Templates, Restrict |
| ItemName | varchar(150) | NOT NULL |
| InputType | smallint | NOT NULL |
| Unit | varchar(20) | NULL |
| MinimumValue | numeric(18,4) | NULL |
| MaximumValue | numeric(18,4) | NULL |
| DisplayOrder | integer | NOT NULL、0以上 |
| IsRequired | boolean | NOT NULL |
| IsActive | boolean | NOT NULL |
| Description | varchar(500) | NULL |

UNIQUE `(InspectionTemplateId, DisplayOrder)`。`Numeric`のみ閾値とUnitを利用。下限＞上限はアプリとDB CHECKで禁止。非Numericに閾値を保存しない。利用開始後の項目の変更・物理削除は禁止する。

### 4.9 InspectionSchedules（点検予定）

| 列 | 型 | ルール |
|---|---|---|
| Id | uuid | PK |
| ScheduledDate | date | NOT NULL |
| EquipmentId | uuid | NOT NULL / FK→Equipments, Restrict |
| InspectionTemplateId | uuid | NOT NULL / FK→Templates, Restrict |
| AssignedOperatorId | uuid | NOT NULL / FK→Operators, Restrict |
| Notes | varchar(500) | NULL |
| IsCancelled | boolean | NOT NULL、default false |

部分UNIQUE `(EquipmentId,ScheduledDate) WHERE IsCancelled=false`。Index：`ScheduledDate`、`AssignedOperatorId,ScheduledDate`。取消後に同設備同日の新しい予定を作れる。取消と同時にAuditを作る。

### 4.10 Inspections（点検実績）

| 列 | 型 | ルール |
|---|---|---|
| Id | uuid | PK |
| InspectionScheduleId | uuid | NOT NULL / UNIQUE / FK→Schedules, Restrict |
| Status | smallint | NOT NULL、default NotStarted |
| PerformedByOperatorId | uuid | NULL / FK→Operators, Restrict |
| StartedAtUtc | timestamptz | NULL |
| CompletedAtUtc | timestamptz | NULL |
| ReviewedAtUtc | timestamptz | NULL |
| ReturnReason | varchar(500) | NULL |
| Revision | bigint | NOT NULL、default 1、ConcurrencyToken |

Start/Resume、SaveDraft、Complete、Approve、Return、写真追加・削除でRevisionを増分。すべて`ExpectedRevision`一致が前提。点検開始前はPerformedByOperatorId=nullを許可する。監査ログとは1対多を検索で関連付ける。

### 4.11 InspectionResults（点検結果）

| 列 | 型 | ルール |
|---|---|---|
| Id | uuid | PK |
| InspectionId | uuid | NOT NULL / FK→Inspections, Restrict |
| InspectionTemplateItemId | uuid | NOT NULL / FK→TemplateItems, Restrict |
| DisplayOrder | integer | NOT NULL、実施時点の順番 |
| ItemName | varchar(200) | NOT NULL、スナップショット |
| InputType | smallint | NOT NULL、スナップショット |
| Unit | varchar(50) | NULL、スナップショット |
| MinimumValueSnapshot | numeric(18,4) | NULL、Web追加 |
| MaximumValueSnapshot | numeric(18,4) | NULL、Web追加 |
| CheckValue | boolean | NULL |
| NumericValue | numeric(18,4) | NULL |
| TextValue | varchar(1000) | NULL |
| IsAbnormal | boolean | NOT NULL |
| Comment | varchar(1000) | NULL |

UNIQUE `(InspectionId,InspectionTemplateItemId)`。実施開始時に有効なテンプレート項目の`InspectionResult`レコードを**空値スナップショットとして生成**する（写真登録前にResult IDが存在するため）。下書き保存では値を更新、完了では必須/全項目の整合を検証する。

### 4.12 InspectionPhotos（写真メタデータ）

| 列 | 型 | ルール |
|---|---|---|
| Id | uuid | PK |
| InspectionId | uuid | NOT NULL / FK→Inspections, Restrict |
| InspectionResultId | uuid | NULL / FK→Results, Restrict（新規登録時は原則必須） |
| StorageKey | varchar(255) | NOT NULL / UNIQUE、サーバー生成 |
| OriginalFileName | varchar(255) | NULL、表示専用・サニタイズ |
| ContentType | varchar(100) | NOT NULL、画像判定後に確定 |
| FileSize | bigint | NOT NULL、正値 |
| ContentHashSha256 | char(64) | NOT NULL、移行検証にも使用 |
| StorageState | varchar(24) | NOT NULL、Staging/Ready/PendingDelete |
| Caption | varchar(200) | NULL |
| DisplayOrder | integer | NOT NULL、0以上 |
| CapturedAtUtc | timestamptz | NOT NULL |

Index：`InspectionId,DisplayOrder`、`InspectionResultId`、`StorageState`。旧版の`RelativePath`を廃止し、クライアントにパスを渡さない。旧データを移行する場合は旧RelativePathを解析して新StorageKeyへ変換し、新たに実ファイルを配置する。

### 4.13 AuditLogs（監査）

| 列 | 型 | ルール |
|---|---|---|
| Id | uuid | PK |
| OccurredAtUtc | timestamptz | NOT NULL |
| OperatorId | uuid | NULL / FK→Operators、失敗ログイン等を考慮 |
| ActionType | smallint | NOT NULL |
| EntityType | smallint | NOT NULL |
| EntityId | uuid | NULL（ログイン失敗等のシステム操作） |
| BeforeValue | jsonb | NULL、公開可能な変更要約 |
| AfterValue | jsonb | NULL、公開可能な変更要約 |
| Reason | varchar(1000) | NULL |
| Succeeded | boolean | NOT NULL |
| CorrelationId | varchar(100) | NULL |

Index：`OccurredAtUtc DESC`、`OperatorId`、`ActionType`、`EntityType,EntityId`。監査ログにPasswordHash、Cookie、原本画像、個人情報全文を入れない。正常なDB更新と同時にコミットする業務ログと、認証失敗等の独立書き込みログを区別する。

### 4.14 DBスキーマ上の主要SQL例

```sql
-- 実スキーマ名はEF Coreの命名方針と一致させる。
CREATE UNIQUE INDEX ux_schedules_equipment_date_active
ON inspection_schedules (equipment_id, scheduled_date)
WHERE is_cancelled = false;

CREATE UNIQUE INDEX ux_template_code_version
ON inspection_templates (template_code, version);

CREATE UNIQUE INDEX ux_template_code_active
ON inspection_templates (template_code)
WHERE is_active = true;

CREATE UNIQUE INDEX ux_results_inspection_item
ON inspection_results (inspection_id, inspection_template_item_id);

CREATE UNIQUE INDEX ux_inspections_schedule
ON inspections (inspection_schedule_id);
```

**注**：上記は概念DDLである。正式なテーブル・列のsnake_case名称、Index作成順序、既存データ補正はEF Core Migrationに合わせて決定する。既存SQLiteのEntity構成をそのままコピーしてPostgreSQLへMigration適用することはしない。

### 4.15 PostgreSQLへの型マッピングと既存差異

| Desktop型・保存 | Web型・保存 | 移行時注意 |
|---|---|---|
| `Guid` | `uuid` | 既存値の保持可否を確認 |
| `DateOnly` | `date` | タイムゾーン変換不要 |
| `DateTimeOffset` | UTC `timestamptz` | オフセットをUTCに正規化 |
| `double?`（閾値） | `decimal?` / `numeric(18,4)` | 丸めルール・有効桁の確認 |
| `decimal?` | `numeric(18,4)` | 旧結果の精度照合 |
| Enumの文字列/整数混在 | `smallint` | 値を明示的に変換し未定義値は停止 |
| `Operator.PasswordHash` | `AspNetUsers.PasswordHash` | 直接コピーではなく移行・再登録方針を定める |
| `Photo.RelativePath` | `StorageKey` / private files | 実ファイルコピーとHash検証 |
| Template `(EquipmentType,Version)` | `(TemplateCode,Version)` | TemplateCode採番・重複解消 |

## 5. DbContextとマイグレーション

### 5.1 コンテキスト

`InspectionDbContext : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>`を採用すると、業務テーブルとIdentityテーブルを**一つのMigration履歴**で管理できる。Identityの既定テーブル構成が業務設定に混ざり過ぎる場合はConfigurationクラスを分離する。

```csharp
public sealed class InspectionDbContext
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>
{
    public DbSet<FactorySite> FactorySites => Set<FactorySite>();
    public DbSet<Location> Locations => Set<Location>();
    public DbSet<Equipment> Equipments => Set<Equipment>();
    public DbSet<Operator> Operators => Set<Operator>();
    public DbSet<InspectionTemplate> InspectionTemplates => Set<InspectionTemplate>();
    public DbSet<InspectionTemplateItem> InspectionTemplateItems => Set<InspectionTemplateItem>();
    public DbSet<InspectionSchedule> InspectionSchedules => Set<InspectionSchedule>();
    public DbSet<Inspection> Inspections => Set<Inspection>();
    public DbSet<InspectionResult> InspectionResults => Set<InspectionResult>();
    public DbSet<InspectionPhoto> InspectionPhotos => Set<InspectionPhoto>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
}
```

EF設定の要点：

- `Inspection.Revision`は`.IsConcurrencyToken()`を指定し、正常更新ごとに必ず増分する。
- 日付/数値/型変換は`IEntityTypeConfiguration<T>`に集約。
- 外部キーの削除動作は明示的に`Restrict`/`NoAction`とし、歴史データの誤削除を防止。
- 部分インデックスはNpgsqlで`HasFilter("is_cancelled = false")`等を使用しMigration内の生成SQLをレビュー。
- エラー時、`DbUpdateConcurrencyException`→409、一意違反→409、FK違反・対象未存在は意味に応じて422/404へ変換。
- Web/APIの起動時に本番DBへ自動Migrationを実行しない。デプロイ手順で別実行。

### 5.2 DB接続・資格情報

- `ConnectionStrings__FacilityDb`を環境変数/Secretで供給し、リポジトリへ埋め込まない。
- `facility_app`は通常DMLと必要なシーケンス権限のみ。DDLはMigration専用のロールで実行。
- PostgreSQLの5432は内部ネットワークのみ。VPS側は `127.0.0.1:5433:5432` のポートマッピング、WindowsからSSHトンネル `127.0.0.1:15433` で保守接続する。APIはNginx経由のみ公開。
- 運用環境では`EnableSensitiveDataLogging`を無効にする。
- ローカル開発のDocker PostgreSQLは`127.0.0.1`だけに公開するため、接続文字列のHostは`localhost`ではなく`127.0.0.1`とする（Windowsで先にIPv6 `::1`へ接続を試み、新規接続ごとに約2秒の待ちが生じるため）。
- 開発時のSQLログ（`Microsoft.EntityFrameworkCore.Database.Command`）は既定で`Warning`とし、必要なときだけ`Information`にする。

## 6. Application Use Case詳細

### 6.1 `CreateSchedule`

**Request**：`ScheduledDate: DateOnly`, `EquipmentId`, `InspectionTemplateId`, `AssignedOperatorId`, `Notes?`。

1. ロール`MaintenanceManager`を検証。
2. `IClock`からJSTの当日を導出し、過去日禁止を検証。
3. Equipmentが存在し`InService`、関連工場・場所が有効か確認。
4. Templateが有効・EquipmentType一致を確認。
5. 担当者が有効Inspectorか、Identityロールと紐付けを検証。
6. `InspectionSchedule`生成、`Inspection(NotStarted, Revision=1)`生成。
7. 両方と`AuditLog(Create)`を同一トランザクションでSaveChanges。
8. 競合により部分UNIQUE違反の場合409 `schedule_duplicate`を返す。

### 6.2 `UpdateSchedule` / `CancelSchedule`

- Managerのみ。`IsCancelled=false`かつInspectionが`NotStarted`であること。
- UpdateはCreateと同じ整合性検証。`AssignedOperatorId`やテンプレート変更の場合、結果の空スナップショットは点検開始前なので未作成のままにする。
- Cancelは`IsCancelled=true`へ変更し、監査に記録。物理削除しない。
- 同時操作はトランザクションで点検状態を再取得し確認。必要なら行ロックを取り、取消と開始の競合を防止する。

### 6.3 `StartInspection` / `StartOrResume`

**Request**：`InspectionId`, `ExpectedRevision`。

1. Cookieから得た認証主体のOperatorIdで予定の担当者を照合。
2. 未取消かつ点検開始可能な状態か判定。
3. 過去移行データにInspectionが欠損する場合は、同一Scheduleに1件のみ新規作成（UNIQUEで競合防止）。
4. `NotStarted`または`Returned`なら`InProgress`へ、`InProgress`なら同じ実施者のみ読み込み継続。
5. 初回開始でテンプレートの有効項目を検証し、`InspectionResult`の**空スナップショット**を1項目1件作る。
6. 初回開始時の`StartedAtUtc`、実施者、Revision増分とAuditLogを保存。
7. 保存済み結果と紐付いた写真メタデータを返す。`Completed`/`Approved`は再開不可。

### 6.3.1 `CancelInspectionStart`

**Request**：`InspectionId`, `ExpectedRevision`。誤って開始した点検を未実施に戻す。

1. 割当本人（Inspector）であること、`ExpectedRevision`一致を検証。
2. 点検に写真の記録（削除待ちを含む）があれば409 `invalid_transition`。写真は結果に紐づくため。
3. `Inspection.CancelStart(now)`：状態`InProgress`、`CompletedAtUtc`なし（差戻し後の再開でない）、全結果が未入力（値・コメントなし）を検証し、満たさなければ409 `invalid_transition`。
4. `Status=NotStarted`、`PerformedByOperatorId`・`StartedAtUtc`をnull、Revision増分。空の結果スナップショットは削除する（再開始時に、その時点の予定のテンプレートから作り直すため）。
5. `AuditLog(InspectionStartCancel)`と同一トランザクションでコミットし、新状態とRevisionを返す。
6. 再開始は通常の`StartOrResume`（6.3）で行う。

### 6.4 `SaveDraft`

**Request**：`InspectionId`, `ExpectedRevision`, `Items: [{TemplateItemId,CheckValue?,NumericValue?,TextValue?,Comment?}]`。

- 対象点検は`InProgress`、自分の担当であること。
- `ExpectedRevision`一致を検証する。アイテムIDはテンプレート所属かつ重複なし。下書きは全項目送信を推奨（未送信項目を消すか維持するか曖昧にしない）。本設計は**全項目スナップショット送信**とする。
- 値種別は厳格、必須未入力は許可。`IsAbnormal`はサーバーで再計算。
- 写真の追加・削除は専用APIを使用し、**Draft APIが送っていない写真を一括削除しない**。この仕様はDesktopの「画面写真一覧を同期」と異なるWeb向け変更。
- Result更新＋Revision増分＋AuditLog(DraftSave)を同一トランザクションで保存し、新Revisionを返す。
- 二重送信によって同一結果が二重挿入されないよう、既存Resultの更新を基本とする。

### 6.5 `CompleteInspection`

**Request**：`InspectionId`, `ExpectedRevision`。事前の下書き保存が完了していること。完了API自体は結果値を再送せず、DB保存済み値を正として検証する。

1. ロール・所有権・状態`InProgress`・Revisionを検証。
2. Scheduleとテンプレート固定版を取得。
3. アクティブなテンプレート項目とResultの集合が一致するか検証（不足/余剰/重複を拒否）。
4. 必須項目の入力が存在すること、数値の形式・型・有効範囲を検証する。閾値外はエラーにせず`IsAbnormal=true`。
5. Result値、結果側スナップショット、画像Ready状態を照合。
6. `Inspection.Complete(now)`、Revision増分、`AuditLog(InspectionComplete)`。
7. 同一トランザクションでコミット。新状態とRevisionを返す。

**注意**：この方式ではUIが「下書き保存 → そのレスポンスのRevisionで完了」の順に実行し、保存のネットワークエラー時は完了を実行しない。未保存の画面値を完了APIが暗黙に取り込むことはない。

### 6.6 `ApproveInspection` / `ReturnInspection`

- Managerのみ、`Status=Completed`かつRevision一致が必要。
- Approve：`Inspection.Approve(now)`、`AuditLog(Approve)`を同一コミット。
- Return：理由はTrim後1～500文字。`Inspection.Return(reason,now)`、`AuditLog(ReturnForCorrection)`を同一コミット。
- Approved後の通常編集は禁止。Returnedからの再開後は結果を保持し、修正可能。
- 承認者本人と実施者が同一になるのを禁止するかは要件上未確定。本設計ではManagerは直接点検実施しないため通常発生しない。

### 6.7 `GetNotStarted` / `GetAbnormal` / `GetApprovalPending`

```sql
-- 未実施：新規予定のNotStartedを漏らさない
SELECT s.*
FROM inspection_schedules s
LEFT JOIN inspections i ON i.inspection_schedule_id = s.id
WHERE s.is_cancelled = false
  AND (i.id IS NULL OR i.status = 1);
```

- `GetAbnormal`は`InspectionResults.IsAbnormal=true`の結果単位。Equipment、Schedule、PerformedBy、写真件数を関連付ける。
- `GetApprovalPending`は`Status=Completed`、予定取消を除外。
- `page>=1`、`1<=pageSize<=100`、ソートホワイトリスト、件数上限を適用。ユーザー入力をSQL ORDER BY文字列へ直接連結しない。

### 6.8 `PublishTemplateVersion`

- 新テンプレートは`TemplateCode`（例：`AIR-COMPRESSOR-DAILY`）とVersionで識別。
- 使用開始前のドラフト版のみ直接編集可。公開または予定利用後の版は変更不可。
- 更新時は同じTemplateCodeでVersionを+1して**新しいIDのテンプレートと項目**を複製する。
- 最新版を有効化する際、旧版を無効化し一意制約を満たす。すでに作成されたScheduleは旧版IDを保持。
- 旧データのTemplateCodeをどのルールで採番するかは移行設計で確定する。

### 6.9 `SetOperatorActive` とロール変更

- Identity UserとOperatorの有効性を一つのApplication Use Caseから変更。
- 最後の有効Managerの無効化/降格を禁止し、Manager残数チェックと更新はロック/トランザクションで競合対策する。
- Roleの正はIdentity Roles、Operatorは重複Roleを持たない。
- 変更後はSecurityStampを更新し、既存ログインが無期限に旧ロール権限を持たないようにする。

## 7. REST API設計

共通プレフィックス：`/api/v1`。VPS APIベースURL：<https://facility-api.oybusin.com>。認証はSame-Origin Cookie、状態変更にはCSRF防御ヘッダーを使用。すべての保護APIでHTTPSを前提とする。

### 7.1 認証

| Method | Path | 認可 | 用途 |
|---|---|---|---|
| POST | `/auth/login` | 匿名 | ログイン、Cookie発行、レート制限 |
| POST | `/auth/logout` | 認証済 | セッション失効（サーバー側の記録を削除。写し取られたCookieも以後401） |
| GET | `/auth/me` | 認証済 | 認証情報、OperatorId、Role、DisplayName |
| GET | `/auth/csrf` | 匿名/認証済 | CSRFトークン取得（秘匿・キャッシュ制御） |

### 7.2 業務エンドポイント

| Method | Path | ロール | 処理 |
|---|---|---|---|
| GET | `/equipments` | Manager | 設備一覧 |
| POST | `/equipments` | Manager | 設備登録 |
| GET | `/equipments/{id}` | Manager | 設備詳細 |
| PUT | `/equipments/{id}` | Manager | 設備更新 |
| GET | `/templates` | Manager | テンプレート一覧 |
| POST | `/templates` | Manager | テンプレート作成 |
| POST | `/templates/{id}/versions` | Manager | 新版公開/作成 |
| PATCH | `/templates/{id}/active` | Manager | 有効版切替 |
| GET | `/schedules` | Manager / Inspector（自分のみ） | 予定検索 |
| POST | `/schedules` | Manager | 予定作成 |
| PUT | `/schedules/{id}` | Manager | 予定更新 |
| POST | `/schedules/{id}/cancel` | Manager | 予定取消 |
| POST | `/schedules/{id}/start` | Inspector（本人） | 点検開始・再開 |
| GET | `/inspections` | Manager / Inspector（自分のみ） | 点検一覧 |
| GET | `/inspections/{id}` | Manager / Inspector（本人） | 点検詳細 |
| PUT | `/inspections/{id}/draft` | Inspector（本人） | 下書き |
| POST | `/inspections/{id}/cancel-start` | Inspector（本人） | 開始取消（条件は6.3.1） |
| POST | `/inspections/{id}/complete` | Inspector（本人） | 完了 |
| POST | `/inspections/{id}/approve` | Manager | 承認 |
| POST | `/inspections/{id}/return` | Manager | 差戻し |
| GET | `/inspections/not-started` | Manager | 未実施 |
| GET | `/inspections/abnormal` | Manager | 異常結果 |
| GET | `/inspections/approval-pending` | Manager | 承認待ち |
| POST | `/inspections/{id}/results/{resultId}/photos` | Inspector（本人） | 項目写真登録 |
| DELETE | `/photos/{id}` | Inspector（本人） | 写真削除（論理→物理遅延） |
| GET | `/photos/{id}/content` | Manager / Inspector（本人） | 認証付き写真取得 |
| GET | `/operators` | Manager | 担当者一覧 |
| POST | `/operators` | Manager | 担当者登録 |
| PUT | `/operators/{id}` | Manager | 担当者更新 |
| PATCH | `/operators/{id}/active` | Manager | 有効切替 |
| GET | `/audit-logs` | Manager | 監査ログ検索 |
| GET | `/operations/backups` | Manager | バックアップ状態の取得（監視・保守用。v0.2で管理画面からは使用しない。実行/復元は提供しない） |

### 7.3 リクエスト・レスポンス例

**下書き**：

```json
{
  "expectedRevision": 3,
  "items": [
    {"templateItemId":"7e7cc38d-35d6-4f85-bc28-b7c936dd0001","checkValue":true,"numericValue":null,"textValue":null,"comment":"確認済み"},
    {"templateItemId":"7e7cc38d-35d6-4f85-bc28-b7c936dd0002","checkValue":null,"numericValue":0.7,"textValue":null,"comment":null}
  ]
}
```

**成功時**（レスポンス200）：

```json
{
  "inspectionId":"4a3b4f63-aa34-4e46-a13d-91e0fd8d0001",
  "status":"InProgress",
  "revision":4,
  "savedAtUtc":"2026-11-21T00:00:00Z"
}
```

ID・値は例示であり実データではない。

**差戻し**：

```json
{"expectedRevision": 8, "reason": "数値項目の測定条件を確認してください。"}
```

### 7.4 HTTPエラー・ProblemDetails

| HTTP | Error code例 | 意味 |
|---:|---|---|
| 400 | `invalid_request` | JSON不正・必須パラメータ欠落 |
| 401 | `unauthenticated` | セッションなし／失効 |
| 403 | `forbidden` | 認証済だが管理権限なし |
| 404 | `not_found` | 対象なし、担当外の点検を秘匿 |
| 409 | `stale_revision` | 更新競合 |
| 409 | `schedule_duplicate` | 同設備同日の有効予定重複 |
| 409 | `invalid_transition` | 状態遷移不可 |
| 422 | `validation_failed` | 項目不一致・型不正・必須未入力 |
| 413 | `photo_too_large` | アップロード上限超過 |
| 429 | `rate_limited` | ログイン等のレート制限 |
| 500 | `internal_error` | 予期しない例外、内部詳細を公開しない |

レスポンスは`application/problem+json`を基本とし、`code`、`traceId`、検証エラーの項目名を拡張情報で返す。入力検証の機械可読な`code`と日本語UIメッセージは分離する。

### 7.5 一覧レスポンス

```json
{
  "items": [],
  "page": 1,
  "pageSize": 5,
  "totalCount": 0,
  "sort": "scheduledDateDesc"
}
```

- 画面の初期ページサイズ：点検者一覧・状態・未実施・異常は5、監査ログは10。
- DBが全件を返してフロントで切り取る方式にしない。件数・項目と期間を指定する。

## 8. 同時実行・トランザクション

### 8.1 Revision方式

1. 画面表示時に`Revision`を受け取る。
2. 更新APIは`ExpectedRevision`を必須とする。
3. EF CoreのConcurrencyTokenで旧値一致条件付きUPDATEを行う。
4. 成功時にRevisionを+1して返す。
5. `DbUpdateConcurrencyException`→409 `stale_revision`とし、再読込と差分確認を促す。

同時の下書き保存、完了、承認、開始取消、写真追加・削除はすべて点検Revisionに参加する。写真アップロード処理中の競合はファイルの後片付けも行う。`Revision`を照合するだけで更新せずに放置する読み取り→書き込みを避け、DBの条件付き更新で原子性を確保する。

### 8.2 予定重複と取消・開始の競合

- 予定重複は検査クエリだけでなくPostgreSQL部分UNIQUEで最終保証。
- 予定取消と点検開始の競合はSchedule/Inspectionのロック順序を一定にして処理。必要なら`SELECT ... FOR UPDATE`相当を使用。
- 2回のStartが同時に来てもScheduleに対するInspectionは1件のみ。UNIQUE違反は再取得して状態を判断。

### 8.3 写真とDBの非原子的な更新

写真ファイルとPostgreSQLを単一トランザクションにはできないため、ファイル先行・DB先行それぞれの障害を前提とする。`StorageState`と定期Reconcileで回復し、利用画面へはReady状態だけ表示する。ファイルが存在しない場合は再試行や管理者調査に残し、空画像の正常応答は返さない。

## 9. 写真処理詳細

### 9.1 写真アップロード

入力：`InspectionId`、`InspectionResultId`、`ExpectedRevision`、`IFormFile`、Caption（任意）。

1. Cookie/CSRFと担当者・状態InProgress・対象Resultが当該Inspectionに属することを検証。
2. サイズ上限・許可形式（初期候補JPEG/PNG/WebP）・画像内容・圧縮爆弾対策等を検証。
3. `staging/{random-key}`にファイルを保存しSHA-256計算。元ファイル名はパスに使用しない。
4. DBトランザクションで`InspectionPhoto(StorageState=Staging)`、Revision増分、Auditを記録。
5. ファイルを`active/{StorageKey}`へ確定し、Readyへ更新する。途中失敗は復旧ジョブへ委譲する。
6. レスポンスにはPhotoId・写真表示API・新Revisionを返す。Readyへ至るまでUIでは処理中表示。

一時・確定ストレージのパスはユーザー入力をそのまま結合しない。Nginxの静的ファイル配信対象に写真フォルダーを含めない。

### 9.2 写真参照と削除

- GET：写真が所属するInspectionの権限を確認してからストリーミング。適切な`Content-Type`、`nosniff`、非公開キャッシュ制御を返す。
- DELETE：実施中かつ担当者一致、Revision一致。メタデータをPendingDeleteにし、画面には出さない。物理ファイルを削除・trash移動する非同期ワーカーを用意する。
- **30日退避**：未参照または削除予約されたファイルをtrashへ。30日経過後に消去。DB上の履歴をどう保持するかは写真の消去ポリシーに従い、削除メタを残す場合もStorageKeyの公開を避ける。
- 未参照stagingは1時間経過後に整理。ワーカーは冪等に動作し、二重実行で障害にならない。

### 9.3 写真のバックアップ

写真バックアップに対象ファイルの`StorageKey`、Size、SHA-256を列挙できるようにし、DBダンプと同じバックアップセットIDで保管。復元後に`Ready`写真のファイル存在・サイズ・Hash一致を検査する。

## 10. 認証詳細

### 10.1 Identityモデル

```csharp
public sealed class ApplicationUser : IdentityUser<Guid>
{
    // 認証識別子のみを保持。業務担当者情報はOperatorに置く。
}
```

- `AspNetUsers.UserName`にLoginIdを置き、IdentityのNormalizedUserNameをユニーク検索に利用する。
- パスワードはIdentity PasswordHasherの出力を保存し平文を永続化しない。
- `AspNetUserRoles`がInspector/MaintenanceManager権限の正本。
- Operator.IdはAuditやScheduleで参照、AuthUserIdがIdentityユーザーへ紐付く。
- セッションにOperatorId・Roleだけを永続的な正本として埋め込まず、失効/権限変更が反映される仕組みを組み込む。
- **サーバー側セッション**：ログインごとにセッションIDを発行し、`asp_net_user_tokens`（LoginProvider=`fi:session`、Name=セッションID、Value=最終利用時刻）に記録する。セッションIDは暗号化された認証チケットのプロパティ（`fi.sid`）に入れ、毎リクエストの検証（`OnValidatePrincipal`）で記録の有無を確かめる。ログアウトは記録を消すため、ログアウト前に写し取られたCookieもその時点で401になる。ほかの端末のセッションは残る（全端末の失効はパスワード再設定・ロール変更のSecurityStamp更新で行う）。最終利用時刻は5分間隔で更新し、期限（`Authentication:ExpireMinutes`）を過ぎた記録はその利用者の次回ログイン時に削除する。テーブルを増やさないためIdentityの既存テーブルを使い、Migrationは不要。この仕組みより前に発行されたCookie（セッションIDなし）は受け付けないので、導入時に1回だけ再ログインが必要。

### 10.2 Cookie/CSRF

- Cookie: `Secure=true`、`HttpOnly=true`、適切な`SameSite`、限定されたPath/Domain、合理的な有効期限。
- 状態変更`POST/PUT/PATCH/DELETE`について、Antiforgery Tokenを発行しヘッダーで検証する。JSON APIでもCookie認証であるためCSRF対策を省略しない。
- GETには副作用を持たせない。ログイン・ログアウトもCSRF脅威モデルに含める。
- ログイン回数制限・アカウントロックアウト、失敗監査（利用者存在を伏せる）、HTTPS前提。
- APIエンドポイントが未認証なら302画面遷移ではなく401を返すよう設定。
- フロント（Vercel）は `API_ORIGIN=https://facility-api.oybusin.com` を設定し、rewritesで `/api/v1/*` をAPIへ中継する。ブラウザから見て同一オリジンになるため、Cookie認証とCSRF対策をそのまま使う。CORSは開けない。
- デモ環境では見学用に `admin`（MaintenanceManager。ローカルの初期値とは異なる）と `inspector1`～`inspector3`（Inspector）のパスワードを公開する（値はREADME）。Identityのロックアウトは5回の失敗で15分間。通常の起動ではSeedを無効にする。公開する見学用アカウントのパスワードを除き、実パスワード（DBロール等）は設計書やGitに記録しない。

### 10.3 認可

- 属性 `[Authorize(Policy = "MaintenanceManagerOnly")]` 等は入口のロール検査。
- 個別Inspectionの所有権チェックはApplication/Resource Authorizationで必ず実施。
- 管理者ダッシュボード/全件参照はInspectorに公開しない。
- 写真GETも親Inspectionへ辿り、未認証・権限外にストレージファイルを直接返さない。

## 11. フロント詳細

### 11.1 画面コンポーネント構造

| 画面 | 主なコンポーネント | API |
|---|---|---|
| Login | LoginForm、PasswordInput（表示切替）、ErrorBanner、ログアウト完了の案内 | auth/login, auth/me |
| Shell（共通） | Sidebar/Drawer、LogoutDialog（ログイン者表示・未保存警告） | auth/logout |
| Member Dashboard | Calendar、DailyScheduleList、StatusBadge、StartConfirmDialog | schedules, schedules/start |
| Inspection List | FilterBar、DataTable、Pagination | inspections |
| Inspection Entry | InspectionHeader、CancelStart、ResultEditor、PhotoPanel、DirtyGuard、SaveBar | inspection detail/draft/complete/cancel-start/photos |
| Admin Dashboard | SummaryCards、RecentInspections、PendingQueue | stats/inspections（集計APIを別途定義） |
| Schedule Calendar | Calendar、ScheduleDialog、DependentSelect | schedules/equipment/templates/operators |
| Approval Detail | ResultSummary、AbnormalSummary、PhotoGallery、ApproveReturnDialog | detail/approve/return |
| Equipment | EquipmentTable、EquipmentForm | equipments |
| Templates | TemplateList、TemplateVersionEditor | templates |
| Operators | OperatorTable、OperatorForm | operators |
| AuditLogs | AuditFilters、LogTable | audit-logs |

### 11.2 点検入力のページライフサイクル

1. `GET /inspections/{id}`で権限と状態確認、項目の結果・写真・Revision取得。
2. テンプレート項目ごとに入力部品を切替：NormalAbnormal、DoneNotDone、Numeric、Text。
3. 数値はフォームでは文字列として入力し、サーバーへ送る前に文化依存しない数値へ変換。値が不正なら完了前にエラー表示。
4. 「下書き保存」で入力一覧とExpectedRevisionを送信し、レスポンスRevisionを画面状態に反映。
5. 写真の追加・削除は専用APIで実施し、その都度Revisionを更新する。
6. 「完了」は保存未反映の変更があれば**下書きを保存してから**実行。409時は処理を止めて再読込。
7. 画面内遷移はDirtyGuard、ブラウザ離脱は可能な範囲でbeforeunload警告。ログアウト時はログアウト確認Dialogの中で未保存を警告する。
8. 初回開始で何も保存していない間（値・コメント・写真なし、未保存の変更なし）だけ、ヘッダー下に「開始を取り消す」を表示する。主要操作（下書き保存・完了）から離して置き、確認Dialogを経て`cancel-start`を呼び、成功後は予定画面へ戻る。

### 11.3 日付・状態・エラー

- 予定日は`YYYY-MM-DD`の文字列として扱い、タイムゾーン変換で日付が前日にずれないようにする。
- 作成/レビュー時刻はAPIのUTC ISO8601をJSTへ表示変換。
- 状態文言：未実施、実施中、完了・承認待ち、差戻し、承認済み。
- エラーはFormFieldErrorとAlertを組み合わせ、HTTP `code`から利用者向け文言を解決する。
- 設備状態による予定候補の絞り込みはクライアントでも実施するがAPIで再検査する。

### 11.4 ページング

| 一覧 | 初期件数 |
|---|---:|
| 担当者点検一覧 | 5 |
| 全点検実施状況 | 5 |
| 未実施一覧 | 5 |
| 異常一覧 | 5 |
| 操作履歴 | 10 |

読み込み中はボタンの二重クリックを禁止。データが0件のときも正常な空状態を表示する。

## 12. 監査詳細

| きっかけ | ActionType例 | 内容 |
|---|---|---|
| 予定・設備・担当者作成 | Create | 操作者、対象ID、変更要約 |
| DB保守一括予定登録 | Create（1） | InspectionSchedule（2）、予定ID、after_value、DB実行ユーザーと共通correlation_id（14.7） |
| 更新 | Update | 変更前後の差分（秘匿項目を除く） |
| 予定取消 | Cancel | 理由/対象、日時 |
| 点検開始 | InspectionStart | 実施者、状態変更 |
| 差戻し後の再開 | InspectionResume（追加） | 状態変更 |
| 開始取消 | InspectionStartCancel | 状態変更（InProgress→NotStarted）、Revision |
| 下書き保存 | DraftSave（追加） | Revision、更新項目数。入力原本を無制限保存しない |
| 点検完了 | InspectionComplete | 完了時刻、結果件数、異常数 |
| 承認 | Approve | 審査者、状態変更 |
| 差戻し | ReturnForCorrection | 理由、状態変更 |
| 写真追加/削除 | PhotoAdded/PhotoDeleted（追加） | PhotoId、実施者 |
| 認証成功/失敗 | Login / LoginFailed（追加） | 成否、時刻。パスワードは記録しない |
| ログアウト | Logout | サーバー側のセッション記録を削除し、Cookieも消す（10.1） |

AuditActionTypeに新コードを割り当てる際は既存値と競合しないよう定数を確定し、Migration・JSON契約へ反映する。監査成功ログは業務更新と同じDBトランザクション、ログイン失敗は独立保存とする。

## 13. エラー設計

### 13.1 例外の扱い

- `DomainException`：状態遷移・業務制約違反を表し、業務コードへ変換。
- `ValidationException`：入力形式・必須・数値精度等を表し、422。
- `DbUpdateConcurrencyException`：古いRevision、409。
- `PostgresException`の固有エラーコードはInfrastructureで分類し、DB名・SQL・資格情報を外部に返さない。
- 想定外例外は500とCorrelationId。内部スタックトレースは開発・監視ログ側のみ。
- ファイル保存失敗は状態をReadyへしない。修復ジョブと運用アラートへつなげる。

### 13.2 二重実行防止

- UIは処理中にボタンを無効化するが、APIはそれに依存しない。
- 完了、承認、取消などは現在の状態とRevisionで二重処理を拒否。
- 写真アップロードのリトライは重複が起こり得るため、必要に応じてIdempotency-Keyを導入。初期段階でも同一ファイルが二重送信された場合の検出・削除手順をテストする。

## 14. 本番環境運用詳細

### 14.1 Docker Composeの構成要素

```text
facility-inspection-vps-api-1    # ASP.NET Core .NET 10 API :8080（内部）
facility-inspection-vps-db-1     # postgres:16-alpine :5432（VPS loopback :5433）
migrate                         # Compose tools profile、Migration専用
invoice-system-nginx            # 既存共有Nginx :80/:443（別Compose）
```

2026-12-07現在、Next.jsはローカル起動のためVPSのComposeには含めない。写真整理はAPI内のHostedService。DBはFacility専用Volume、認証キーはkeys Volume、写真はホストの専用ディレクトリをマウントする。

Composeプロジェクト名を既存Invoice/FAQと分離する。内部ネットワーク接続・名前解決・PostgreSQLの接続ユーザー権限を確認。既存PostgreSQLコンテナの再構築や無条件アップグレードはしない。

### 14.2 Nginx経路

```text
http://facility-api.oybusin.com/         -> HTTPS（ACME challengeを除く）
https://facility-api.oybusin.com/api/v1/... -> facility-inspection-api:8080/api/v1/...
https://facility-api.oybusin.com/health/... -> facility-inspection-api:8080/health/...
```

Nginxは同じVPS上の既存のコンテナを共用し、Facilityは独立したserver_nameでルーティングする。証明書はLet's Encrypt（certbotで自動更新）。写真アップロードの上限はNginx（`client_max_body_size 32m`）をAPI（1枚10MB）以上にして整合させる。

### 14.3 設定項目

| 環境変数/設定 | 目的 | 秘密 |
|---|---|:---:|
| `ConnectionStrings__FacilityDb` | PostgreSQL接続文字列 | ○ |
| `ASPNETCORE_ENVIRONMENT` | 環境分離 | - |
| `Authentication__CookieName` | Cookie名 | - |
| `Authentication__ExpireMinutes` | セッション寿命 | - |
| `Storage__RootPath` | 写真ボリューム | - |
| `Storage__MaxUploadBytes` | 写真上限 | - |
| `AllowedHosts` / `FACILITY_PUBLIC_HOST` | facility-api.oybusin.com | - |
| `ForwardedHeaders__KnownProxy` / `FACILITY_PROXY_IP` | 既存Nginxの信頼済みIP | - |
| `Authentication__RequireSecureCookie` | VPSではtrue | - |
| `API_ORIGIN`（Next.js側） | https://facility-api.oybusin.com（ローカル既定http://localhost:5080） | - |
| `Logging__Level` | ログレベル | - |
| `DataProtection__KeyRingPath` | Cookie暗号化キー永続化 | 取扱注意 |
| `DemoSeed__Enabled` | デモデータ投入の可否（本番は`false`） | - |
| `DemoSeed__ManagerPassword` / `DemoSeed__InspectorPassword` | デモユーザーの初期パスワード（ローカル専用値とは分離。VPS初期Seed時のみ別途設定、通常は設定しない） | ○ |

ASP.NET Core Data Protection Key Ringはコンテナ再作成で消えない永続ボリュームに保管し、権限を限定する。Secretや実パスワードはGitにコミットしない（例外：見学用に公開するVPSデモの `admin`・`inspector1`～`inspector3` のパスワード。11章認証の記載を参照）。

### 14.4 バックアップ・復元

**バックアップ処理（VPS）**：

1. アプリの書込が続く状態でも整合したDBダンプが作れるよう`pg_dump`を使用。
2. 写真ファイルの状態がDBダンプとずれ得るため、バックアップセットID・取得開始/終了時刻・ファイル一覧を記録。必要なら一時的に書込を止めて一貫したスナップショットを取得。
3. DBダンプ、DBロール、写真、Data Protectionキー、Manifest・SHA256SUMSを取得し、VPS外へ退避する。2026-12-07登録前セットはWindowsへの転送・全ファイルSHA-256照合済み。暗号化・保持世代は別途確定。
4. 復元は新しい隔離環境でDB→写真の順に実施し、Readyの画像Hash・主要FK/件数を照合。成功時の切替手順を用意。
5. 復元はWeb UIへ開放せず、運用権限を持つ管理者が記録付きで実施する。
6. バックアップの成否はWeb管理画面に表示しない（ADM-213は廃止）。サーバー管理者がManifestと`/operations/backups`（監視用）で確認し、失敗・未実行は運用監視で通知する。

**注意**：`pg_dump`はDBについてのスナップショットであり、ファイル保存領域まで同時にスナップショット化するものではない。バックアップ一貫性は運用で追加対策が必要。

### 14.5 監視と障害対応

- `/health/live`は生存、`/health/ready`は依存先利用可能性。
- ディスク使用率、PostgreSQL容量、写真量、Compose再起動回数、HTTP 5xx、認証失敗率を監視。
- Nginx/TLS更新を既存運用に統合。既存Invoiceと同一ドメインでパスを共有する場合はルーティング衝突に注意。
- デプロイ時はMigrationの適用記録・DBバックアップID・イメージタグをログに残す。

### 14.6 デモデータ投入

**実行**：`dotnet run --project src/FacilityInspection.Api -- --seed-demo`（ローカルは`scripts/seed-demo.ps1`）。`DemoSeed:Enabled=false`なら終了コード1で拒否し、パスワード2種が未設定でも拒否する。

**構成**：

| クラス | 責務 |
|---|---|
| `DemoDataBuilder` | ドメインのエンティティだけで工場〜点検・操作履歴・写真の割当を組み立てる（DB・ファイルに触れない）。固定シードの乱数で、同じ日に実行すれば同じ内容 |
| `DemoDataSeeder` | Identityユーザー・ロールの作成、Builderの結果の保存、サンプル写真のストレージ保存を1回の`SaveChanges`で行う |

**ユーザー**：`admin`（MaintenanceManager）、`inspector1`～`inspector3`（Inspector）、`inspector9`（無効なInspector）。パスワードはロール別に設定値から取る。

**データ**（今日＝業務タイムゾーンの当日）：

| 種類 | 内容 |
|---|---|
| マスタ | 工場2、設置場所5、設備11台（AirCompressor 3、CoolingWaterPump 3、Ventilation 3、DustCollector 1、Other 1。UnderMaintenance・Suspended・Retiredを各1台） |
| 点検票 | 設備種別ごとに5種類を公開・使用中。`AIR-COMPRESSOR-DAILY`はv2の下書きも作る。統合テストが前提とするv1の4項目（外観・異音／吐出圧力0.60～0.80MPa／ドレン排出／特記事項）は変えない |
| 予定 | 今日−27日～今日+14日。コンプレッサー・ポンプ4台は平日（今日が週末でも今日は作る）、換気ファン・集じん機・純水装置4台は週1回（今日と同じ曜日、週末なら月曜）。担当はinspector1～3に固定割当。今後の予定1件を取消 |
| 状態 | 未来＝NotStarted。今日＝入力途中1件・完了1～2件（週次が今日にある場合は換気ファン1台も完了）・ほかNotStarted。直近3日＝75%を承認待ち。それ以前＝承認済み。固定位置に差戻し中2件、期限切れ未実施2件、差戻し→再完了→承認の履歴2件 |
| 結果 | 項目ごとに正常範囲・異常範囲の値を持ち、約8%の点検で1項目を異常にする（差戻し関連と今日の完了分は必ず異常）。異常にはコメントを付ける |
| 写真 | コンプレッサー・ポンプ・換気ファンの異常項目と一部の外観に添付（約20枚）。staging保存→active確定→Readyの通常手順 |
| 操作履歴 | 予定作成・開始・下書き・完了・差戻し・再開・承認・取消・写真追加を、各出来事の日時（JST 8:30以降の作業時間帯）で記録。今日の分は現在時刻より未来にならないよう前へずらす |

**冪等性**：ユーザーは無ければ作る。`FactorySites`が1件でもあれば以降を投入しない。入れ直しは`scripts/db-reset.ps1`（DBボリュームと`.local-storage/photos`を削除→Migration→投入）。

### 14.7 点検予定の期間一括登録

**SQL**（`deploy/vps/sql/`）：

| ファイル | 実行主体・用途 |
|---|---|
| `bulk-create-inspection-schedules.sql` | postgresで導入、専用NOLOGINロールとSECURITY DEFINERファンクション |
| `test-bulk-inspection-schedules.sql` | postgresで実行、保守ロールに切替、ROLLBACK |
| `register-inspection-schedules-2026-12-18-to-2027-03-31.sql` | 登録の例。A5M2のfacility_maintenanceで実行 |

**インターフェース**：`public.bulk_create_inspection_schedules(p_from_date date, p_to_date date, p_dry_run boolean DEFAULT true, p_expected_insert_count integer DEFAULT NULL)`。返却：candidate_count、existing_count、pending_count、inserted_count、inspection_count、audit_count、batch_id。

- JST当日以降、最大366日。有限日付、件数非負、本登録では期待件数必須。dry runは書込みなし。
- `AC-001/002` → AIR-COMPRESSOR-DAILY v1 / inspector1、`CWP-001/002` → COOLING-PUMP-DAILY v1 / inspector2（平日）。`DC-001` → DUST-COLLECTOR-WEEKLY v1、`PW-001` → PURE-WATER-WEEKLY v1、`VF-001/002` → VENTILATION-WEEKLY v1（木曜、inspector3）。祝日除外なし。対応変更時にはSQLとマスターをレビューする。
- 設備・工場・場所・テンプレート・有効点検項目・担当者とInspectorロールの適合を確認。8設備の一意な対応が不成立なら中止。
- 同一設備・同一日付の既存予定は取消済みを含め除外する。期待件数不一致・DB制約違反・各表の登録数不一致は例外で全体を中止する。実行時は他の予定・マスター更新を停止。
- 予定は `is_cancelled=false`、実績は `status=1 (NotStarted)`・`revision=1`、開始・完了等はNULL。結果・写真は作成しない。IDはPostgreSQL 16の `gen_random_uuid()`。
- 監査は予定ごとに `action_type=1 (Create)`・`entity_type=2 (InspectionSchedule)`・entity_id=予定ID、operator_id=NULL、after_valueに予定の内容、reasonにsession_user、correlation_idに一括ID、succeeded=true。
- `facility_schedule_importer` はNOLOGIN、必要なマスター参照と3表のINSERT・必要なRETURNING列のみを許可。SECURITY DEFINERのsearch_path固定、PUBLICの実行権限を剥奪し `facility_maintenance` に限定。保守ロールに残っている予定への直接INSERT権限は取り消す予定。認証・監査の直接参照を保守ロールへ付与しない。

- 実績の初期状態・Revision・監査の形式はAPIと同じ形でSQLに直接書いている。ドメインの規則や監査の項目を変えたときは、このファンクションも見直す。

**検証**：導入時に `test-bulk-inspection-schedules.sql` で、事前確認（書込みなし）、不正な期間・期待件数の不一致の拒否、3表の登録数・再実行で0件・月別件数・紐付けを確認し、すべてROLLBACKする。実施記録はVPS構築・運用手順（5.1）。

## 15. テスト詳細（最小セット）

### 15.1 Domain単体

| Test ID | 入力・状況 | 期待値 |
|---|---|---|
| D-01 | `InProgress→Completed` | 成功 |
| D-02 | `Approved→InProgress` | 拒否 |
| D-03 | 差戻し理由空/501文字 | 拒否 |
| D-04 | Numericの下限より小、下限と同値、上限と同値、上限超 | 異常/正常/正常/異常 |
| D-05 | `CheckValue=false` | 異常 |
| D-06 | Text入力 | 自動異常なし |
| D-07 | 必須未入力でDraft | 保存可能 |
| D-08 | 必須未入力でComplete | 422 |
| D-09 | 異なる入力型を同時送信 | 422 |
| D-10 | 同一テンプレート項目IDを二重送信 | 422 |
| D-11 | 未入力の初回開始で開始取消 | `NotStarted`、実施者・開始日時・結果なし、再開始可能 |
| D-12 | 入力保存後／差戻し再開後に開始取消 | 拒否 |
| D-13 | 各マスタ・予定・写真・結果の文字数：上限ちょうど／上限+1 | 受付／422。上限はドメインの定数から取る |
| D-14 | 必須項目が空・空白のみ、任意項目が空白のみ | 拒否／null として保存。前後の空白は文字数に数えない |
| D-15 | 数値 numeric(18,4) の最大値・整数部15桁・小数部5桁、未定義の列挙値、負の表示順、下限＝上限 | 受付・拒否・拒否・拒否・拒否・受付 |

### 15.2 PostgreSQL統合

| Test ID | 操作 | 期待値 |
|---|---|---|
| DB-01 | 空DBにMigration | テーブル/Index/FK構築成功 |
| DB-02 | 同設備同日の有効予定を2件同時登録 | 片方だけ成功、片方409 |
| DB-03 | 取消後の同設備同日再作成 | 成功 |
| DB-04 | ScheduleにInspectionを2件 | UNIQUE違反（`ux_inspections_schedule`）。アプリを通さずDBへ直接追加して確認 |
| DB-05 | 同一Inspection/TemplateItemのResultを2件 | UNIQUE違反（`ux_results_inspection_item`）。既存の行をSQLで複製して確認 |
| DB-06 | 古いRevisionで下書き | 409、先行更新が維持される |
| DB-07 | 完了直前に他端末が写真追加 | 古いRevisionの完了を409で拒否し実施中のまま。読み直したRevisionなら完了でき写真も残る |
| DB-08 | 監査書込失敗 | 業務変更もロールバック。テストは対象の点検の完了の監査だけを失敗させるトリガーで確認（500、内部情報は返さない、状態・Revisionは元のまま） |
| DB-09 | テンプレート新版発行 | 旧予定が旧版を参照し続ける |
| DB-10 | 未実施検索 | NotStarted行あり・Inspection欠損の両方を取得 |
| DB-11 | デモデータ投入後のDB | 全状態の点検、異常結果、取消済み予定、Readyの写真がある。写真をAPIから取得でき、ロール別パスワードでログインでき、無効な担当者はログインできない |

### 15.3 API認証・写真

| Test ID | シナリオ | 期待値 |
|---|---|---|
| API-01 | 匿名がGET `/inspections` | 401 |
| API-02 | Inspectorが管理API | 403 |
| API-03 | Inspectorが他人の点検へアクセス | 404相当 |
| API-04 | 期限切れCookieでPOST | 401（参照も更新も）。期限の直前は利用可。テストは時計を進めて確認 |
| API-05 | Cookie認証でCSRFトークンなしの更新 | 拒否 |
| API-06 | 成功ログイン後の無効化 | 次回検証時アクセス拒否 |
| API-07 | 画像でないファイルを写真APIへ送信 | 4xxで拒否 |
| API-08 | 写真GETを権限外から試行 | 内容非公開 |
| API-09 | 写真保存途中にDB/FS障害 | 不整合を記録・再調整可能 |
| API-10 | 承認・差戻し同時実行 | 片方のみ成功 |
| API-11 | 開始取消（古いRevision／管理者／入力保存後） | 409 `stale_revision`／403／409 `invalid_transition`。正常時は監査`InspectionStartCancel`を記録 |
| API-12 | ログイン失敗（存在しない・パスワード違い・無効） | すべて同じ401と文言 |
| API-13 | 5回失敗でロック、正しいパスワードでも拒否 | 401。管理者のパスワード再設定で解除。失敗は監査に残る（理由 `locked_out`） |
| API-14 | 別セッション・ログイン前・不正なCSRFトークン | 400 `csrf_invalid`（ログイン自体もトークン必須） |
| API-15 | ログアウト | CSRF必須、以後401、監査にLogin/Logout |
| API-16 | パスワード再設定・ロール変更後の既存セッション | 次のSecurityStamp検証で401（テストは間隔0で確認） |
| API-17 | ログインの回数制限超過 | 429 `rate_limited`。ログイン以外は対象外 |
| API-18 | 認証Cookie・CSRF Cookie の属性 | HttpOnly、SameSite=Lax／Strict、永続化しない |
| API-19 | 形式エラー（必須欠落、長すぎるログインID、列挙型の数値指定） | 400 |
| API-20 | ログアウト前に写し取ったCookieを、ログアウト後に送る | 参照も更新も401 |
| API-21 | 同じ担当者の2端末で、片方だけログアウト | もう一方はログインしたまま |
| API-22 | SecurityStamp再確認でチケットが作り直される | セッションは続き、作り直し後もログアウトできる（テストは間隔0） |
| API-23 | ログアウトせずに期限切れになったセッションの記録 | 次回ログインで削除。ログアウトした分は即時に削除（テストは時計を進めて確認） |
| ADM-T1 | ダッシュボード：予定2件→開始→完了（異常1）→承認・差戻し | 当日内訳・進捗率・承認待ち・差戻し・異常件数・推移が各段階で一致 |
| ADM-T2 | 操作履歴：期間・操作者・並び順・ページ送り・入力チェック | 条件どおり、ページは重ならない、from>to・pageSize 101・page 0 は422 |
| ADM-T3 | 異常一覧・承認待ち一覧 | 完了した点検の異常が出る。承認待ちは完了の古い順 |

### 15.4 Frontend/E2E

**配置**：部品テストは対象ファイルの隣の `*.test.tsx`（Vitest＋Testing Library。1部品1ファイル：パスワード表示切替、ページ送り、状態表示、確認Dialog、点検項目の入力と異常表示、画面の振り分け）。E2Eは `frontend/e2e/`（Playwright、Chromium）で、テストごとに専用の設備・予定をAPIで作ってから次を画面で操作する：①担当者が開始（確認あり）→入力（基準外で異常表示）→完了→ログアウト確認、管理者が差戻し、担当者が理由を見て修正・再完了、管理者が承認 ②誤開始の取消 ③ログイン失敗の案内とパスワード表示切替。写真のアップロードとスマートフォン幅のE2Eは未実装。

**担当者画面**：業務の要になる画面を部品テストで確かめる（APIと画面遷移はモックに置き換え、共通の描画補助は `frontend/test-utils.tsx`）。点検入力（下書き保存の内容とRevision、数値不正で保存しない、未保存のまま完了すると先に保存してそのRevisionで完了、必須未入力の一覧、他の端末で更新されたときの警告と再読込、開始取消を出す条件、差戻しの理由表示と再開、未実施の開始確認、承認済みは閲覧のみ）、写真（追加・保存処理中の案内・失敗理由・削除確認・閲覧のみ）、ログアウト確認（本人の表示、未保存警告、通信失敗でもログイン画面へ）、未保存の移動確認（リンク、ブラウザを閉じる前の警告、フォームが消えたら解除）、今日の点検（状態ごとの操作、開始確認、差戻しは確認なし、失敗の表示、0件の案内）、ログイン（入力が揃うまで送信不可、失敗の案内、戻り先は自サイト内のみ、ログアウト完了の案内）。

**管理者画面**：判断の処理を純粋な関数に分けて単体テストし（点検票の項目の検証と送信内容 `templateRows.ts`、予定の設備と点検票の絞り込み `scheduleForm.ts`、サーバーの項目別エラーの取り出し）、画面は部品テストで確かめる。承認・差戻し（判断できる状態の条件、確認後に表示時のRevisionで送る、理由は前後の空白を除き500文字まで、理由の不備はダイアログ内、先に処理されていたら警告して再読込）、予定の登録・変更（稼働中の設備・有効な点検票・有効な担当者だけを選択肢にする、設備の種別に合う点検票への絞り込みと自動選択、当日以降、サーバーの検証・重複エラーの表示、稼働中でなくなった設備の表示）、点検票の編集（保存・公開を押せる条件、項目の追加・並べ替え・削除、下限＞上限などの検証、公開と同時の使用中切替、下書きの削除、公開済みの版の新版作成・使用中切替）。

- 管理者ログイン→設備/テンプレート確認→予定登録→担当者ログイン→開始→入力/写真→下書き→再開→完了→管理者承認。
- 完了後に差戻しと承認を両方実行できないこと、差戻しからの再開を別シナリオで試験。
- 開始の確認Dialog、誤開始の取消（予定画面で未実施に戻ること）、ログアウト確認（未保存警告・ログアウト完了の案内）、パスワード表示切替を確認。
- ブラウザ幅を変更したサイドバー/ドロワー、キーボードでの操作、フォームメッセージ、一覧0件・ページングを確認。
- 旧DesktopローカルDBにアクセスしないことを確認。

### 15.5 CIゲート

```text
Pull Request
  -> Backend restore/build
  -> Backend unit tests
  -> PostgreSQL integration tests
  -> EF migration consistency check
  -> Frontend install/lint/typecheck/tests
  -> (必要なら) E2E smoke
  -> Security/dependency checks
```

認可・制約・Migration・写真の重要経路を必須ゲートとし、すべてCIで実行する。

**網羅率**：Backend は coverlet（単体＋統合）を ReportGenerator でまとめ、Frontend は Vitest（v8）で測る。どちらも CI のジョブ概要（Summary）に表を出し、HTML のレポートを Artifacts に保存する。基準値による失敗はまだ設けない（現状を把握してから決める）。E2E の実行分は網羅率に含めない。

**実装**：`.github/workflows/ci.yml`。Backend（Release build、単体、統合〔Testcontainers〕、`has-pending-model-changes`）、Frontend（lint、`next typegen`＋`tsc`、Vitest、build）、依存パッケージの脆弱性（NuGet・npm本番依存、High/Critical で失敗）を並列実行。BackendとFrontendが通ったあとにE2E（PostgreSQLのサービスコンテナにMigration・デモデータを入れ、APIとフロントを起動してPlaywright）を実行する。本番イメージのビルド確認は未実装。

## 16. 旧Desktop版との対応表

| 原典ソース／概念 | Web版の移行先・方針 |
|---|---|
| `Domain/Sites/FactorySite.cs` | Domain.FactorySiteを継承・検証 |
| `Domain/Locations/Location.cs` | Domain.Locationを継承 |
| `Domain/Equipments/Equipment.cs` | Domain.Equipmentと状態遷移を継承 |
| `Domain/Operators/Operator.cs` | Auth属性をIdentityへ分離しOperatorを業務モデルに整理 |
| `Domain/InspectionTemplates/*` | Domain.Template＋TemplateCode/版固定を追加 |
| `Domain/Inspections/InspectionSchedule.cs` | Application.Schedule＋PostgreSQL部分UNIQUE |
| `Domain/Inspections/Inspection.cs` | Domain.Inspection＋Revisionを追加 |
| `Domain/Inspections/InspectionResult.cs` | Result＋基準値スナップショット追加 |
| `Domain/Inspections/InspectionPhoto.cs` | StorageKey＋状態管理へ変更 |
| `Domain/AuditLogs/AuditLog.cs` | AuditをWebの主要操作へ拡張 |
| `Data/InspectionDbContext.cs` | Infrastructure.PersistenceのNpgsql版DbContext |
| `Data/InspectionRepository.cs` | Application.UseCasesへ分割、EF実装はInfrastructureへ |
| `Data/InspectionPhotoStorage.cs` | IPhotoStore＋LocalPhotoStore＋Reconcile Worker |
| `Services/Authentication/AuthenticationService.cs` | IdentityService（Cookie / Identity） |
| `Services/Authentication/CurrentUserSession.cs` | Auth Claims＋CurrentUser実装 |
| `Services/Backup/DatabaseBackupService.cs` | pg_dump＋写真バックアップの運用スクリプトへ |
| `ViewModels/*` | Next.jsページ、features、hooks、フォームコンポーネントに再設計 |
| `Views/*` | Avalonia XAMLを直接流用しない。Web画面として新規製造 |
| `FacilityInspection.Tests/*` | Domainルールを選別移植、PostgreSQL/API/E2Eを追加 |

旧Desktop版の画面・ViewModelは流用していない。同じAPIを使う新しいデスクトップクライアントのクラスと Web版（`frontend/`）との対応は、[デスクトップクライアント設計書](FacilityInspection_デスクトップクライアント設計書.md) 7.3 を参照。

**原典の既知レビュー項目の反映**：未実施判定で`NotStarted`を拾う、結果辞書の重複Addを避ける、監査対象を拡張、Repository生成をDIに統一する。

## 17. 要件トレーサビリティ

| 要件ID | 設計セクション | 主なテスト |
|---|---|---|
| WEB-COM-001/002 | 5, 7, 10 | API-01～06 |
| WEB-COM-003～007 | 7, 8, 11, 13 | Frontend/E2E, DB-06 |
| WEB-MEM-001～003 | 6.7, 7, 11 | DB-10, E2E |
| WEB-MEM-004 | 6.3, 8 | D-01/02, DB-04 |
| WEB-MEM-005～007 | 6.4/6.5, 11 | D-04～10 |
| WEB-MEM-008 | 9, 11 | API-07～09 |
| WEB-MEM-009～011 | 6.4/6.5, 8 | D-07/08, DB-06/07 |
| WEB-MEM-012 | 6.3.1, 7, 11.2 | D-11/12, API-11 |
| WEB-ADM-001～006 | 6.7, 7, 11 | DB-10, E2E |
| WEB-ADM-007/008 | 6.6, 7 | D-01～03, API-10 |
| WEB-ADM-009～012 | 4, 6.1/6.8/6.9, 7 | DB-02/03/09 |
| WEB-ADM-013 | 12 | DB-08 |
| WEB-ADM-014（廃止） | 14.4（運用で確認） | Backup Drill |

## 18. 決定事項と保留事項

| ID | 内容 | 状態 | 結論・決定方法 |
|---|---|---|---|
| DEC-01 | Next.jsの配信先とホスト名 | 決定 | 画面はVercel（`facility-inspection-web.vercel.app`）、APIは `facility-api.oybusin.com`。rewritesで同一オリジンとして中継 |
| DEC-02 | 写真1枚の最大バイト数・ピクセル数 | 決定 | 10MB、4,000万画素、縦横12,000px、1項目10枚まで（設定 `Storage:*` で変更可） |
| DEC-03 | バックアップ頻度・保持世代・RPO/RTO | 保留 | VPS容量・復元試験の結果に合わせて決定 |
| DEC-04 | 旧データを移行するかデモ用新規DBとするか | 保留 | 既存SQLiteの実データの有無で決定（現在の公開環境はデモ用の新規DB） |
| DEC-05 | 旧TemplateCodeの生成規則 | 保留 | 旧データを移行する場合に決定（現在は管理者が点検票作成時に入力） |
| DEC-06 | ユーザー登録フロー | 決定 | 管理者が発行する（担当者画面で作成・パスワード再設定） |
| DEC-07 | 写真メタの削除後保持期間 | 保留 | 運用上の監査・保存ポリシーを確定 |
| DEC-08 | ControllersかFeature Endpointsか | 決定 | Controllersで統一 |
| DEC-09 | 集計専用`/dashboard` API | 決定 | `GET /dashboard` に当日・期限超過・承認待ち・差戻し中・異常・推移・先頭5件をまとめる |

**本書で明示的に変更した部分**：Identityへの認証分離、テンプレート系列コードと版管理、点検Resultの空値生成＋閾値スナップショット、写真の独立APIと状態管理、PostgreSQL部分UNIQUE、Revision競合、VPSバックアップ運用。

## 19. 変更履歴・参考

| 版 | 日付 | 更新 |
|---|---|---|
| 0.1 | 2026-11-21 | Desktop版3文書を参照し、Web版のDB/API/クラス/認証/写真/運用/試験の詳細案を作成 |
| 0.2 | 2026-11-24 | 開始取消（3.2・3.3・6.3.1・7.2・8.1・11・12・15・17）、ログアウト確認とパスワード表示切替（11.1・11.2・15.4）、バックアップ状態画面の廃止（7.2・17）、ローカルDB接続先とSQLログ（5.2） |
| 0.3 | 2026-11-26 | デモデータ投入（2章の配置、14.3設定項目、14.6新設、15.2 DB-11）、CIの実装状況（15.5） |
| 0.4 | 2026-11-27 | テストの拡充：境界値（D-13～15）、認証・セッション・CSRF・レート制限（API-12～19）、管理者API（ADM-T1～3）、部品テストとE2Eの実装（15.4）、CIのE2Eジョブ（15.5） |
| 0.5 | 2026-11-30 | リリース前の必須テスト（DB-04/05/07/08、API-04）の実装、網羅率の測定（15.5） |
| 0.6 | 2026-11-30 | 画面の部品テストの拡充：点検入力・写真・ログアウト確認・未保存の移動確認・今日の点検・ログイン（15.4） |
| 0.7 | 2026-11-30 | 管理者画面の単体・部品テスト：承認・差戻し、予定の登録・変更、点検票の編集（15.4） |
| 0.8 | 2026-12-01 | ログアウト時のサーバー側セッション失効（7章 auth/logout・10.1・12章）、試験 API-20～23（15.3） |
| 0.9 | 2026-12-07 | VPS専用DB・公開API・認証情報運用・一括登録のSQL/権限/試験結果を反映（4.1・5.2・7・10・12・14・18） |
| 0.10 | 2026-12-08 | 公開向けに整理：フロントのVercel配信（10.2）、決定事項の整理（18章）、作業記録を手順書へ移し本文から版の注記を除去（14.2・14.7・15.4・15.5） |
| 0.11 | 2026-12-18 | デスクトップクライアント設計書への参照を追加（関連文書・1章・16章）。本書のAPI・DBの変更はなし |

- Desktop版（`facility-inspection-app`）の要件定義書・基本設計書・詳細設計書（文書版1.0、2026-08-21）。
- PostgreSQL Versioning Policy: <https://www.postgresql.org/support/versioning/>
- Npgsql EF Core: <https://www.npgsql.org/efcore/>
- ASP.NET Core Antiforgery: <https://learn.microsoft.com/en-us/aspnet/core/security/anti-request-forgery?view=aspnetcore-10.0>
- ASP.NET Core API Cookie Response: <https://learn.microsoft.com/en-us/aspnet/core/security/authentication/api-endpoint-auth?view=aspnetcore-10.0>
