# Facility Inspection Web 基本設計書

| 項目 | 内容 |
|---|---|
| 文書ID | FIW-BASIC |
| 文書版 | 0.4（VPS稼働・保守一括登録を反映） |
| 作成日 | 2026-11-21 |
| 更新日 | 2026-12-07 |
| 対象 | 独立したFacility Inspection Webリポジトリ |
| 上位文書 | `FacilityInspection_要件定義書.md` |
| 下位文書 | `FacilityInspection_詳細設計書.md` |
| 原典 | Desktop版基本設計書 v1.0（2026-08-21）等、添付3文書 |

> 本書は実装対象のWeb仕様を定義する。「既存Desktopの実装済み」と「Web新規実装予定」は区別し、本文の技術構成は**Web版の採用設計案**とする。旧ソースの存在やWeb版の動作確認を保証するものではない。

## 1. 基本方針・設計原則

- **全面移行**：Avaloniaクライアント・ローカルSQLite依存を新Webリポジトリに持ち込まない。
- **業務モデル継承**：工場、場所、設備、点検予定、結果、承認の概念と2ロールを維持する。
- **API中心**：Next.jsは表示・入力を担い、業務ルールと認可は.NET APIで実行する。
- **モジュラーモノリス**：小規模VPSで過剰分散を避け、内部を責務・機能別に分離する。
- **PostgreSQL集中管理**：トランザクション・一意制約・外部キー・同時更新制御をDBにも実装する。
- **監査・復元可能性**：点検の状態変更を追跡可能とし、DBと写真を一体として復旧可能にする。
- **公開可能な独立作品**：README/設計/CI/API/運用手順が新リポジトリ内で完結する。

## 2. システム構成

### 2.1 構成図

```mermaid
flowchart TB
    U[Inspector / MaintenanceManager] --> FE[Next.js 16 / TypeScript]
    FE -->|HTTPS API rewrite| NX[Nginx Reverse Proxy]
    NX -->|/api/v1/*| API[ASP.NET Core Web API / .NET 10]
    A5[A5M2 / Maintenance] -->|SSH tunnel| DB
    API --> APP[Application Use Cases]
    APP --> DOMAIN[Domain Rules]
    APP --> INF[Infrastructure Adapters]
    INF --> DB[(PostgreSQL 16 / facility_inspection_db)]
    INF --> PS[(Private Photo Storage)]
    API --> LOG[Structured Logging]
    OPS[Deployment / Backup Jobs] --> DB
    OPS --> PS
```

NginxがTLSを終端し、APIを <https://facility-api.oybusin.com> で公開する。2026-12-07時点ではローカルNext.jsのrewritesでAPIを中継し、ブラウザから同一オリジンとして使用する構成を動作確認済み。フロントの公開先は未確定。公開時にはHTTPS・Cookie/CORS/CSRF・写真容量と配信経路を再評価する。

### 2.2 スタック

| 領域 | 採用 |
|---|---|
| フロント | Next.js 16, React, TypeScript、Server/Client Componentsは用途別に使い分け |
| バック | C# / .NET 10、ASP.NET Core ControllersまたはFeature Endpoints（初期はControllersを統一採用） |
| API契約 | REST、OpenAPI、ProblemDetails |
| ビジネスロジック | Domain＋Application、フレームワーク依存を限定 |
| 永続化 | EF Core 10、`Npgsql.EntityFrameworkCore.PostgreSQL` 10系 |
| DB | PostgreSQL 16 Alpine（Facility専用コンテナ、専用DB/権限） |
| 認証 | ASP.NET Core Identity、Cookie、ポリシー認可 |
| 写真 | 非公開ボリューム、DBメタデータと分離 |
| インフラ | Ubuntu 24.04 LTS / Docker Compose / Nginx / TLS |
| テスト/CI | xUnit、PostgreSQL統合テスト、Frontendテスト、GitHub Actions |

外部パッケージの具体的なパッチ番号は実装開始時に互換性とセキュリティを確認して固定する。

### 2.3 レイヤー責務

