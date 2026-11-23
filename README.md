# Facility Inspection Web — 設計ドキュメント（v0.2）

作成日：2026-11-21（v0.2 更新：2026-11-24）

## 位置付け

既存Desktop版（Avalonia / SQLite）の設備点検業務を引き継ぎ、**新規独立リポジトリ `facility-inspection-web`** で構築するWeb版の設計案です。既存リポジトリを変更したり、GitHubのPinnedリポジトリを変更したりするものではありません。

本パッケージはソースコードや実稼働DBの解析結果ではなく、**添付されたDesktop版の3設計書**と今回合意したWeb全面移行・PostgreSQL・VPS運用を基礎にまとめています。設計内容は未実装で、Web版を作りながらレビュー・改版する必要があります。

## ファイル

- [`docs/design/FacilityInspection_要件定義書.md`](docs/design/FacilityInspection_要件定義書.md) — 対象業務、役割、要件ID、非機能、受入条件、現行との変更点
- [`docs/design/FacilityInspection_基本設計書.md`](docs/design/FacilityInspection_基本設計書.md) — システム・レイヤ構成、画面と導線、ER図、認証、DB/VPS運用、開発戦略
- [`docs/design/FacilityInspection_詳細設計書.md`](docs/design/FacilityInspection_詳細設計書.md) — 11業務テーブル＋Identity、物理型、制約、API、Use Case、写真・Revision、試験項目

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

### テスト用ログイン（ローカル専用）

`backend/scripts/seed-demo.ps1` で投入される架空のデモユーザー。パスワードは `backend/src/FacilityInspection.Api/appsettings.Development.json` の `DemoSeed:Password`。本番では `DemoSeed:Enabled=false` のため投入されない。

| ログインID | パスワード | ロール | ログイン後の画面 |
|---|---|---|---|
| `admin` | `demo-pass-2026` | 保全管理者（MaintenanceManager） | 管理者ダッシュボード `/admin` |
| `inspector1` | `demo-pass-2026` | 点検担当者（Inspector） | 点検予定 `/member` |
| `inspector2` | `demo-pass-2026` | 点検担当者（Inspector） | 点検予定 `/member` |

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
| DB | PostgreSQL。初期は既存PostgreSQL 16に別DBを作成 |
| Identity | ASP.NET Core Identity / Cookie / CSRF対策 |
| 点検 | 状態遷移・下書き・異常自動判定・承認/差戻しを維持 |
| 競合 | Inspection.RevisionとDB一意制約で保護 |
| 写真 | 非公開ファイルストレージ＋DBメタデータ、回復用ジョブ |
| バックアップ | PostgreSQLダンプ＋写真の整合バックアップ |
| CI | xUnit・PostgreSQL統合・Frontend・E2Eの重要経路 |

## 元Desktop版からの主な変更

1. ローカル認証情報をOperatorからIdentityへ移管。
2. SQLiteローカルDBの代わりにPostgreSQLへ集中保存。
3. テンプレートの系列コード＋バージョン固定によって過去点検との整合を向上。
4. Desktop版のレビュー対象であった未実施一覧のNotStarted判定と、点検結果重複登録のリスクに設計段階で対応。
5. 画像のストレージ管理、同時編集、認可、監査、運用復旧をWeb用に追加。
6. Avalonia ViewModel/Viewsは直接移植せず、Next.js画面とAPIの責務へ再配置。

## 推奨初期作業

1. 新GitHubリポジトリ `facility-inspection-web` を作成（未作成）。
2. このパッケージの`docs/design/`を新リポジトリへ配置。
3. `backend/`に4層の.NETソリューション、`frontend/`にNext.jsを作成。
4. テーブル仕様とモデルの最終照合を行い、PostgreSQL初期Migrationを作成。
5. 認証→マスタ→予定→点検→承認→写真→運用の順に構築。
6. 動作デモ、設計書、CI、VPS公開を確認してからGitHub Profileのピンを切り替える。

### 注意

- 本設計の`DEC-01`～`DEC-09`は詳細設計書の「実装前の決定待ち」に記載しています。
- 旧SQLiteに実データがある場合は、ID、状態、写真、日時、Identity連携を検証する**一方向の移行処理**が別途必要です。
- 技術パッケージのパッチ番号やVPSのリソース見積りは、実装前の再確認が必要です。
- 保証された本番運用ドキュメントではなく、ポートフォリオ開発用の設計ベースラインです。
