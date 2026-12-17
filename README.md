# Facility Inspection Web

[![CI](https://github.com/fewioaghwrao/facility-inspection-web/actions/workflows/ci.yml/badge.svg)](https://github.com/fewioaghwrao/facility-inspection-web/actions/workflows/ci.yml)

工場設備の日常点検を、予定の作成から点検の入力・承認まで一貫して扱う Web アプリケーションです。
デスクトップアプリ（Avalonia / SQLite）として作った設備点検システムを、Next.js と ASP.NET Core、PostgreSQL で Web アプリとして作り直しました。
同じ API に接続する Windows / macOS / Linux 向けの[デスクトップクライアント](#デスクトップクライアントavalonia)もあります。

![管理者ダッシュボード](docs/images/screens/admin-dashboard.png)

## デモ

URL：<https://facility-inspection-web.vercel.app/login>

| ログインID | パスワード | ロール | 担当 |
|---|---|---|---|
| `admin` | `XAdminAdmin1234!` | 保全管理者 | ダッシュボード・承認・予定・マスタ管理 |
| `inspector1` | `Inspector1234!` | 点検担当者 | エアコンプレッサー（平日毎日） |
| `inspector2` | `Inspector1234!` | 点検担当者 | 冷却水ポンプ（平日毎日） |
| `inspector3` | `Inspector1234!` | 点検担当者 | 換気ファン・集じん機・純水装置（週1回） |

- 見学用に公開しているアカウントです。データはすべて架空のデモデータです。
- 誰でも操作できるため、データが変わっていたり、ログインできなかったりすることがあります（5 回失敗すると 15 分ロックされます）。定期的に初期状態へ戻します。

## 主な機能

### 点検担当者

- **今日の点検**：カレンダーで日付を選び、自分に割り当てられた点検を開始・再開
- **点検入力**：正常／異常・実施／未実施・数値・テキストの各項目を入力。数値は基準値から異常を自動判定
- **写真**：項目ごとに撮影・添付（スマートフォンではカメラが開く）
- **下書き保存と完了**：途中保存、必須項目の確認、差戻し理由を見て修正・再完了
- **開始の取消**：何も入力していなければ、誤って開始した点検を未実施へ戻せる

### 保全管理者

- **ダッシュボード**：当日の進捗、承認待ち・差戻し・期限切れ・異常の件数と推移
- **承認・差戻し**：結果と操作履歴を確認して承認、または理由を付けて差戻し
- **一覧**：承認待ち、未実施、異常、点検実施状況を条件で絞り込み
- **予定管理**：カレンダーで予定を追加・変更・取消。設備に合う点検票へ自動で絞り込み
- **マスタ管理**：工場・設置場所・設備、点検票（版管理・公開）、担当者（無効化・パスワード再設定）
- **操作履歴**：誰が・いつ・何をしたかを記録し、期間・操作者・種類で検索

### 共通

- 未保存の入力がある状態での画面移動・ログアウト・ブラウザを閉じる操作を警告
- 他の端末で先に更新されていたら上書きせずに知らせ、最新を読み込み直せる

## スクリーンショット

| 点検担当者：今日の点検 | 点検担当者：点検入力 |
|---|---|
| ![今日の点検](docs/images/screens/member-schedule.png) | ![点検入力](docs/images/screens/member-inspection-detail.png) |
| **承認待ち詳細** | **異常詳細** |
| ![承認待ち詳細](docs/images/screens/admin-approval-detail.png) | ![異常詳細](docs/images/screens/admin-abnormal-detail.png) |
| **予定管理** | **点検票の編集** |
| ![予定管理](docs/images/screens/admin-schedules.png) | ![点検票の編集](docs/images/screens/admin-template-detail.png) |

全 24 画面は [画面一覧](docs/screens.md) にあります。

## デスクトップクライアント（Avalonia）

<img src="desktop/docs/images/admin-dashboard.png" alt="デスクトップクライアントの管理者ダッシュボード" width="640">

Web 版と同じ API・同じデータを使うデスクトップアプリです（[`desktop/`](desktop/)）。**バックエンドは変更せず**、ブラウザ版と同じ Cookie 認証＋CSRF トークンで動きます。WPF ではなく Avalonia にしたので、同じコードで **Windows・macOS・Linux** に対応します。

- Web 版の全画面と同じ機能（点検担当者・保全管理者の 2 ロール）
- 接続先は `appsettings.json` で設定（既定は本番 API）
- 写真は OS のファイル選択から追加、`Ctrl+S`／`⌘S` で下書き保存、閉じるときに未保存の入力を確認

ビルド・実行・配布の方法と全画面のスクリーンショットは [desktop/README.md](desktop/README.md)、設計は [デスクトップクライアント設計書](docs/design/FacilityInspection_デスクトップクライアント設計書.md) を参照してください。

## 技術スタック

| 領域 | 技術 |
|---|---|
| フロントエンド | Next.js 16（App Router）、React 19、TypeScript、TanStack Query、Tailwind CSS |
| デスクトップクライアント | Avalonia 11.3、.NET 10（Windows・macOS・Linux） |
| バックエンド | ASP.NET Core / .NET 10、EF Core 10（Npgsql）、ASP.NET Core Identity |
| データベース | PostgreSQL 16 |
| テスト | xUnit、Testcontainers、Vitest、Testing Library、Playwright |
| CI | GitHub Actions（ビルド・テスト・網羅率・Migration の整合・脆弱性チェック） |
| インフラ | Vercel（フロントエンド）、VPS（Ubuntu 24.04・Docker Compose・Nginx・Let's Encrypt） |

## アーキテクチャ

```mermaid
flowchart LR
    B["ブラウザ"] -->|HTTPS| V["Vercel<br/>Next.js"]
    V -->|"rewrites<br/>/api/v1/*"| N["Nginx<br/>（VPS）"]
    K["デスクトップクライアント<br/>Avalonia"] -->|"HTTPS<br/>/api/v1/*"| N
    N --> A["ASP.NET Core API"]
    A --> D[("PostgreSQL 16")]
    A --> P[("写真ストレージ")]
```

- **4 層のモジュラーモノリス**（Domain / Application / Infrastructure / Api）。業務ルール・状態遷移・認可は API とドメインに集約
- **同一オリジンの Cookie 認証**：Next.js の rewrites で API を中継し、HttpOnly Cookie＋CSRF トークンで保護。ログアウトでサーバー側のセッションも失効
- **楽観的排他**：点検ごとの Revision と DB の一意制約で、同時更新や二重登録を防止
- **写真**：ファイルと状態付きのメタデータで管理し、定期ジョブで不整合を回復
- **監査**：業務の更新と同じトランザクションで操作履歴を記録

詳しくは [アーキテクチャ](docs/architecture.md)、[ER 図](docs/er-diagram.md)、[状態遷移図](docs/state-diagram.md) を参照してください。

## テスト

| 種類 | 件数 | 内容 |
|---|---|---|
| バックエンド（単体） | 87 | 状態遷移、異常判定、マスタの規則、入力の境界値 |
| バックエンド（統合） | 56 | 実際の PostgreSQL を使った API テスト。認証・認可・CSRF・セッション・同時更新・DB 制約・写真・監査 |
| フロントエンド（単体・部品） | 141 | 判定・検証の関数、点検入力・写真・承認・予定・点検票・ログインなどの画面部品 |
| E2E | 3 | 開始→入力→完了→差戻し→修正→承認の流れ、開始取消、ログイン |
| デスクトップクライアント | 290 | API の契約（全エンドポイント）・CSRF・境界値（170 ケース）、画面の ViewModel（120） |

網羅率は CI の各ジョブの概要に表示しています。

## ローカルで動かす

必要なもの：.NET 10 SDK、Node.js（`frontend/.nvmrc` のバージョン）、Docker、PowerShell

```powershell
# バックエンド（http://localhost:5080）
cd backend
./scripts/db-up.ps1        # PostgreSQL 16 を Docker で起動
./scripts/db-update.ps1    # Migration を適用
./scripts/seed-demo.ps1    # デモデータを投入
dotnet run --project src/FacilityInspection.Api --launch-profile http

# フロントエンド（http://localhost:3000）
cd frontend
Copy-Item .env.example .env.local
npm install
npm run dev
```

ローカルのデモユーザー：`admin` / `Admin1234!`（保全管理者）、`inspector1`〜`inspector3` / `Inspector1234!`（点検担当者）

詳しい手順・テストの実行方法は [backend/README.md](backend/README.md) と [frontend/README.md](frontend/README.md) を参照してください。

## リポジトリ構成

```text
facility-inspection-web/
├── backend/          # ASP.NET Core（src: Domain / Application / Infrastructure / Api、tests: 単体・統合）
├── frontend/         # Next.js（app / features / components / lib、e2e）
├── desktop/          # デスクトップクライアント（Avalonia。src: Client / Desktop、tests）
├── deploy/
│   ├── local/        # ローカル用の PostgreSQL（Docker Compose）
│   └── vps/          # 本番用の Compose・Nginx・バックアップ・SQL
├── docs/
│   ├── architecture.md
│   ├── screens.md
│   ├── er-diagram.md
│   ├── state-diagram.md
│   ├── design/       # 要件定義書・基本設計書・詳細設計書・デスクトップクライアント設計書
│   └── deployment/   # VPS 構築・運用手順
└── .github/workflows/  # ci.yml（Web）・desktop.yml（デスクトップ）
```

## ドキュメント

| 文書 | 内容 |
|---|---|
| [アーキテクチャ](docs/architecture.md) | 配置構成、レイヤー、認証、同時更新、写真、運用、テスト |
| [画面一覧](docs/screens.md) | 全画面のスクリーンショット |
| [ER 図](docs/er-diagram.md) | テーブルの関係・列・制約・区分値 |
| [状態遷移図](docs/state-diagram.md) | 点検・予定・点検票・設備・写真の状態と遷移の条件 |
| [要件定義書](docs/design/FacilityInspection_要件定義書.md) | 対象業務、役割、機能・非機能要件、受入条件 |
| [基本設計書](docs/design/FacilityInspection_基本設計書.md) | システム構成、画面と導線、業務処理方式、論理データ設計 |
| [詳細設計書](docs/design/FacilityInspection_詳細設計書.md) | テーブル・制約、ユースケース、API、写真、認証、試験項目 |
| [デスクトップクライアント設計書](docs/design/FacilityInspection_デスクトップクライアント設計書.md) | 要件、構成、画面と ViewModel の対応、認証・業務処理方式、配布、テスト |
| [VPS 構築・運用手順](docs/deployment/VPS-setup.md) | VPS の構築、HTTPS、保守接続、一括登録、バックアップ |

## 旧デスクトップ版からの主な変更

| 項目 | 旧デスクトップ版 | Web 版 |
|---|---|---|
| 構成 | Avalonia のクライアント＋ローカルの SQLite | Next.js＋ASP.NET Core API＋PostgreSQL |
| 認証 | 担当者テーブルのローカルハッシュ | ASP.NET Core Identity、Cookie、CSRF 対策、サーバー側セッション |
| 同時編集 | 想定なし | Revision による楽観的排他と DB の一意制約 |
| 点検票 | 編集可能 | 版管理。使用済みの版は変更不可で、過去の点検との整合を保つ |
| 写真 | ローカルのファイル | 非公開ストレージ＋状態つきメタデータ、権限確認つきの配信 |
| 監査 | 一部の操作のみ | 業務操作・マスタ変更・認証をすべて記録 |

## 今後の予定

- バックアップの自動化と、隔離した環境での復元試験
- 写真アップロードとスマートフォン幅の E2E テスト