| レイヤー | 責務 | 依存方針 |
|---|---|---|
| Domain | Entity、値オブジェクト、状態遷移、異常判定 | 他レイヤーに依存しない |
| Application | ユースケース、入力DTO、ReadModel、認可対象の識別、抽象インターフェース、トランザクション境界 | Domainへ依存 |
| Infrastructure | EF Core、Identity、ファイル保存、時刻、監査書込、バックアップ状態取得 | Domain/Applicationの抽象に依存 |
| Api | Controller、HTTPバリデーション、認証/認可、ProblemDetails、DI | ApplicationとInfrastructure登録に依存 |
| Frontend | 画面、入力状態、APIクライアント、ルート保護の表示制御 | OpenAPIの契約に依存 |

## 3. システム境界とリポジトリ

```text
facility-inspection-web/
├── README.md
├── .github/workflows/
├── backend/
│   ├── FacilityInspection.slnx
│   ├── Directory.Packages.props
│   ├── src/
│   │   ├── FacilityInspection.Domain/
│   │   ├── FacilityInspection.Application/
│   │   ├── FacilityInspection.Infrastructure/
│   │   └── FacilityInspection.Api/
│   └── tests/
│       ├── FacilityInspection.UnitTests/
│       └── FacilityInspection.IntegrationTests/
├── frontend/
│   ├── app/
│   ├── components/
│   ├── features/
│   ├── lib/api/
│   └── tests/
├── deploy/
│   ├── compose.yaml
│   ├── nginx/
│   ├── scripts/
│   └── env.example
└── docs/
    ├── design/
    │   ├── FacilityInspection_要件定義書.md
    │   ├── FacilityInspection_基本設計書.md
    │   └── FacilityInspection_詳細設計書.md
    ├── images/
    └── operations/
```

旧DesktopリポジトリへのGit submoduleや実行時依存は置かない。既存仕様と実装の差分は、必要に応じて移行対応表で管理する。

## 4. 画面設計

### 4.1 画面一覧

| ID | 画面 | Webルート案 | ロール | 継承元 |
|---|---|---|---|---|
| COM-001 | ログイン | `/login` | 共通 | Desktop LoginView |
| COM-002 | ログアウト確認 | 共通Dialog（ログイン者・未保存警告を表示） | 共通 | 各Shell |
| MEM-101 | 点検担当ダッシュボード/予定カレンダー | `/member` | Inspector | MemberDashboardView |
| MEM-102 | 担当点検一覧 | `/member/inspections` | Inspector | MemberInspectionListView |
| MEM-103 | 点検入力 | `/member/inspections/[id]` | Inspector | InspectionEntryView |
| ADM-201 | 管理者ダッシュボード | `/admin` | Manager | AdminDashboardView |
| ADM-202 | 点検実施状況 | `/admin/inspections` | Manager | InspectionStatusView |
| ADM-203 | 点検実施詳細 | `/admin/inspections/[id]` | Manager | InspectionDetailView |
| ADM-204 | 異常一覧 | `/admin/abnormal` | Manager | AbnormalListView |
| ADM-205 | 未実施一覧 | `/admin/not-started` | Manager | NotStartedListView |
| ADM-206 | 承認待ち一覧 | `/admin/approvals` | Manager | ApprovalPendingListView |
| ADM-207 | 承認・差戻し詳細 | `/admin/approvals/[id]` | Manager | ApprovalPendingDetailView |
| ADM-208 | 設備台帳 | `/admin/equipments` | Manager | EquipmentManagementView |
| ADM-209 | テンプレート管理 | `/admin/templates` | Manager | InspectionTemplateManagementView |
| ADM-210 | 予定管理カレンダー | `/admin/schedules` | Manager | ScheduleCalendarView |
| ADM-211 | 担当者管理 | `/admin/operators` | Manager | OperatorManagementView |
| ADM-212 | 操作履歴 | `/admin/audit-logs` | Manager | AuditLogView |
| ~~ADM-213~~ | ~~バックアップ状態~~（v0.2で廃止） | — | — | 管理画面に設けない（9.3） |

### 4.2 画面遷移

```mermaid
flowchart TD
    L[ログイン] --> M{ロール}
    M -->|Inspector| A[担当者Shell]
    M -->|MaintenanceManager| B[管理者Shell]
    A --> A1[予定カレンダー]
    A --> A2[担当点検一覧]
    A1 --> A3[点検入力]
    A2 --> A3
    B --> B1[ダッシュボード]
    B --> B2[実施状況 / 未実施 / 異常]
    B --> B3[承認待ち]
    B --> B4[設備 / テンプレート / 予定 / 担当者 / 監査]
    B2 --> B5[点検詳細]
    B3 --> B6[承認・差戻し]
```

