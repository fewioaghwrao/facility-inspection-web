# Frontend（Next.js 16 / TypeScript）

設備点検 Web の画面。業務ルールと認可はバックエンド（ASP.NET Core API）が持ち、画面は表示・入力と API 呼び出しを担う（基本設計書 2.3）。

## 前提

- Node.js 22.12 以上（22 LTS 推奨。`.nvmrc` あり）。Tailwind CSS 4.3 と Vitest 5 が require(ESM) を使うため、これより古いと `globals.css` で「require() of ES Module … magic-string」エラーになる。`npm run dev` などの前に自動で確認する
- 接続先APIが起動していること（ローカル既定 http://localhost:5080、VPSは下記）

## ローカル起動

```powershell
cd frontend
Copy-Item .env.example .env.local   # API_ORIGIN=http://localhost:5080
npm install
npm run dev                          # http://localhost:3000
```

ローカル専用デモユーザー（バックエンドの `seed-demo.ps1` で投入）：

| ログインID | パスワード | 画面 |
|---|---|---|
| `inspector1` / `inspector2` / `inspector3` | `Inspector1234!` | 点検担当（`/member`） |
| `admin` | `Admin1234!` | 管理者（`/admin`） |

デモデータの内容はルートの README「テスト用ログイン」を参照。

### API との接続

開発中は Next.js が `/api/v1/*` と `/health/*` を `API_ORIGIN` へ中継する（`next.config.ts` の rewrites）。ブラウザから見て同一オリジンになるため、バックエンドの Cookie 認証と CSRF をそのまま使える。CORS の設定は不要。`API_ORIGIN` を設定しなければ中継しない。同一オリジンでNginxから配信する場合はNginx側で経路を振り分ける。

## VPS APIに接続する場合（動作確認済み）

`frontend/.env.local` の接続先を変更する。既存のファイルがある場合は他の設定を残す。

```dotenv
API_ORIGIN=https://facility-api.oybusin.com
```

```powershell
cd frontend
npm run dev
```

設定変更後はNext.jsを再起動する。ブラウザは `http://localhost:3000` を開き、Next.jsのrewritesを通してVPS APIへ接続する。公開APIのURLをブラウザから直接呼ぶ設定に変えたり、CORSを全面許可したりしない。VPSのCookie/CSRF設定に影響するためフロント公開時には改めてHTTPS・Cookie・写真等を確認する。

VPSデモ環境の見学用アカウントは `admin`／`XAdminAdmin1234!`（MaintenanceManager）。見学者用に公開している値で、ローカルの初期値（`Admin1234!`）とは異なる。2026-12-04に再設定・ロックアウト解除済み。点検担当は `inspector1`～`inspector3`、`inspector9` は無効（ログイン不可）。

2026-12-07：VPS APIを接続先としたフロントエンド動作確認済み。点検予定352件・未着手実績352件・監査ログ352件を一括登録し、予定/実績496件・未紐付け0件、監査352件（全成功）を確認。

ローカルのDB・APIに戻す場合は `API_ORIGIN=http://localhost:5080` に戻してNext.jsを再起動する。テスト/E2EはローカルAPIを対象にし、VPSのデータを変更しない。

## コマンド

| コマンド | 内容 |
|---|---|
| `npm run dev` | 開発サーバー（Turbopack） |
| `npm run build` / `npm start` | 本番ビルド／起動 |
| `npm run lint` | ESLint（eslint-config-next） |
| `npm run typecheck` | TypeScript の型チェック |
| `npm test` | Vitest。関数（API クライアント・異常判定・日付・下書き本文・点検票の項目の検証・予定の点検票の絞り込み・サーバーの項目別エラー）と部品（パスワード表示切替、ページ送り、状態表示、確認ダイアログ、点検項目の入力、画面の振り分け、点検入力〔保存・完了・他端末更新の再読込・開始取消・差戻し〕、写真、ログアウト確認、未保存の移動確認、今日の点検、ログイン、管理者の承認・差戻し、予定の登録・変更、点検票の編集）。テストは対象の隣の `*.test.tsx`、共通の描画補助は `test-utils.tsx` |
| `npm run test:coverage` | 網羅率つきで Vitest を実行（`coverage/index.html` に詳細） |
| `npm run e2e` | Playwright の画面の通しテスト（下記） |

