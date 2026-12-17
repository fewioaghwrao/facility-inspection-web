# 設備点検 デスクトップクライアント（Avalonia）

Web 版（Next.js）と同じ ASP.NET Core API に接続する、Windows / macOS / Linux 向けのデスクトップクライアントです。
バックエンドはブラウザ版と同じものを使用しています。

| 項目 | 内容 |
|---|---|
| UI | Avalonia 11.3（Fluent テーマ・コンパイル済みバインディング） |
| ランタイム | .NET 10 |
| 対応 OS | Windows 10/11、macOS 12 以降（Apple シリコン・Intel）、Linux（X11 / Wayland） |
| 接続先 | `appsettings.json` の `Api:BaseUrl`（既定 `https://facility-api.oybusin.com/`） |

WPF ではなく Avalonia にしたのは、同じコードのまま **macOS・Linux でも動かせる**ようにするためです（タブレット・スマートフォンは Web 版を使う前提で、デスクトップのみを対象にしています）。

## 画面

Web 版（`frontend/`）の 24 画面と同じ機能を持ちます。

- **共通**：ログイン、ログアウト確認（未保存の入力があれば警告）
- **点検担当者**：点検予定（月カレンダー＋点検札）、点検入力（項目入力・異常の自動判定・写真・下書き保存・完了・開始の取消）、担当点検一覧
- **保全管理者**：ダッシュボード、点検実施状況、承認待ち、未実施、異常、点検実施詳細／承認・差戻し、予定管理、設備台帳（設備・設置場所・工場）、点検票（版管理・公開）、担当者、操作履歴

デスクトップ版で加えたもの：

- 写真は OS のファイル選択ダイアログから追加し、クリックで拡大表示・ファイルに保存できる
- `Ctrl+S`（macOS は `⌘S`）で下書き保存、`Esc` でダイアログを閉じる
- ウィンドウを閉じるときに未保存の入力を確認し、サーバー側のセッションもログアウトする（共有端末対策）
- ダッシュボードの件数を押すと、その一覧へ移動する

### スクリーンショット

本番 API（`facility-api.oybusin.com`）に接続した Windows での表示です（2026-12-17）。画像は [`docs/images/`](docs/images/) にあります。

<details open>
<summary><b>共通</b>（2枚）</summary>

| | |
|---|---|
| <img src="docs/images/login.png" alt="ログイン" width="420"><br>ログイン | <img src="docs/images/logout-dialog.png" alt="ログアウト確認" width="420"><br>ログアウト確認 |

</details>

<details open>
<summary><b>点検担当者</b>（4枚）</summary>

| | |
|---|---|
| <img src="docs/images/member-schedule.png" alt="点検予定（月カレンダー＋点検札）" width="420"><br>点検予定（月カレンダー＋点検札） | <img src="docs/images/member-start-dialog.png" alt="点検開始の確認" width="420"><br>点検開始の確認 |
| <img src="docs/images/member-inspection-detail.png" alt="点検入力" width="420"><br>点検入力 | <img src="docs/images/member-history.png" alt="担当点検一覧" width="420"><br>担当点検一覧 |

</details>

<details>
<summary><b>保全管理者：ダッシュボード・点検</b>（6枚）</summary>

| | |
|---|---|
| <img src="docs/images/admin-dashboard.png" alt="ダッシュボード" width="420"><br>ダッシュボード | <img src="docs/images/admin-inspections.png" alt="点検実施状況" width="420"><br>点検実施状況 |
| <img src="docs/images/admin-inspection-detail.png" alt="点検実施詳細" width="420"><br>点検実施詳細 | <img src="docs/images/admin-not-started.png" alt="未実施一覧" width="420"><br>未実施一覧 |
| <img src="docs/images/admin-abnormal.png" alt="異常一覧" width="420"><br>異常一覧 | <img src="docs/images/admin-abnormal-detail.png" alt="異常詳細" width="420"><br>異常詳細 |

</details>

<details>
<summary><b>保全管理者：承認</b>（3枚）</summary>