### 4.3 共通UI

- PCはサイドバー＋ヘッダー、モバイルはドロワー形式にする。
- 主要一覧はサーバーサイドページング。旧版の「5件/ページ」「操作履歴10件/ページ」は初期既定値として継承し、変更可能な設計とする。
- 読込中・データなし・エラー・保存中・競合時の状態表示を統一する。
- 保存前の入力チェックはUIにも実装するが、認可・業務バリデーションの正はサーバーとする。
- 重要操作（点検開始、開始取消、完了、承認、差戻し、取消、ログアウト）は確認Dialogを表示。ブラウザ標準の`confirm`は使わず、アプリ共通Dialog（対象・影響の説明、処理中表示、二重実行防止）とする。
- ログアウト確認Dialogはログイン者（表示名・ログインID・ロール）を示し、未保存の入力があれば警告して「保存せずにログアウト」とする。ログアウト後はログイン画面で完了を案内する。セッション切れの場合は戻り先付きでログイン画面へ戻す。
- パスワード入力欄は伏せ字を既定とし、表示／非表示の切替ボタン（44px以上、状態を文言とaria-pressedで示す）を置く。
- ブラウザのタブ終了時はネイティブDialog文言を自由に指定できないため、`beforeunload`は補助手段とし、画面内遷移には独自警告を用意する。

## 5. 認証・セッション・認可

### 5.1 認証フロー

```mermaid
sequenceDiagram
    actor User
    participant Browser as Browser / Next.js
    participant API as ASP.NET Core API
    participant ID as Identity
    participant DB as PostgreSQL
    User->>Browser: Login ID / Password
    Browser->>API: POST /api/v1/auth/login
    API->>ID: PasswordSignInAsync
    ID->>DB: ユーザー・ロール・Active状態確認
    DB-->>ID: User / Operator
    ID-->>API: 認証結果
    API-->>Browser: Secure HttpOnly Cookie
    Browser->>API: GET /api/v1/auth/me
    API-->>Browser: OperatorId, Role, DisplayName
    Browser-->>User: ロール別トップ表示
```

- Identityユーザーは認証主体。Operatorは点検業務上の担当者を表す。双方を`Operator.AuthUserId`の1対1で関連付ける。
- **認可で使用するロールの正本はIdentity Roles** とし、Operatorにロールを二重保存しない。変更操作は管理ユースケースが一元的に処理する。
- APIは未認証401、ロール不足403、対象外の担当点検は情報開示抑止のため404を基本とする。
- セッションCookie：`Secure`、`HttpOnly`、`SameSite=Lax`または必要に応じてStrict。CSRF対策として状態変更リクエストに検証トークンを要求する。
- Login・Logout・セッション失効、アカウント無効化、ロール変更が複数端末に反映されるようSecurityStampやValidationIntervalを設計する。
- パスワード再設定、ロックアウト、Cookie寿命などは実装時に設定値を文書化する。

VPSデモ環境の見学用アカウントは `admin`／`XAdminAdmin1234!`（MaintenanceManager）。見学者用に公開している値で、ローカルの初期値（`Admin1234!`）とは異なる。2026-12-04に再設定・ロックアウト解除済み。点検担当は `inspector1`～`inspector3`、`inspector9` は無効（ログイン不可）。誰でも管理者として操作できるため、VPSには架空のデモデータだけを置き、データの改変・パスワード変更・ロックアウト（5回失敗で15分）が起きたら初期状態へ戻す。

### 5.2 認可ポリシー

| ポリシー | 対象 |
|---|---|
| `InspectorOnly` | 担当者向け機能 |
| `MaintenanceManagerOnly` | 全件参照、管理・承認機能 |
| `AssignedInspection` | 点検開始/保存/完了の際、予定担当者の一致・状態を確認 |
| `PhotoReadPermission` | 写真が紐付く点検を閲覧可能か確認 |

## 6. 業務処理方式

### 6.1 点検予定・開始