### E2E（`e2e/`）

実際のバックエンド（デモデータ投入済み）に対して、ブラウザで点検の流れを通す。テストごとに専用の設備・予定を API で作るので、デモデータの内容は変わらない（テスト用の工場・設備・点検が増える）。

```powershell
# 初回のみ：ブラウザを入れる
npx playwright install chromium
# バックエンド（http://localhost:5080）と npm run dev を起動した状態で
npm run e2e
```

- 担当者が開始（確認あり）→ 入力（基準外で「異常」表示）→ 完了 → ログアウト確認、管理者が差戻し、担当者が修正・再完了、管理者が承認
- 誤って開始した点検の取消
- ログイン失敗の案内とパスワードの表示切替

フロントが起動していなければ `npm start` で起動する（先に `npm run build` が必要）。失敗したときは `playwright-report/` に画面の記録が残る。

## 構成

```text
frontend/
├── app/
│   ├── layout.tsx / providers.tsx / globals.css   # ルート・TanStack Query・デザイントークン
│   ├── login/                                      # COM-001
│   ├── (member)/member/                            # 点検担当（Inspector）
│   │   ├── page.tsx                                # MEM-101 予定カレンダー＋日別予定
│   │   └── inspections/  page.tsx / [id]/page.tsx  # MEM-102 担当点検一覧 / MEM-103 点検入力
│   └── (admin)/admin/                              # 管理者（MaintenanceManager）
│       ├── page.tsx                                # ADM-201 ダッシュボード
│       ├── inspections/ approvals/ not-started/ abnormal/   # 点検の確認・承認・差戻し
│       ├── schedules/                              # 予定管理
│       ├── equipments/ templates/ operators/       # マスタ
│       └── audit-logs/                             # 操作履歴
├── components/        # シェル（サイドバー／ドロワー）、状態表示、確認／入力ダイアログ、タブ、ページ送り、未保存警告
├── features/          # auth / schedules / inspections / dashboard / admin（一覧・結果表示・承認・マスタ編集）
├── lib/
│   ├── api/           # client.ts（Cookie＋CSRF）、endpoints.ts、types.ts、errors.ts
│   ├── format.ts      # 業務日（Asia/Tokyo）・日付表示
│   ├── judge.ts       # 画面表示用の異常判定・数値入力の解釈・範囲ゲージ
│   ├── status.ts / equipment.ts / labels.ts   # 状態・設備種別・ロール・操作種別などの表示名
├── e2e/               # Playwright（画面の通しテスト）
└── vitest.setup.ts    # 部品テストの共通準備（片付け、<dialog> の補い）
```

単体・部品テストは対象ファイルの隣に `〇〇.test.ts(x)` で置く（例：`components/PasswordInput.tsx` と `components/PasswordInput.test.tsx`）。1つの部品・モジュールに1つのテストファイルとし、テストの無いファイルが一覧で分かるようにする。

## 実装済みの画面

| 画面 | 内容 |
|---|---|
| ログイン | パスワードの表示／非表示の切替。失敗時は共通メッセージ。`?next=` は自サイト内のパスだけ許可 |
| 点検予定（MEM-101） | 月カレンダー（日ごとに残件数）＋選んだ日の点検札。札から「点検を開始（確認あり）／入力を再開／差戻しを修正／結果を見る」。スマートフォンでは当日の点検を先に表示 |
| 担当点検一覧（MEM-102） | 状態・期間で絞り込み、5件ずつのサーバーサイドページング |
| 点検入力（MEM-103） | 入力種別ごとの部品（正常/異常・実施/未実施は大きな2択、数値は基準範囲ゲージ付き、テキスト）、コメント、項目ごとの写真（撮影・追加・削除）、下書き保存、完了（確認ダイアログ）、開始の取消（誤って開始したとき。何も入力・撮影していない初回開始のみ）、差戻し理由の表示、未保存警告 |
| 管理者ダッシュボード（ADM-201） | 当日の進捗（状態別の帯）、承認待ち・期限超過・差戻し中・異常、承認待ちと最近の異常、7日間の推移。1分ごとに更新 |

