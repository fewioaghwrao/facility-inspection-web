# Facility Inspection Web

[![CI](https://github.com/fewioaghwrao/facility-inspection-web/actions/workflows/ci.yml/badge.svg)](https://github.com/fewioaghwrao/facility-inspection-web/actions/workflows/ci.yml)

設計書（作成日：2026-11-21／更新：2026-12-07）

## 位置付け

既存Desktop版（Avalonia / SQLite）の設備点検業務を引き継ぎ、**新規独立リポジトリ `facility-inspection-web`** で構築するWeb版です。既存リポジトリを変更したり、GitHubのPinnedリポジトリを変更したりするものではありません。

設計は**添付されたDesktop版の3設計書**と、合意したWeb全面移行・PostgreSQL・VPS運用を基礎にしています。

**ローカル実装・試験状況（2026-12-01時点）**：バックエンド（要件定義書4章の業務API）とフロントエンド（点検担当・管理者の全画面）を実装し、ローカル（Docker の PostgreSQL）で動作を確認済み。テストはバックエンド（単体＋統合）143件、フロントエンド（関数・部品）141件、E2E 3件。網羅率は CI で測っている。設計書は実装・動作確認の結果に合わせて改版している（各文書末尾の変更履歴を参照）。

## ファイル

- [`docs/design/FacilityInspection_要件定義書.md`](docs/design/FacilityInspection_要件定義書.md) — 対象業務、役割、要件ID、非機能、受入条件、現行との変更点
- [`docs/design/FacilityInspection_基本設計書.md`](docs/design/FacilityInspection_基本設計書.md) — システム・レイヤ構成、画面と導線、ER図、認証、DB/VPS運用、開発戦略
- [`docs/design/FacilityInspection_詳細設計書.md`](docs/design/FacilityInspection_詳細設計書.md) — 11業務テーブル＋Identity、物理型、制約、API、Use Case、写真・Revision、試験項目

- [`docs/deployment/VPS-setup.md`](docs/deployment/VPS-setup.md) — VPS構築・HTTPS・A5M2・一括登録・バックアップ運用

## VPSデモ環境（2026-12-07）

| 項目 | 内容 |
|---|---|
| バックエンド | <https://facility-api.oybusin.com>（APIプレフィックス `/api/v1`） |
| ヘルスチェック | [live](https://facility-api.oybusin.com/health/live) / [ready](https://facility-api.oybusin.com/health/ready) |
| インフラ | ConoHa VPS、Ubuntu 24.04 LTS、4 vCPU・4GB、Docker Compose、既存Nginx・Let's Encrypt |
| DB | Facility専用 PostgreSQL 16 Alpine コンテナ（Invoice/FAQと別） |
| フロント | ローカルNext.jsから `API_ORIGIN=https://facility-api.oybusin.com` で接続・動作確認済み。フロント公開先は未確定 |
| A5M2 | SSHトンネル（ローカル15433 → VPS loopback 5433）、専用DBロール |

VPSデモ環境の見学用アカウントは `admin`／`XAdminAdmin1234!`（MaintenanceManager）。見学者用に公開している値で、ローカルの初期値（`Admin1234!`）とは異なる。2026-12-04に再設定・ロックアウト解除済み。点検担当は `inspector1`～`inspector3`、`inspector9` は無効（ログイン不可）。誰でも管理者として操作できるため、VPSには架空のデモデータだけを置き、データの改変・パスワード変更・ロックアウト（5回失敗で15分）が起きたら初期状態へ戻す。

2026-12-07：VPS APIを接続先としたフロントエンド動作確認済み。点検予定352件・未着手実績352件・監査ログ352件を一括登録し、予定/実績496件・未紐付け0件、監査352件（全成功）を確認。

A5:SQL Mk-2（A5M2）はSSHトンネル経由で `facility_maintenance` を使用する。点検予定の期間一括追加は `public.bulk_create_inspection_schedules(date,date,boolean,integer)` を呼び出し、予定・未着手実績・監査ログを同一トランザクションで作成する。取消済みを含む既存設備・日付は再登録しない。状態遷移、写真登録はAPI経由とする。

SQLは `deploy/vps/sql/` に配置。導入・ROLLBACKテスト・本登録は [VPS運用手順](docs/deployment/VPS-setup.md) を参照。登録前バックアップ（DB・DBロール・写真20枚・Data Protectionキー）をVPS外のWindowsへ取得しSHA-256を照合済み。登録後バックアップ・隔離復元試験・直接INSERT権限見直しは残作業。

## ローカル開発

### バックエンド

ローカルのPostgreSQL（Docker）とAPIの起動手順は [`backend/README.md`](backend/README.md) を参照。

```powershell
cd backend
./scripts/db-up.ps1                          # PostgreSQL 16（127.0.0.1:15432）
./scripts/db-update.ps1
./scripts/seed-demo.ps1
dotnet run --project src/FacilityInspection.Api --launch-profile http   # http://localhost:5080
```

### フロントエンド

手順は [`frontend/README.md`](frontend/README.md) を参照。

```powershell
cd frontend
Copy-Item .env.example .env.local
npm install
npm run dev                                  # http://localhost:3000（/api/v1 はバックエンドへ中継）
```

`npm run dev` は各画面を**最初に開いたときにその場でコンパイル**するため、初回だけ数秒かかる（2回目以降は速い）。本番に近い速さを確かめるときは `npm run build` のあと `npm start` で起動する。

### CI（GitHub Actions）

`.github/workflows/ci.yml`。Pull Request、`main` への push、手動実行（Actions タブの Run workflow）で動く。Backend・Frontend・脆弱性チェックは並列に実行される。

| ジョブ | 内容 |
|---|---|
| Backend | restore → Release ビルド → 単体テスト → 統合テスト（Testcontainers で PostgreSQL 16 を一時起動）→ Migration の整合チェック（`dotnet ef migrations has-pending-model-changes`）。網羅率（coverlet → ReportGenerator）をジョブの概要に表示。テスト結果（.trx）と網羅率の HTML は Artifacts に14日保存 |
| Frontend | `npm ci` → lint → 型チェック（`next typegen` で型を生成してから `tsc`）→ テスト（網羅率つき。ジョブの概要に表示、HTML は Artifacts）→ ビルド |
| E2E | Backend・Frontend が通ったあと。PostgreSQL（サービスコンテナ）に Migration・デモデータを入れ、API とフロントを起動して Playwright で点検の流れを通す。失敗時はレポート・画面の記録・API ログを Artifacts に保存 |
| 依存パッケージの脆弱性 | NuGet（推移的な依存を含む）と npm（本番用のみ）の既知の脆弱性。High / Critical があれば失敗 |

バックエンドの本番用 Docker イメージはローカルでビルドし、VPSで起動確認済み。CIへの本番ビルド組込みは別途検討する。

### テスト用ログイン（ローカル専用）

`backend/scripts/seed-demo.ps1`（または `db-reset.ps1`）で投入される架空のデモユーザー。パスワードは `backend/src/FacilityInspection.Api/appsettings.Development.json` の `DemoSeed:ManagerPassword` / `DemoSeed:InspectorPassword`。VPSでは初回のみ明示的にシードし、通常稼働時は `DemoSeed:Enabled=false`。以下はローカル専用値。VPSデモ環境の見学用アカウントは上の「VPSデモ環境」を参照。

| ログインID | パスワード | ロール | 担当・用途 |
|---|---|---|---|
| `admin` | `Admin1234!` | 保全管理者（MaintenanceManager） | 管理者ダッシュボード `/admin` |
| `inspector1` | `Inspector1234!` | 点検担当者（Inspector） | エアコンプレッサー（今日の入力途中・差戻し中あり） |
| `inspector2` | `Inspector1234!` | 点検担当者（Inspector） | 冷却水ポンプ（差戻し中・期限切れあり） |
| `inspector3` | `Inspector1234!` | 点検担当者（Inspector） | 換気ファン・集じん機・純水装置（週1回） |
| `inspector9` | `Inspector1234!` | 点検担当者（無効） | ログインできない担当者の表示確認用 |

シードは既存の DB に工場が1件でもあればユーザー以外を追加しない。データを入れ直すときは `backend/scripts/db-reset.ps1`（DB と写真を削除 → Migration → シード）を実行する。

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

サンプル写真は `backend/src/FacilityInspection.Infrastructure/Seed/SamplePhotos/` の6枚（「Sample」の透かし入り）。公開する場合は、写り込んでいるメーカー名・ロゴの扱いを確認してから使う。

ローカル DB（Docker）に A5:SQL Mk-2 などで接続する場合：Host `127.0.0.1` / Port `15432` / Database `facility_inspection_db`

| ユーザー | パスワード | 用途 |
|---|---|---|
| `facility_app` | `app_local_only` | 参照・データ確認（アプリと同じ権限。DDL 不可） |
| `postgres` | `postgres_local_only` | 管理者（テーブル構造の確認など） |

## 重要な設計決定

| テーマ | 採用案 |
|---|---|
| 製品 | Desktop版とは別物のWebシステムとして独立 |
| Frontend | Next.js 16 / TypeScript |
| Backend | ASP.NET Core Web API / .NET 10、4層モジュラーモノリス |
| DB | PostgreSQL 16。Facility専用コンテナ・専用DB・専用ロール |
| Identity | ASP.NET Core Identity / Cookie / CSRF対策 |
| 点検 | 状態遷移・下書き・異常自動判定・承認/差戻しを維持 |
| 競合 | Inspection.RevisionとDB一意制約で保護 |
| 写真 | 非公開ファイルストレージ＋DBメタデータ、回復用ジョブ |
| バックアップ | PostgreSQLダンプ＋DBロール＋写真＋Data Protectionキーの整合バックアップ |
| CI | xUnit・PostgreSQL統合・Frontend・E2Eの重要経路 |

## 元Desktop版からの主な変更

1. ローカル認証情報をOperatorからIdentityへ移管。
2. SQLiteローカルDBの代わりにPostgreSQLへ集中保存。
3. テンプレートの系列コード＋バージョン固定によって過去点検との整合を向上。
4. Desktop版のレビュー対象であった未実施一覧のNotStarted判定と、点検結果重複登録のリスクに設計段階で対応。
5. 画像のストレージ管理、同時編集、認可、監査、運用復旧をWeb用に追加。
6. Avalonia ViewModel/Viewsは直接移植せず、Next.js画面とAPIの責務へ再配置。

## 進め方と進捗

1. ~~新リポジトリ `facility-inspection-web` に設計書を配置~~（済）
2. ~~`backend/` に4層の .NET ソリューション、`frontend/` に Next.js を作成~~（済）
3. ~~PostgreSQL 初期 Migration~~（済）
4. ~~認証→マスタ→予定→点検→承認→写真→運用の API~~（済）
5. ~~フロントエンド（点検担当・管理者の全画面）とローカルでの動作確認~~（済）
6. ~~デモデータの整備（ロール別パスワード、約6週間分の点検、サンプル写真）~~（済）
7. CI（GitHub Actions：ビルド・テスト・Migration 整合・脆弱性チェック）（作成済み。GitHub 上での初回実行で確認する）
8. テストの拡充：認証まわり、管理者向け API、入力の境界値、部品テスト、画面の通しテスト（E2E）（作成済み。GitHub 上での初回実行で確認する）
9. ~~VPSバックエンド配備：Dockerfile、専用DB、Compose、Nginx、DNS/TLS、バックアップ~~（済）
10. ~~VPS APIを接続先としたフロントの動作確認、A5M2で予定・実績・監査の一括登録~~（2026-12-07済）
11. 登録後バックアップ・隔離復元試験・直接INSERT権限の見直し・フロント公開先の決定（残）

### 注意

- 本設計の`DEC-01`～`DEC-09`は詳細設計書の「実装前の決定待ち」に記載しています。
- 旧SQLiteに実データがある場合は、ID、状態、写真、日時、Identity連携を検証する**一方向の移行処理**が別途必要です。
- 技術パッケージのパッチ番号やVPSのリソース見積りは、実装前の再確認が必要です。
- 保証された本番運用ドキュメントではなく、ポートフォリオ開発用の設計ベースラインです。