1. 管理者が予定日、工場/場所/設備、テンプレート、担当者、備考を指定する。
2. APIが担当者有効性、設備稼働状態、テンプレート適合性、日付を検証する。
3. DBの部分UNIQUE制約で同一設備同一日の有効予定重複を禁止する。
4. `InspectionSchedule`および`Inspection(NotStarted)`を同一トランザクションで作成する。
5. 担当者の開始操作時に担当者・状態を再検証し`InProgress`へ移行する。未実施からの開始は画面で確認Dialogを表示する。
6. 誤って開始した場合、割当本人は初回開始で何も保存していない（値・コメント・写真なし）点検に限り開始を取り消せる。`NotStarted`へ戻し、実施者・開始日時・空の結果スナップショットを外す（v0.2追加）。差戻し後の再開は対象外。

### 6.2 下書き保存・完了

```mermaid
sequenceDiagram
    actor Inspector
    participant FE as Next.js
    participant API as Web API
    participant APP as Inspection Use Case
    participant DB as PostgreSQL
    Inspector->>FE: 入力・写真選択
    FE->>API: PUT /inspections/{id}/draft + Revision
    API->>APP: 所有権、入力形式、Revision検証
    APP->>DB: 結果・写真参照・Revisionを保存
    DB-->>API: 新Revision
    API-->>FE: DraftSaved + Revision
    Inspector->>FE: 完了
    FE->>API: POST /inspections/{id}/complete + Revision
    API->>APP: 必須入力・状態・テンプレート検証
    APP->>DB: Results + Completed + AuditLog をコミット
    API-->>FE: Completed + Revision
```

- テンプレートは使用開始後に変更不可とする。項目表示情報に加え判定基準も結果側にスナップショットとして保持する。
- 入力結果を更新する際、`(InspectionId, InspectionTemplateItemId)`の一意制約を維持し、重複送信は書込前に拒否する。
- 下書きは必須項目が未入力でも許容。完了時は全有効項目の一致と必須入力を再検証。
- 異常判定はサーバー側で再計算し、クライアントの`IsAbnormal`を信頼しない。
- 更新処理は`Revision`を照合し、競合時409を返す。更新後のRevisionをAPIレスポンスで返す。

### 6.3 承認・差戻し

| 処理 | 条件 | 成功時の処理 |
|---|---|---|
| Approve | ManagerかつCompleted | Approved、ReviewedAtUtc、監査ログ |
| Return | ManagerかつCompleted、理由1～500字 | Returned、ReturnReason、ReviewedAtUtc、監査ログ |
| Resume | 割当InspectorかつReturned | InProgress、下書き復元 |

### 6.4 未実施と異常の集計

- 未実施：予定は未取消、実績なし**または**`Inspection.Status=NotStarted`。Desktop詳細設計の整合性レビュー（旧バグ候補）を設計段階で修正。
- 承認待ち：`Status=Completed`。
- 異常：`InspectionResult.IsAbnormal=true`の結果単位。取消済み予定の扱いは集計定義で明示し、既定では除外。
- 数値はDB内で`numeric`、C#は`decimal`を基本とし、表示に関する単位はテンプレートのスナップショットを使う。

## 7. 論理データ設計

### 7.1 ER概要

```mermaid
erDiagram
    FACTORY_SITE ||--o{ LOCATION : contains
    LOCATION ||--o{ EQUIPMENT : contains
    EQUIPMENT ||--o{ INSPECTION_SCHEDULE : targets
    INSPECTION_TEMPLATE ||--o{ INSPECTION_TEMPLATE_ITEM : defines
    INSPECTION_TEMPLATE ||--o{ INSPECTION_SCHEDULE : used_by
    OPERATOR ||--o{ INSPECTION_SCHEDULE : assigned
    INSPECTION_SCHEDULE ||--o| INSPECTION : has
    OPERATOR ||--o{ INSPECTION : performed_by
    INSPECTION ||--o{ INSPECTION_RESULT : contains
    INSPECTION ||--o{ INSPECTION_PHOTO : has
    INSPECTION_RESULT ||--o{ INSPECTION_PHOTO : may_attach
    INSPECTION_TEMPLATE_ITEM ||--o{ INSPECTION_RESULT : referenced_by
    OPERATOR ||--o{ AUDIT_LOG : authored
    AUTH_USER ||--o| OPERATOR : corresponds_to
```

`AUTH_USER`はASP.NET Core Identityの`AspNetUsers`に相当。既存の11業務テーブルを基本とし、Identity関連テーブルを追加する。

### 7.2 主要制約