| 点検実施状況・詳細（ADM-202/203） | 状態・工場・予定日で絞り込み。行から点検詳細（結果・写真・操作履歴） |
| 承認待ち／承認・差戻し（ADM-206/207） | 完了の古い順。詳細で結果を確認して承認（確認ダイアログ）または差戻し（理由500文字まで必須）。他の人が先に処理した場合は最新を読み込むよう案内 |
| 未実施（ADM-205） | 既定は今日までの開始前の点検。期限を過ぎたものが先頭 |
| 異常（ADM-204） | 完了以降の点検の異常項目。測定値と基準、コメント、写真枚数 |
| 予定管理（ADM-210） | 月カレンダー＋日別一覧。予定の追加（設備・点検票・担当・日付）、開始前の予定の変更・取消（理由必須）。同じ設備・同じ日の重複はサーバーの 409 をそのまま表示 |
| 設備台帳（ADM-208） | タブで設備・設置場所・工場。追加・編集、無効化（設備は停止・廃止） |
| 点検票（ADM-209） | 版の一覧。下書きの項目編集（並べ替え・入力種別・基準値・必須）、公開、次の版の作成、使用中の切替 |
| 担当者（ADM-211） | 追加（初期パスワード）、表示名・ロールの変更、パスワード再設定（ロック解除）、有効／無効。自分は無効にできない。保全管理者0人や未完了の点検がある場合はサーバーの理由を表示 |
| 操作履歴（ADM-212） | 期間（既定は直近7日）・操作者・操作・対象・結果で絞り込み、10件ずつ。変更前後の内容を展開表示 |

## 実装上の決まり

- **CSRF**：状態変更の前に `/auth/csrf` でトークンを取得し `X-CSRF-TOKEN` に付ける。ログイン・ログアウト後はトークンを捨てて取り直す。`csrf_invalid` なら1回だけ取り直して再送
- **セッション切れ**：どの API でも 401 を受けたら認証状態を消し、ログイン画面へ戻す（戻り先付き）
- **点検入力の Revision**：下書き保存・写真の追加削除・完了は、そのときの `revision` を送り、返ってきた値で画面を更新する。完了は「未保存の変更があれば先に下書き保存 → その Revision で完了」。409 `stale_revision` は処理を止めて「最新の内容を読み込む」を出す
- **入力中の内容を守る**：詳細を読み直しても、入力途中の値は上書きしない（保存直後と再読込のときだけ反映）。未保存のまま画面内で移動しようとすると確認し、タブを閉じるときはブラウザの警告を出す
- **異常の表示**：画面でもサーバーと同じ規則で即時に表示するが、確定値はサーバーの判定を使う
- **日付**：予定日は `YYYY-MM-DD` の文字列のまま扱い、タイムゾーン変換で前日にずれないようにする。日時は UTC を Asia/Tokyo で表示する
- **写真**：認可付き API（`/api/v1/photos/{id}/content`）から `<img>` で表示する（`next/image` の最適化は使わない）。端末のカメラを直接起動できる（`capture="environment"`）

## デザイン

- アイコン：点検札（配管識別色の帯＋吊り下げ穴）に合格のチェック。`app/icon.svg`（ブラウザのタブ）、`app/favicon.ico`（旧ブラウザ）、`app/apple-icon.png`（iOS のホーム画面）、`app/manifest.ts`（Android のホーム画面に追加したときの名前・色）

- 書体：BIZ UDPGothic（UD 書体。現場の小さな画面でも読み違えにくい）。読み込めない環境では OS の日本語ゴシック
- 色：地は鋼板のような冷たい灰、文字は藍鼠。意味のある色は JIS 安全色（赤＝異常・差戻し、黄＝実施中、緑＝正常・承認）と、設備種別ごとの配管識別色の帯だけに使う
- 状態は色だけで区別せず、記号（○ ◐ ● ↺ ✓ ▲）と文言を併記する
- ボタン・入力欄は最小 44px（手袋でも押せる大きさ）。キーボード操作時はフォーカス枠を表示し、動きを減らす設定を尊重する