| | |
|---|---|
| <img src="docs/images/admin-approvals.png" alt="承認待ち一覧" width="420"><br>承認待ち一覧 | <img src="docs/images/admin-approval-detail.png" alt="承認・差戻し詳細" width="420"><br>承認・差戻し詳細 |
| <img src="docs/images/admin-approve-dialog.png" alt="承認の確認" width="420"><br>承認の確認 | |

</details>

<details>
<summary><b>保全管理者：予定・マスタ</b>（12枚）</summary>

| | |
|---|---|
| <img src="docs/images/admin-schedules.png" alt="予定管理" width="420"><br>予定管理 | <img src="docs/images/admin-schedule-add.png" alt="予定の追加" width="420"><br>予定の追加 |
| <img src="docs/images/admin-schedule-edit.png" alt="予定の変更" width="420"><br>予定の変更 | <img src="docs/images/admin-equipments.png" alt="設備台帳" width="420"><br>設備台帳 |
| <img src="docs/images/admin-equipment-add.png" alt="設備の追加" width="420"><br>設備の追加 | <img src="docs/images/admin-equipment-edit.png" alt="設備の編集" width="420"><br>設備の編集 |
| <img src="docs/images/admin-templates.png" alt="点検票一覧" width="420"><br>点検票一覧 | <img src="docs/images/admin-template-new.png" alt="点検票の作成" width="420"><br>点検票の作成 |
| <img src="docs/images/admin-template-detail.png" alt="点検票の編集" width="420"><br>点検票の編集 | <img src="docs/images/admin-operators.png" alt="担当者一覧" width="420"><br>担当者一覧 |
| <img src="docs/images/admin-operator-add.png" alt="担当者の追加" width="420"><br>担当者の追加 | <img src="docs/images/admin-audit-logs.png" alt="操作履歴" width="420"><br>操作履歴 |

</details>

画面と ViewModel の対応、設計の詳細は [デスクトップクライアント設計書](../docs/design/FacilityInspection_デスクトップクライアント設計書.md) を参照してください。

## 構成

```text
desktop/
├── src/
│   ├── FacilityInspection.Client/    # UI に依存しない層（外部パッケージなし）
│   │   ├── Api/                      #   API クライアント（Cookie＋CSRF、problem+json）、DTO
│   │   └── Domain/                   #   表示・判定のロジック（frontend/lib・features の移植）
│   └── FacilityInspection.Desktop/   # Avalonia アプリ
│       ├── ViewModels/               #   画面ごとの ViewModel（Member / Admin / Common / Dialogs）
│       ├── Views/                    #   画面（.axaml）
│       ├── Controls/                 #   状態チップ・範囲ゲージ・進捗帯などの部品
│       ├── Infrastructure/           #   MVVM の基盤、設定、OS のファイルダイアログ、差し替え口（Platform.cs）
│       └── Styles/AppStyles.axaml    #   見た目（Web 版の globals.css と同じ色）
├── tests/
│   ├── FacilityInspection.Client.Tests/    # xUnit：API の契約・ロジック・境界値
│   └── FacilityInspection.Desktop.Tests/   # xUnit：ViewModel（画面の流れ）
└── scripts/publish.sh / publish.ps1         # 配布用ビルド
```

Web 版との対応：

| Web 版（frontend/） | デスクトップ版 |
|---|---|
| `lib/api/client.ts`（fetch＋CSRF） | `Client/Api/ApiClient.cs`（HttpClient＋CookieContainer＋CSRF） |
| `lib/api/endpoints.ts`・`types.ts` | `Client/Api/Endpoints.cs`・`Models.cs` |
| `lib/format.ts`・`judge.ts`・`labels.ts`・`status.ts` | `Client/Domain/Format.cs`・`Judge.cs`・`Labels.cs` |
| `features/inspections/values.ts` | `Client/Domain/InspectionValues.cs` |
| `features/admin/masters/templateRows.ts`・`scheduleForm.ts` | `Client/Domain/TemplateRows.cs` |
| TanStack Query（読込・再取得） | `Infrastructure/LoadState`（古い応答で上書きしない・取り消し） |
| `NavigationGuard`（未保存の警告） | `PageViewModel.HasUnsavedChanges`＋`ShellViewModel.NavigateAsync` |

## 認証の仕組み（バックエンドを変えずに動く理由）