| エンティティ | 制約 |
|---|---|
| FactorySite | Codeを正規化しUNIQUE |
| Location | `(FactorySiteId, Code)`がUNIQUE |
| Equipment | EquipmentCodeがUNIQUE、LocationへのFK |
| InspectionTemplate | Web版では`(TemplateCode, Version)`をUNIQUE。既存 `(EquipmentType, Version)`から変更し、同種別の複数点検票に対応 |
| InspectionTemplateItem | `(InspectionTemplateId, DisplayOrder)`がUNIQUE |
| InspectionSchedule | `(EquipmentId, ScheduledDate)`を`IsCancelled=false`の部分UNIQUEとする |
| Inspection | `InspectionScheduleId`がUNIQUE、`Revision bigint`を持つ |
| InspectionResult | `(InspectionId, InspectionTemplateItemId)`がUNIQUE |
| InspectionPhoto | `StorageKey`がUNIQUE、所属Inspectionとの整合検証 |
| Operator | `AuthUserId`がUNIQUE（認証主体との1対1） |

### 7.3 PostgreSQL保存型方針

| C# | PostgreSQL | 用途 |
|---|---|---|
| `Guid` | `uuid` | 主・外部キー |
| `DateOnly` | `date` | 点検予定・設置日 |
| `DateTimeOffset`（UTC） | `timestamp with time zone` | 登録・更新・承認・監査日時 |
| `decimal` | `numeric(18,4)`を既定候補 | 数値・閾値 |
| `bool` | `boolean` | 有効、取消、異常 |
| `long` | `bigint` | 更新Revision |
| `string` | `varchar(n)` / `text` | コード、名前、コメント |
| 列挙型 | `varchar(n)`または`smallint` | 利用箇所で明記し全Entityで統一 |

既存のテンプレート下限・上限`double?`はWeb版では`decimal?`に統一し、精度を明示する。日時は必ずUTCでDBへ渡し、業務日の判定はJSTで行う。

### 7.4 削除方針

設備・工場・場所・担当者・利用済みテンプレートは無効化／論理削除を基本とする。点検予定は取消フラグ。実績とAuditLogは原則物理削除しない。写真のみ運用ルールに基づく削除・退避を行う。実績を参照するFKは誤削除を防ぐRestrictを原則とし、安易にCascadeしない。

## 8. 写真保存方式

### 8.1 ストレージ境界

```text
/srv/facility-inspection/
├── photos/
│   ├── staging/
│   ├── active/
│   └── trash/
└── backups/  # サーバー内一時置場。別ホスト/外部へ転送すること
```

- 画像は直接URLで静的公開せず`GET /api/v1/photos/{id}/content`で認可を通す。
- 画像拡張子は許可リストを採用し、内容判定・サイズ制限・ピクセル数上限等を設定する。
- DBには`StorageKey`、MIME、サイズ、撮影・保存日時、状態、参照先を保存。クライアントからストレージパスを直接指定させない。
- 保存は「ステージング → 検証 → DBメタ登録 → activeへ確定」の回復可能なステートマシンで処理する。ファイル操作とDBは分散トランザクションではないため、失敗時は定期調整ジョブで修復する。
- 未参照stagingを1時間経過後に整理し、trashは30日後に破棄する。ユーザー削除の反映と物理削除は分離する。

## 9. VPS・Docker運用

### 9.1 ネットワーク

- 既存Nginxの80/443番を継続使用。Facilityのホストは `facility-api.oybusin.com`、HTTPSでAPIへプロキシ。フロントはVPSに未配置。
- 既存Invoice・FAQサービスは現状維持。Facility専用のDocker Composeプロジェクトを設ける。
- ConoHa 4GB・4 vCPU、Facility専用PostgreSQL 16。APIは内部DockerネットワークでDB:5432へ接続。VPS loopback 5433のみを保守用にbindし、インターネットへ公開しない。A5M2はSSHトンネル（Windowsローカル15433）を利用する。
- `facility_inspection_db` と専用DBユーザーを作り、Invoice DBへの権限を付与しない。
- API/DB/画像ストレージのボリュームと環境変数は明確に分離する。

### 9.2 起動・デプロイ

