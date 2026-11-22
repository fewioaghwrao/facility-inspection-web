# Frontend（Next.js 16 / TypeScript）

設備点検 Web の画面。業務ルールと認可はバックエンド（ASP.NET Core API）が持ち、画面は表示・入力と API 呼び出しを担う（基本設計書 2.3）。

## 前提

- Node.js 22.12 以上（22 LTS 推奨。`.nvmrc` あり）。Tailwind CSS 4.3 と Vitest 5 が require(ESM) を使うため、これより古いと `globals.css` で「require() of ES Module … magic-string」エラーになる。`npm run dev` などの前に自動で確認する
- バックエンドがローカルで起動していること（`backend/README.md`。既定 http://localhost:5080）

## ローカル起動

```powershell
cd frontend
Copy-Item .env.example .env.local   # API_ORIGIN=http://localhost:5080
npm install
npm run dev                          # http://localhost:3000
```

デモユーザー（バックエンドの `seed-demo.ps1` で投入）：

| ログインID | 画面 |
|---|---|
| `inspector1` / `inspector2` | 点検担当（`/member`） |
| `admin` | 管理者（`/admin`） |

パスワードは `demo-pass-2026`。

### API との接続

開発中は Next.js が `/api/v1/*` と `/health/*` を `API_ORIGIN` へ中継する（`next.config.ts` の rewrites）。ブラウザから見て同一オリジンになるため、バックエンドの Cookie 認証と CSRF をそのまま使える。CORS の設定は不要。本番は Nginx が同じ経路を振り分ける想定で、`API_ORIGIN` を設定しなければ中継しない。

## コマンド

| コマンド | 内容 |
|---|---|
| `npm run dev` | 開発サーバー（Turbopack） |
| `npm run build` / `npm start` | 本番ビルド／起動 |
| `npm run lint` | ESLint（eslint-config-next） |
| `npm run typecheck` | TypeScript の型チェック |
| `npm test` | Vitest（API クライアント・異常判定・日付・下書き本文の単体テスト） |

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
│       └── page.tsx                                # ADM-201 ダッシュボード
├── components/        # シェル（サイドバー／ドロワー）、状態表示、確認ダイアログ、ページ送り、未保存警告
├── features/          # auth / schedules / inspections / dashboard
├── lib/
│   ├── api/           # client.ts（Cookie＋CSRF）、endpoints.ts、types.ts、errors.ts
│   ├── format.ts      # 業務日（Asia/Tokyo）・日付表示
│   ├── judge.ts       # 画面表示用の異常判定・数値入力の解釈・範囲ゲージ
│   ├── status.ts / equipment.ts
└── tests/             # Vitest
```

## 実装済みの画面

| 画面 | 内容 |
|---|---|
| ログイン | 失敗時は共通メッセージ。`?next=` は自サイト内のパスだけ許可 |
| 点検予定（MEM-101） | 月カレンダー（日ごとに残件数）＋選んだ日の点検札。札から「点検を開始／入力を再開／差戻しを修正／結果を見る」。スマートフォンでは当日の点検を先に表示 |
| 担当点検一覧（MEM-102） | 状態・期間で絞り込み、5件ずつのサーバーサイドページング |
| 点検入力（MEM-103） | 入力種別ごとの部品（正常/異常・実施/未実施は大きな2択、数値は基準範囲ゲージ付き、テキスト）、コメント、項目ごとの写真（撮影・追加・削除）、下書き保存、完了（確認ダイアログ）、差戻し理由の表示、未保存警告 |
| 管理者ダッシュボード（ADM-201） | 当日の進捗（状態別の帯）、承認待ち・期限超過・差戻し中・異常、承認待ちと最近の異常、7日間の推移。1分ごとに更新 |

管理者メニューの他の項目は「準備中」と表示している（次の段階で実装）。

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