- `HttpClient` に `CookieContainer` を持たせ、ログインで発行される `fi.auth` Cookie をメモリ上だけで保持します（ディスクには保存しません。ブラウザの「閉じると消える Cookie」と同じ扱い）。
- 状態を変える要求（POST / PUT / PATCH / DELETE）の前に `GET /api/v1/auth/csrf` でトークンを取得し、`X-CSRF-TOKEN` ヘッダーで送ります。`csrf_invalid` が返ったら1回だけ取り直して再送します。トークンはユーザーに紐づくため、ログイン・ログアウトのたびに捨てます。
- ログイン以外で 401 が返ったら（期限切れ・別端末でのロール変更や無効化）ログイン画面へ戻します。
- 本番は HTTPS（`Secure` Cookie）が前提です。

## 動かす

必要なもの：.NET 10 SDK

```bash
cd desktop
dotnet run --project src/FacilityInspection.Desktop
```

### 接続先（appsettings.json）

接続先は `src/FacilityInspection.Desktop/appsettings.json` で決めます（ログイン画面では変えません）。ビルド・発行すると実行ファイルの横にコピーされるので、配布後もこのファイルを書き換えれば接続先を変えられます。

```json
{
  "Api": {
    "BaseUrl": "https://facility-api.oybusin.com/"
  }
}
```

API は `{BaseUrl}api/v1/...` を呼びます。ファイルがない・値が空のときは `https://facility-api.oybusin.com/` を使います。

最後のログインIDだけを次の場所に保存します（パスワード・Cookie は保存しません）。

| OS | 保存先 |
|---|---|
| Windows | `%APPDATA%\FacilityInspection\settings.json` |
| macOS | `~/Library/Application Support/FacilityInspection/settings.json` |
| Linux | `~/.config/FacilityInspection/settings.json` |

Debug ビルドでは `F12` で Avalonia の開発者ツールが開きます。

## テスト

```bash
cd desktop
dotnet test
```

| プロジェクト | 件数 | 内容 |
|---|---|---|
| Client.Tests | 62（170ケース） | **API の契約**：全エンドポイントのパス・HTTP メソッド・本文・クエリと CSRF の付け方、写真の multipart、追加し忘れの検出<br>**API クライアント**：CSRF の取得と再送、problem+json の解釈、401 の通知、通信エラー<br>**ロジックと境界値**：数値入力の解釈、異常判定（境界値・片側だけの基準）、業務日の切り替わり（日本時間 0 時・年またぎ・うるう日）、下書き本文、点検票の検証、予定フォーム、表示の文言 |
| Desktop.Tests | 120 | **ViewModel**：ログイン・ログアウト・セッション切れ、未保存の確認、点検の開始・入力・下書き保存・完了（未保存なら先に保存）・他端末更新（409）・開始の取消・写真、承認・差戻し、予定の作成・変更・取消、マスタ・点検票・担当者・操作履歴、ページングと絞り込み、読込の追い越し |

ViewModel は Avalonia の UI スレッド・タイマー・画像の読み込み・OS のダイアログに直接触らず、`Infrastructure/Platform.cs` の差し替え口（`IUiThread`・`IUiTimer`・`IImageDecoder`・`IFileDialogs`・`IDialogHost`・`INavigator`）を通します。テストでは偽の API（`HttpMessageHandler`）・偽のダイアログ・手で進めるタイマーに差し替え、画面を出さずに流れを確かめます（`tests/FacilityInspection.Desktop.Tests/TestKit.cs`）。

## 配布用のビルド

.NET ランタイムを同梱した1ファイルの実行形式を作ります。

```bash
./scripts/publish.sh win-x64     # Windows（PowerShell なら ./scripts/publish.ps1）
./scripts/publish.sh osx-arm64   # macOS（Apple シリコン）→ 設備点検.app
./scripts/publish.sh osx-x64     # macOS（Intel）
./scripts/publish.sh linux-x64   # Linux
```

- macOS の `.app` は署名していません。社内配布では初回に右クリック →「開く」で起動するか、配布方法に合わせて署名・公証してください。
- Linux で日本語が表示されない場合は、Noto Sans CJK などの日本語フォントを入れてください（例：`sudo apt install fonts-noto-cjk`）。