1. GitHub Actionsでrestore / lint / build / test / migration整合性確認。
2. デプロイ前に現行DBと写真のバックアップ取得・整合確認。
3. スキーマ差分をレビューし、EF Core Migration Bundleまたは確認済みSQLを**別工程で**実行。
4. APIを新イメージへ更新し、`/health/live`・`/health/ready`確認。フロントは接続先APIを設定して起動確認。
5. エラーがあればアプリイメージを巻き戻す。DB変更は下位互換性を意識し、危険なダウングレードを自動実行しない。

本番API起動時の`Database.Migrate()`自動適用は採用しない。デモSeedも通常起動時に自動上書きしない。

### 9.3 バックアップ・復元

- DBは`pg_dump`、DBロールは別途取得、写真はDBのReady写真と照合し、認証キー（Data Protection）も永続Volumeから取得する。メンテナンス時間帯にAPIとA5M2等の書き込みを停止し、整合性を確保する。2026-12-07の登録前バックアップとVPS外へのコピー・SHA-256照合済み。
- DBバックアップと写真の整合点を記録し、外部保管・暗号化・世代管理を行う。
- 復元は保守作業で実行。Web管理画面から本番DBを直接復元するボタンは設けない。
- バックアップ状態（成否・最終成功日時）も管理画面には表示しない（v0.2でADM-213を廃止）。サーバー管理者がバックアップ記録（manifest）と運用監視で確認する。API `/operations/backups` は監視・保守用に残す。
- RPO/RTO、バックアップ頻度、世代数はVPS容量と運用要件を測定した後に決定する。
- 定期的に独立環境へ復元し、DB件数、写真参照、承認履歴、ログイン動作を確認する。

### 9.4 運用監視

- `/health/live`：プロセス生存。DB接続など外部依存を含めない。
- `/health/ready`：APIが処理可能か（DB接続等）。認証なしで詳細な秘密情報を返さない。
- ログはJSON形式、CorrelationId、リクエスト識別子を含む。パスワード、Cookie、写真バイナリは出力しない。
- DB容量、写真容量、空きディスク、コンテナ再起動、証明書期限の監視を行う。

### 9.5 デモデータ（v0.3追加）

- 投入は明示実行のコマンド（`--seed-demo`）だけで行い、通常起動では実行しない。設定`DemoSeed:Enabled`がfalseの環境（本番）では実行できない。
- 架空の工場2・設置場所5・設備11台（整備中・停止・廃止を含む）、設備種別ごとの点検票、担当者（保全管理者1、点検担当3、無効1）を作る。
- 点検は今日を中心に過去4週間の実績と今後2週間の予定を作り、承認済み・承認待ち・差戻し中・期限切れの未実施・入力途中・取消済み、異常と写真、操作履歴が画面で確認できるようにする。
- 状態遷移はドメインのメソッドを通して作り、実運用と同じ規則に従わせる。写真は通常のアップロードと同じ手順で写真ストレージへ保存する。
- 既存データがある場合はユーザー以外を追加しない（重複させない）。入れ直しはローカルのDB・写真を削除して行う。
- 詳細は詳細設計書14.6。

### 9.6 A5M2による期間一括登録（v0.4）

A5:SQL Mk-2（A5M2）はSSHトンネル経由で `facility_maintenance` を使用する。点検予定の期間一括追加は `public.bulk_create_inspection_schedules(date,date,boolean,integer)` を呼び出し、予定・未着手実績・監査ログを同一トランザクションで作成する。取消済みを含む既存設備・日付は再登録しない。状態遷移、写真登録はAPI経由とする。

DB保守用途は架空のデモデータの追加を対象にする。アプリの認可を代替する一般利用者向け経路ではない。登録ファンクションは専用NOLOGINロールの権限で動作し、認証・監査テーブルを保守ユーザーへ直接公開しない。既存の点検予定直接INSERT権限は見直し予定（未実施）。

2026-12-07：VPS APIを接続先としたフロントエンド動作確認済み。点検予定352件・未着手実績352件・監査ログ352件を一括登録し、予定/実績496件・未紐付け0件、監査352件（全成功）を確認。 月別件数は2026-12:48、2027-01:100、02:96、03:108。登録前ROLLBACKテスト・重複防止も合格。具体的なSQL・権限・手順は詳細設計書14.7およびVPS手順書。

## 10. テスト戦略

