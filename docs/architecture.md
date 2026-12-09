# アーキテクチャ

Facility Inspection Web の全体構成をまとめた文書です。設計の根拠や詳細な仕様は [設計書](#関連文書) を参照してください。

## 目次

1. [全体像](#1-全体像)
2. [配置構成](#2-配置構成)
3. [バックエンドのレイヤー構成](#3-バックエンドのレイヤー構成)
4. [フロントエンドの構成](#4-フロントエンドの構成)
5. [認証・セッション・CSRF](#5-認証セッションcsrf)
6. [同時更新の制御](#6-同時更新の制御)
7. [写真の保存](#7-写真の保存)
8. [監査とログ](#8-監査とログ)
9. [運用：保守接続とバックアップ](#9-運用保守接続とバックアップ)
10. [テストと CI](#10-テストと-ci)
11. [データモデルと状態遷移](#11-データモデルと状態遷移)
12. [主な設計判断](#12-主な設計判断)

---

## 1. 全体像

工場設備の日常点検を、**点検担当者**（スマートフォン・PC で入力）と**保全管理者**（予定・点検票・承認を管理）の 2 ロールで扱う Web アプリです。

| 層 | 技術 | 配置 |
|---|---|---|
| フロントエンド | Next.js 16 / React 19 / TypeScript / TanStack Query / Tailwind CSS | Vercel |
| バックエンド API | ASP.NET Core / .NET 10（4 層のモジュラーモノリス） | VPS（Docker） |
| データベース | PostgreSQL 16 | VPS（Docker、専用コンテナ） |
| 写真 | ファイルストレージ＋DB のメタデータ | VPS（ホストのボリューム） |
| リバースプロキシ / TLS | Nginx / Let's Encrypt | VPS（既存の共用コンテナ） |

業務ルール・認可・状態遷移はすべて API 側で判定し、フロントエンドは表示と入力に専念します。

## 2. 配置構成

```mermaid
flowchart LR
    subgraph Client["利用者"]
        B["ブラウザ<br/>（PC・スマートフォン）"]
    end

    subgraph Vercel["Vercel"]
        FE["Next.js<br/>画面の配信"]
        RW["rewrites<br/>/api/v1/* ・ /health/*"]
    end

    subgraph VPS["VPS（Ubuntu 24.04 / Docker Compose）"]
        NX["Nginx<br/>TLS 終端（Let's Encrypt）"]
        API["ASP.NET Core API<br/>:8080"]
        DB[("PostgreSQL 16")]
        PH[("写真ストレージ")]
        KEY[("Data Protection<br/>キー")]
    end

    subgraph Ops["保守"]
        A5["A5:SQL Mk-2"]
    end

    B -->|HTTPS| FE
    B -->|"HTTPS（同一オリジン）"| RW
    RW -->|HTTPS| NX
    NX -->|"内部ネットワーク"| API
    API --> DB
    API --> PH
    API --> KEY
    A5 -->|"SSH トンネル"| DB
```

| 経路 | 内容 |
|---|---|
| 画面 | `https://facility-inspection-web.vercel.app` |
| API | ブラウザは同じオリジンの `/api/v1/*` を呼び、Next.js の rewrites が `https://facility-api.oybusin.com` へ中継します |
| DB | API とは専用の Docker ネットワークで接続します。インターネットには公開せず、保守は VPS のループバックアドレスに SSH トンネルで接続します |
| 写真 | ホストのボリュームに保存し、Nginx からは直接配信しません。必ず API の権限確認を通ります |

**同一オリジンにしている理由**：ブラウザからは画面と API が同じオリジンに見えるため、認証 Cookie を `SameSite` で保護したまま使え、CORS を開ける必要がありません。CSRF 対策もトークンの照合だけで済みます。

## 3. バックエンドのレイヤー構成

```mermaid
flowchart TB
    Api["Api<br/>Controller・認証/認可・CSRF・ProblemDetails・DI"]
    App["Application<br/>ユースケース・DTO・トランザクション境界・抽象"]
    Dom["Domain<br/>エンティティ・状態遷移・異常判定・不変条件"]
    Inf["Infrastructure<br/>EF Core・Identity・写真ストレージ・監査・時刻"]

    Api --> App
    Api -.->|DI 登録のみ| Inf
    App --> Dom
    Inf --> App
    Inf --> Dom
```

| レイヤー | 責務 | 依存 |
|---|---|---|
| **Domain** | 点検の状態遷移、異常判定、マスタの規則。フレームワークに依存しない | なし |
| **Application** | ユースケース（予定作成・開始・下書き保存・完了・承認など）、入力検証、ロールの再確認、トランザクション境界 | Domain |
| **Infrastructure** | EF Core（Npgsql）、ASP.NET Core Identity、写真ストレージ、監査の書き込み、写真の整合ジョブ | Application の抽象、Domain |
| **Api** | HTTP の入口。認証・認可ポリシー、CSRF 検証、レート制限、エラーの ProblemDetails 化 | Application、Infrastructure（登録のみ） |

UI の表示制御だけに頼らず、**認可は API の入口とユースケースの両方**で検査します（点検担当者は自分に割り当てられた点検だけを扱えます）。

## 4. フロントエンドの構成

```text
frontend/
├── app/                    # App Router
│   ├── login/              # ログイン
│   ├── (member)/member/    # 点検担当者：今日の点検、担当点検一覧、点検入力
│   └── (admin)/admin/      # 保全管理者：ダッシュボード、承認待ち、未実施、異常、
│                           #   予定管理、点検実施状況、設備台帳、点検票、担当者、操作履歴
├── features/               # 画面ごとの機能（点検入力・写真・承認・予定・点検票…）
├── components/             # 共通部品（AppShell、確認ダイアログ、未保存の移動確認…）
└── lib/api/                # API クライアント（CSRF トークン付与、エラーの型付け）
```

- **サーバー状態**は TanStack Query で取得・キャッシュし、更新後に関係するクエリを再取得します。
- **未保存の入力**は画面内の移動・ログアウト・ブラウザを閉じる操作の前に警告します。
- **ロールによる振り分け**はログイン後に行い、権限のない画面へは入れません（最終的な判定は API）。

## 5. 認証・セッション・CSRF

```mermaid
sequenceDiagram
    autonumber
    participant B as ブラウザ
    participant V as Vercel（rewrites）
    participant A as API
    participant D as PostgreSQL

    B->>V: GET /api/v1/auth/csrf
    V->>A: 中継
    A-->>B: CSRF トークン＋fi.csrf Cookie
    B->>V: POST /api/v1/auth/login（X-CSRF-TOKEN）
    V->>A: 中継
    A->>D: パスワード確認・ロックアウト判定
    A->>D: セッションを記録
    A-->>B: fi.auth Cookie（HttpOnly・Secure・SameSite=Lax）
    B->>V: 以降の API 呼び出し（Cookie＋状態変更には X-CSRF-TOKEN）
    V->>A: 中継
    A->>D: 毎リクエスト：セッションの有効性・担当者の有効状態
    B->>V: POST /api/v1/auth/logout
    V->>A: 中継
    A->>D: セッションの記録を削除
    A-->>B: Cookie を削除
```

| 項目 | 内容 |
|---|---|
| 認証 | ASP.NET Core Identity＋Cookie。有効期限 8 時間（操作のたびに延長）。ブラウザを閉じると消える Cookie |
| サーバー側セッション | ログインごとにセッション ID を発行して記録し、毎リクエスト確認します。ログアウトで記録を削除するため、写し取られた Cookie もその時点で使えなくなります |
| 権限の変更 | パスワード再設定・ロール変更・担当者の無効化は、既存のセッションにも反映されます（SecurityStamp の再確認と、毎リクエストの有効状態確認） |
| CSRF | 状態を変えるリクエストはすべてトークンを照合します（ログインとログアウトも含む） |
| ロックアウト | 5 回失敗で 15 分。失敗時の文言は存在しない ID と区別しません |
| レート制限 | ログインは接続元ごとに 1 分 10 回まで |

## 6. 同時更新の制御

点検の実績（Inspection）は **Revision** を持ち、更新のたびに増えます。クライアントは画面に表示したときの Revision を送り、一致しなければ `409 stale_revision` を返します。

```mermaid
sequenceDiagram
    participant P as 端末 A
    participant Q as 端末 B
    participant A as API

    P->>A: 下書き保存（Revision 3）
    A-->>P: 成功（Revision 4）
    Q->>A: 下書き保存（Revision 3）
    A-->>Q: 409 stale_revision
    Note over Q: 「最新の内容を読み込む」で再取得してからやり直す
```

- 予定の重複、1 予定につき実績 1 件といった規則は、**DB の一意制約**でも保証します。
- 承認と差戻しが同時に来ても、成功するのはどちらか一方です。

## 7. 写真の保存

写真ファイルと DB は 1 つのトランザクションにできないため、状態を持たせて整合を取ります。

```mermaid
flowchart LR
    U["アップロード"] --> V["検証<br/>形式・サイズ（最大 10MB）・画像内容"]
    V --> S["staging に保存<br/>SHA-256 を計算"]
    S --> M["DB：Staging で記録<br/>Revision 増分・監査"]
    M --> R["active へ確定<br/>Ready に更新"]
    R --> G["表示<br/>API が権限を確認して配信"]
    W["整合ジョブ（定期実行）"] -.->|"途中で失敗した分を回復・整理"| S
    W -.-> R
```

- 画面に表示するのは **Ready** の写真だけです。
- 配信時は `nosniff`・非公開キャッシュ・CSP（sandbox）を付けます。
- 元のファイル名は保存パスに使いません。

## 8. 監査とログ

| 種類 | 内容 |
|---|---|
| 監査ログ（DB） | 予定の作成・変更・取消、点検の開始・開始取消・下書き保存・完了・承認・差戻し、写真の追加・削除、マスタの変更、ログイン・ログアウト・ログイン失敗。業務データの更新と同じトランザクションで記録し、書けなければ業務の更新も取り消します |
| アプリケーションログ | JSON 形式。リクエストごとの相関 ID（`X-Correlation-Id`）を付けます。パスワード・Cookie・写真のバイナリは出力しません |
| ヘルスチェック | `/health/live`（プロセスの生存）、`/health/ready`（DB 接続を含む） |

## 9. 運用：保守接続とバックアップ

| 項目 | 内容 |
|---|---|
| DB のロール | アプリ用・Migration 用・保守用・一括登録ファンクション用（ログイン不可）・管理者用に分け、それぞれ必要な権限だけを与えます |
| Migration | API の起動時には適用しません。専用のコンテナで別工程として実行します |
| 保守接続 | A5:SQL Mk-2 から SSH トンネル経由で、保守用ロールで接続します |
| 予定の一括登録 | DB のファンクションが、予定・未着手の実績・監査ログを 1 トランザクションで作成します。事前に件数を確認し、期待件数と一致しなければ全体を中止します |
| バックアップ | DB のダンプ、DB のロール、写真（DB の Ready 写真と照合）、認証キー（Data Protection）を同じセットとして取得し、SHA-256 で検証します |

手順の詳細は [VPS 構築・運用手順](deployment/VPS-setup.md) を参照してください。

## 10. テストと CI

| レベル | 対象 | ツール |
|---|---|---|
| 単体（バックエンド） | 状態遷移、異常判定、マスタの規則、入力の境界値 | xUnit |
| 統合（バックエンド） | API＋実際の PostgreSQL。認証・認可・CSRF・セッション・同時更新・DB 制約・写真・監査のロールバック | xUnit＋Testcontainers |
| 単体・部品（フロントエンド） | 判定や検証の関数、画面部品（点検入力・写真・承認・予定・点検票・ログイン…） | Vitest＋Testing Library |
| E2E | 開始→入力→完了→差戻し→修正→承認の流れ、開始取消、ログイン | Playwright |

CI（`.github/workflows/ci.yml`）は Pull Request、`main` への push、手動実行で動きます。

| ジョブ | 内容 |
|---|---|
| Backend | ビルド → 単体テスト → 統合テスト（Testcontainers で PostgreSQL 16 を一時起動）→ Migration の整合チェック（`dotnet ef migrations has-pending-model-changes`）。網羅率をジョブの概要に表示 |
| Frontend | lint → 型チェック → テスト（網羅率をジョブの概要に表示）→ ビルド |
| E2E | Backend・Frontend の成功後。PostgreSQL に Migration とデモデータを入れ、API と画面を起動して Playwright で点検の流れを通す |
| 依存パッケージの脆弱性 | NuGet（推移的な依存を含む）と npm（本番用）。High / Critical があれば失敗 |

## 11. データモデルと状態遷移

- **ER 図**：[ER 図](er-diagram.md)。業務テーブル 11 個と認証テーブル 7 個の関係・列・制約・区分値
- **状態遷移図**：[状態遷移図](state-diagram.md)。点検（未実施・実施中・完了・差戻し・承認済み）を中心に、予定・点検票・設備・写真の状態と遷移の条件
- 列ごとの業務上の意味：[詳細設計書 4 章](design/FacilityInspection_詳細設計書.md)

## 12. 主な設計判断

| 判断 | 理由 |
|---|---|
| モジュラーモノリス（4 層） | 小規模な VPS で運用するため、サービスを分割せず、内部を責務ごとに分けて保守性を確保する |
| 業務ルールは API とドメインに集約 | 画面を変えても規則が崩れないようにする。UI の表示制御は補助にとどめる |
| Cookie 認証＋同一オリジン | トークンを JavaScript から扱わずに済み、XSS で認証情報が漏れにくい。CORS を開けずに済む |
| Revision による楽観的排他 | 点検担当者と管理者が同じ点検を扱う場面で、後勝ちの上書きを防ぐ |
| 写真はファイル＋状態つきメタデータ | DB を肥大化させず、障害時は状態と整合ジョブで回復できるようにする |
| Migration は別工程 | 起動時の自動適用で本番 DB が意図せず変わることを避ける |
| PostgreSQL は専用コンテナ | 同じ VPS 上のほかのアプリと DB・権限を分離する |

## 関連文書

| 文書 | 内容 |
|---|---|
| [要件定義書](design/FacilityInspection_要件定義書.md) | 対象業務、役割、機能・非機能要件、受入条件 |
| [基本設計書](design/FacilityInspection_基本設計書.md) | システム構成、画面と導線、業務処理方式、論理データ設計、運用方針 |
| [詳細設計書](design/FacilityInspection_詳細設計書.md) | テーブル・制約、ユースケース、API、同時実行、写真、認証、試験項目 |
| [VPS 構築・運用手順](deployment/VPS-setup.md) | VPS の構築、HTTPS、保守接続、一括登録、バックアップ |
| [ER 図](er-diagram.md) | テーブルの関係・列・制約・区分値 |
| [状態遷移図](state-diagram.md) | 点検・予定・点検票・設備・写真の状態と遷移の条件 |
| [画面一覧](screens.md) | 全画面のスクリーンショット |