| レベル | 対象 | 例 |
|---|---|---|
| Domain Unit | 状態遷移・異常判定 | 不正遷移の拒否、数値境界値 |
| Application Unit | ユースケース・認可 | 担当者チェック、必須検証、Auditの呼出 |
| PostgreSQL Integration | EF Core・DB制約 | 部分UNIQUE、FK、同時更新、トランザクション |
| API Integration | 認証・エラー・一連の点検 | 401/403/409/422、承認フロー |
| Frontend | フォーム・ルーティング・表示 | 入力エラー、画面状態、メニュー |
| E2E | 主要ユーザージャーニー | 予定登録から承認まで |
| Backup Drill | 復元の実効性 | DB/写真を復元して点検履歴と画像照合 |

CIでは外部サービス秘密情報なしでも単体・結合テストを実行できるよう、テスト用PostgreSQLを一時起動する。

## 11. 現行からの変更点・整合性リスク

| 項目 | Desktop詳細設計での状況 | Web版への反映 |
|---|---|---|
| 未実施一覧 | 新規予定でNotStarted実績を作る一方、実績nullのみ抽出する箇所がレビュー対象 | 状態`NotStarted`または実績なしを抽出 |
| 結果登録 | 辞書への重複Addがレビュー対象 | 重複入力検証＋DB UNIQUE＋Upsertロジックをテスト |
| 監査 | 定義されたActionと記録処理に差 | CRUD・点検開始・下書き・承認等へ明示拡張 |
| Repository生成 | 一部画面で内部生成 | 全依存をDI登録しDbContextスコープ統一 |
| 写真清掃 | 起動時のファイル清掃 | 定期ジョブ化・状態管理・再試行 |
| DB復元 | SQLiteファイル交換 | 管理者作業によるDB＋写真の復元 |
| テンプレート | 編集可能で既存結果は一部スナップショット | 使用済み版の不変化＋閾値を含むスナップショット |

## 12. 受入・リリースゲート

- 必須要件`AC-01`～`AC-15`を満たす。
- API認証・認可が全エンドポイントで検証されている。
- 現行Desktop版由来の業務テスト（予定重複・点検完了・差戻し等）がWeb版で再構築されている。
- PostgreSQL上でMigrationを適用し、テストと復元訓練を実施している。
- VPS公開とHTTPS動作、起動・停止・バックアップ・障害復旧手順をREADME/docsに記載。
- 画像・デモアカウント・スクリーンショットに個人情報や実顧客データがない。デモ用サンプル写真に写り込んだメーカー名・ロゴは、公開前に扱いを確認する。
- 新リポジトリの独立性を確認した上で、ユーザー自身がGitHub Profileのピン対象を変更できる状態にする。

## 13. 未確定事項と変更履歴

| 種別 | 項目 | 方針 |
|---|---|---|
| 確認済 | VPSのCPU、メモリ、容量 | 4GB・4 vCPUへ増強、Invoice/FAQと3アプリ稼働確認 |
| 要確認 | フロント配置 | APIドメインは確定、ローカルNext.jsで動作確認済み。公開先は未決定 |
| 要確認 | 本番利用人数・写真上限 | 負荷・保存容量から閾値設定 |
| 要確認 | 旧SQLiteデータ移行 | 実データの持込有無を決定 |
| 設計変更 | TemplateCode | 同種別複数テンプレートの管理を可能とするため追加 |
| 設計変更（v0.2） | 開始取消 | 誤操作の救済として`InProgress`→`NotStarted`を条件付きで追加 |
| 設計変更（v0.2） | ADM-213 | バックアップ状態画面を廃止し、サーバー管理者の運用へ移す |
| 設計変更（v0.3） | デモデータ | 画面確認用の量・状態・写真を含むデモデータを定義（9.5） |

| 版 | 日付 | 更新内容 |
|---|---|---|
| 0.1 | 2026-11-21 | 新規Web版として構成、画面、業務方式、DB、VPS方針を設計 |
| 0.2 | 2026-11-24 | 開始確認・開始取消（6.1）、確認Dialog・ログアウト確認・パスワード表示切替（4.3）、ADM-213廃止（4.1・9.3） |
| 0.3 | 2026-11-26 | デモデータの方針（9.5）、リリースゲートのサンプル写真の確認（12） |
| 0.4 | 2026-12-07 | VPS専用DB・HTTPS・A5M2一括登録・認証・バックアップ・動作確認を反映 |
