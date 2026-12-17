# Facility Inspection デスクトップクライアント設計書

| 項目 | 内容 |
|---|---|
| 文書ID | FIW-DESKTOP |
| 文書版 | 0.1 |
| 作成日 | 2026-12-18 |
| 更新日 | 2026-12-18 |
| 対象 | `desktop/`（Avalonia デスクトップクライアント） |
| 上位文書 | `FacilityInspection_要件定義書.md` / `FacilityInspection_基本設計書.md` |
| 関連文書 | `FacilityInspection_詳細設計書.md`（API・認証・業務処理の正） / [desktop/README.md](../../desktop/README.md) |
| プラットフォーム | .NET 10 / Avalonia 11.3（Windows・macOS・Linux） |

> 本書は、Web版と同じ ASP.NET Core API に接続するデスクトップクライアントの要件・構成・画面・処理方式・テストを定義する。業務ルール・API・認証・DB は Web版の設計書を正とし、本書はクライアント側の設計と Web版（Next.js）との差分だけを扱う。**バックエンドは変更しない**ことを前提とする。

## 1. 目的・位置付け

### 1.1 目的

- Web版（Next.js）と同じ業務を、Windows・macOS・Linux のデスクトップアプリとしても提供する。
- 同じ API・同じデータを使い、ブラウザ版とデスクトップ版を利用者が選べるようにする。
- WPF ではなく Avalonia を採用し、1つのコードで macOS・Linux にも対応する（WPF との差別化点）。

### 1.2 旧Desktop版との違い

基本設計書 1章の「全面移行」（Avalonia クライアント・ローカル SQLite 依存を Web リポジトリに持ち込まない）は、旧Desktop版の**ローカル DB を持つ単体アプリ**を対象とした方針である。本クライアントは次のとおり別物であり、方針と矛盾しない。

| 観点 | 旧Desktop版（〜2026-08） | 本クライアント |
|---|---|---|
| データ | 端末内の SQLite | 持たない。すべて API（PostgreSQL）を参照・更新 |
| 業務ルール・認可 | クライアント内で実行 | API が実行。クライアントは画面表示用の判定のみ（Web版と同じ） |
| 認証 | 独自の認証サービス | ASP.NET Core Identity の Cookie 認証（Web版と同じ） |
| 写真 | 端末のフォルダ | API 経由でサーバーの写真ストレージへ |
| コード | 旧リポジトリ | 本リポジトリの `desktop/`。旧版の XAML・ViewModel は流用せず新規に作成 |

### 1.3 対象範囲

| 区分 | 内容 |
|---|---|
| 対象 OS | Windows 10/11、macOS 12 以降（Apple シリコン・Intel）、Linux（X11 / Wayland） |
| 対象画面 | Web版の画面一覧（基本設計書 4.1）と同じ 2ロール・全画面 |
| 対象外 | タブレット・スマートフォン（Web版を使う）、オフライン動作、端末内へのデータ保存、自動更新、インストーラー、コード署名 |

## 2. 要件

### 2.1 機能要件

要件定義書 4章（WEB-COM・WEB-MEM・WEB-ADM）の機能をすべて満たす。デスクトップ版で追加・変更する点は次のとおり。

| ID | 機能 | 要件 | Web版との関係 |
|---|---|---|---|
| DSK-001 | 接続先の設定 | 接続先は実行ファイルと同じフォルダの `appsettings.json`（`Api:BaseUrl`）で決める。画面では変更しない。既定は `https://facility-api.oybusin.com/` | 新規（ブラウザ版は同一オリジン） |
| DSK-002 | ログインIDの記憶 | 最後のログインIDだけを利用者ごとの設定ファイルに保存し、次回はパスワード欄から入力できる。パスワード・Cookie は保存しない | 新規 |
| DSK-003 | 終了時の確認とログアウト | ウィンドウを閉じるとき、未保存の入力があれば確認する。閉じるときはサーバー側のセッションもログアウトする（共有端末対策） | WEB-COM-001 の強化 |
| DSK-004 | 写真の追加 | OS のファイル選択ダイアログで JPEG・PNG・WebP を選ぶ。10MB を超えるもの・対応外の形式は送信前に止める | WEB-MEM-008 の置換（カメラ起動はなし） |
| DSK-005 | 写真の拡大・保存 | サムネイルを押すと拡大表示し、ファイルに保存できる | 新規 |
| DSK-006 | キーボード操作 | 点検入力で `Ctrl+S`（macOS は `⌘S`）で下書き保存、`Esc` でダイアログを閉じる | 新規 |
| DSK-007 | ダッシュボードからの移動 | 件数（承認待ち・期限超過・差戻し・異常）を押すと該当の一覧を開く | 新規 |
| DSK-008 | セッション切れ | ログイン以外の要求で 401 が返ったら、理由を示してログイン画面へ戻す | WEB-COM-001 と同じ扱い |

### 2.2 非機能要件

| 分類 | 要求 |
|---|---|
| 互換性 | バックエンド（API・DB・Nginx・設定）を変更せずに動く。API 契約は Web版と同じ |
| セキュリティ | HTTPS 必須（本番の Cookie は Secure）。Cookie はメモリ上だけに持ち、ディスクに書かない。CSRF トークンを状態変更の要求に付ける |
| 可搬性 | 同じソースから Windows・macOS・Linux 向けに発行できる。.NET ランタイムを同梱した自己完結形式で配布できる |
| 表示 | 日本語は OS の UI フォント（BIZ UDPゴシック／游ゴシック、ヒラギノ、Noto Sans CJK）で表示する。色だけで状態を区別しない（記号＋文言） |
| 時刻 | 業務日の判定は端末のタイムゾーンに依存せず `Asia/Tokyo` で行う（Web版と同じ） |
| 保守性 | API クライアントと画面ロジックを UI から分離し、ViewModel を画面なしでテストできる |

## 3. システム構成

### 3.1 構成図

```mermaid
flowchart LR
    B["ブラウザ"] -->|HTTPS| V["Vercel<br/>Next.js"]
    V -->|"rewrites<br/>/api/v1/*"| N["Nginx<br/>（VPS）"]
    D["デスクトップ版<br/>Avalonia（Windows / macOS / Linux）"] -->|"HTTPS<br/>/api/v1/*"| N
    N --> A["ASP.NET Core API"]
    A --> P[("PostgreSQL 16")]
    A --> S[("写真ストレージ")]
```

- デスクトップ版は Vercel を経由せず、API サーバー（`facility-api.oybusin.com`）に直接 HTTPS で接続する。
- Nginx・API の経路と設定は Web版のまま変えない。

### 3.2 スタック

| 区分 | 技術 |
|---|---|
| ランタイム | .NET 10 |
| UI | Avalonia 11.3、Fluent テーマ、コンパイル済みバインディング |
| MVVM | 外部ライブラリを使わない最小実装（`ObservableObject`・`RelayCommand`・`AsyncCommand`） |
| 通信 | `HttpClient`（`SocketsHttpHandler`＋`CookieContainer`）、`System.Text.Json` |
| テスト | xUnit（API クライアント・ロジック・ViewModel） |
| CI | GitHub Actions（`desktop.yml`：Windows・macOS・Linux でビルドとテスト） |

### 3.3 プロジェクト構成

```text
desktop/
├── src/
│   ├── FacilityInspection.Client/     # UI 非依存（外部パッケージなし）
│   │   ├── Api/                       #   ApiClient（Cookie＋CSRF）、Endpoints、DTO、ApiError
│   │   └── Domain/                    #   表示・判定ロジック（Format・Judge・Labels・InspectionValues・TemplateRows）
│   └── FacilityInspection.Desktop/    # Avalonia アプリ
│       ├── ViewModels/                #   Member・Admin・Common・Dialogs、Session・Shell・Login
│       ├── Views/                     #   .axaml（画面・ダイアログ）
│       ├── Controls/                  #   状態チップ・範囲ゲージ・進捗帯・入力欄の枠
│       ├── Infrastructure/            #   MVVM 基盤、LoadState、設定、差し替え口（Platform.cs）
│       ├── Styles/AppStyles.axaml     #   見た目（Web版の globals.css と同じ色）
│       └── appsettings.json           #   接続先
├── tests/
│   ├── FacilityInspection.Client.Tests/
│   └── FacilityInspection.Desktop.Tests/
└── scripts/publish.sh / publish.ps1   # 配布用ビルド
```

`desktop/` は `backend/`・`frontend/` から独立したソリューション（`FacilityInspection.Desktop.slnx`）とし、バックエンドのプロジェクトは参照しない。API の DTO はクライアント側で定義する（API 契約だけに依存する）。

### 3.4 レイヤー責務

| 層 | 責務 | 依存してよいもの |
|---|---|---|
| Client/Api | HTTP 通信、Cookie・CSRF、problem+json の解釈、DTO | .NET 標準ライブラリのみ |
| Client/Domain | 日付・数値の表示、異常判定（表示用）、下書き本文・点検票の検証 | Client/Api の型 |
| ViewModels | 画面の状態と操作、画面遷移、確認ダイアログ | Client、Infrastructure の差し替え口 |
| Views / Controls | 表示とバインディングのみ（業務判断を書かない） | ViewModels、Avalonia |
| Infrastructure | MVVM 基盤、UI スレッド・タイマー・画像・ファイルダイアログの Avalonia 実装 | Avalonia |

## 4. 画面設計

### 4.1 画面一覧

画面 ID は基本設計書 4.1 と共通とする。キャプチャは `desktop/docs/images/` に置く。

| ID | 画面 | ViewModel / View | キャプチャ |
|---|---|---|---|
| COM-001 | ログイン | `LoginViewModel` / `LoginView` | [login.png](../../desktop/docs/images/login.png) |
| COM-002 | ログアウト確認 | `LogoutDialogViewModel` / `LogoutDialogView` | [logout-dialog.png](../../desktop/docs/images/logout-dialog.png) |
| MEM-101 | 点検予定（月カレンダー＋点検札） | `MemberHomeViewModel` / `MemberHomeView` | [member-schedule.png](../../desktop/docs/images/member-schedule.png) |
| MEM-101 | 点検開始の確認 | `ConfirmDialogViewModel` | [member-start-dialog.png](../../desktop/docs/images/member-start-dialog.png) |
| MEM-102 | 担当点検一覧 | `MemberInspectionsViewModel` / `MemberInspectionsView` | [member-history.png](../../desktop/docs/images/member-history.png) |
| MEM-103 | 点検入力 | `InspectionEntryViewModel`・`ResultEditorViewModel` / `InspectionEntryView`・`ResultEditorView` | [member-inspection-detail.png](../../desktop/docs/images/member-inspection-detail.png) |
| ADM-201 | 管理者ダッシュボード | `DashboardViewModel` / `DashboardView` | [admin-dashboard.png](../../desktop/docs/images/admin-dashboard.png) |
| ADM-202 | 点検実施状況 | `InspectionWorklistViewModel`（All） / `InspectionWorklistView` | [admin-inspections.png](../../desktop/docs/images/admin-inspections.png) |
| ADM-203 | 点検実施詳細 | `InspectionReviewViewModel` / `InspectionReviewView` | [admin-inspection-detail.png](../../desktop/docs/images/admin-inspection-detail.png) |
| ADM-204 | 異常一覧・異常詳細 | `AbnormalListViewModel` / `AbnormalListView`（詳細は ADM-203 と共通） | [admin-abnormal.png](../../desktop/docs/images/admin-abnormal.png)・[admin-abnormal-detail.png](../../desktop/docs/images/admin-abnormal-detail.png) |
| ADM-205 | 未実施一覧 | `InspectionWorklistViewModel`（NotStarted） | [admin-not-started.png](../../desktop/docs/images/admin-not-started.png) |
| ADM-206 | 承認待ち一覧 | `InspectionWorklistViewModel`（Approvals） | [admin-approvals.png](../../desktop/docs/images/admin-approvals.png) |
| ADM-207 | 承認・差戻し詳細 | `InspectionReviewViewModel`・`ReturnDialogViewModel` | [admin-approval-detail.png](../../desktop/docs/images/admin-approval-detail.png)・[admin-approve-dialog.png](../../desktop/docs/images/admin-approve-dialog.png) |
| ADM-208 | 設備台帳（設備・設置場所・工場） | `EquipmentLedgerViewModel`（3タブ）・`EquipmentDialogViewModel` ほか | [admin-equipments.png](../../desktop/docs/images/admin-equipments.png)・[admin-equipment-add.png](../../desktop/docs/images/admin-equipment-add.png)・[admin-equipment-edit.png](../../desktop/docs/images/admin-equipment-edit.png) |
| ADM-209 | 点検票（一覧・作成・編集） | `TemplatesViewModel`・`CreateTemplateDialogViewModel`・`TemplateEditorViewModel` | [admin-templates.png](../../desktop/docs/images/admin-templates.png)・[admin-template-new.png](../../desktop/docs/images/admin-template-new.png)・[admin-template-detail.png](../../desktop/docs/images/admin-template-detail.png) |
| ADM-210 | 予定管理（追加・変更・取消） | `SchedulesViewModel`・`ScheduleFormDialogViewModel`・`CancelScheduleDialogViewModel` | [admin-schedules.png](../../desktop/docs/images/admin-schedules.png)・[admin-schedule-add.png](../../desktop/docs/images/admin-schedule-add.png)・[admin-schedule-edit.png](../../desktop/docs/images/admin-schedule-edit.png) |
| ADM-211 | 担当者（一覧・追加・編集・パスワード再設定） | `OperatorsViewModel`・`Operator*DialogViewModel` | [admin-operators.png](../../desktop/docs/images/admin-operators.png)・[admin-operator-add.png](../../desktop/docs/images/admin-operator-add.png) |
| ADM-212 | 操作履歴 | `AuditLogsViewModel` / `AuditLogsView` | [admin-audit-logs.png](../../desktop/docs/images/admin-audit-logs.png) |

### 4.2 画面遷移

画面遷移は基本設計書 4.2 と同じ。ブラウザの URL の代わりに `ShellViewModel.NavigateAsync` で画面（ViewModel）を切り替える。詳細画面から一覧へは「‹ ～へ戻る」で戻り、開いた元（承認待ち・点検実施状況・異常・ダッシュボード）に応じて戻り先と選択中のメニューを変える。

```mermaid
flowchart TD
    L[ログイン] --> M{ロール}
    M -->|Inspector| A[点検担当者シェル]
    M -->|MaintenanceManager| B[管理者シェル]
    M -->|ロールなし| L
    A --> A1[点検予定] --> A3[点検入力]
    A --> A2[担当点検一覧] --> A3
    B --> B1[ダッシュボード]
    B1 -->|件数・行を押す| B2
    B --> B2[実施状況 / 承認待ち / 未実施 / 異常] --> B5[点検詳細・承認・差戻し]
    B --> B4[予定管理 / 設備台帳 / 点検票 / 担当者 / 操作履歴]
    A & B -->|401・ログアウト| L
```

### 4.3 共通UI

- **シェル**：左に固定のサイドバー（幅 240px、メニュー・ログイン者・接続先・ログアウト）、右に画面。デスクトップ専用のためドロワー形式は持たない。
- **ダイアログ**：別ウィンドウではなく、ウィンドウ内に重ねて表示する（macOS・Linux でもフォーカスや最前面の扱いを OS に左右されないため）。背景を押しても閉じない。`Esc` で閉じる（送信中は閉じない）。入力エラーはダイアログ内に出し、項目別のエラーは各入力欄の下に出す。
- **状態表示**：初回の読込中は大きく、表示済みの内容の更新中は「更新中…」と小さく出す。エラーは再読み込みボタン付きで出す。空のときは「～はありません」と出す。
- **未保存の確認**：点検入力・点検票の下書きで未保存の入力があるとき、画面移動・ログアウト・ウィンドウを閉じる操作の前に確認する。
- **見た目**：色・角丸・状態チップ・点検札（配管識別色の帯）は Web版の `globals.css` と同じ値にする。ボタン・入力欄の高さは 40px 以上。
- **ページング・絞り込み**：Web版と同じ既定件数（一覧 5件、マスタ 20件、操作履歴 10件）。絞り込みを変えたら 1ページ目に戻す。文字の検索は入力が止まって 300ms 後に行う。

## 5. 認証・セッション

### 5.1 認証方式

Web版の Cookie 認証（詳細設計書 10.2）をそのまま使う。

1. ログイン前に `GET /api/v1/auth/csrf` で CSRF トークンを取得する。
2. `POST /api/v1/auth/login`（`X-CSRF-TOKEN` 付き）で `fi.auth` Cookie を受け取る。Cookie は `CookieContainer`（メモリ）だけに保持する。
3. トークンはユーザーに紐づくため、ログイン・ログアウトの前後で捨てて取り直す。
4. 状態変更（POST・PUT・PATCH・DELETE）には必ず `X-CSRF-TOKEN` を付ける。`csrf_invalid` が返ったら1回だけ取り直して再送する（写真の multipart も本文を作り直して再送する）。
5. ロールのない担当者はログイン直後にログアウトし、ログイン画面で理由を示す。

### 5.2 セッション切れ・ログアウト

| 事象 | クライアントの動作 |
|---|---|
| ログイン以外で 401 | ログイン画面へ戻し「ログインの有効期限が切れたか、別の操作でログアウトされました」と示す。開いていたダイアログは閉じる |
| ログアウト | 確認後に `POST /auth/logout`。サーバーに届かなくても端末側の Cookie は破棄する |
| ウィンドウを閉じる | 未保存の確認の後、`POST /auth/logout` を最大 2秒待ってから終了する |

### 5.3 認可

認可の正は API（詳細設計書 10.3）。クライアントはロールに応じてメニューを切り替えるだけで、権限のない操作は API の 403 で止まる。

## 6. 業務処理方式

業務の流れは基本設計書 6章と同じ。クライアント側の要点は次のとおり。

| 処理 | 方式 |
|---|---|
| 点検の開始・再開 | 未実施の開始だけ確認ダイアログを出す。`POST /schedules/{id}/start` の応答（点検詳細）で入力画面を開き、取り直さない |
| 下書き保存 | 全項目のスナップショットを `expectedRevision` 付きで送る。数値として読めない入力は送信前に止める。保存後は詳細を取り直して新しい Revision を持つ |
| 完了 | 未保存の入力があれば先に下書き保存し、その応答の Revision で完了する（保存に失敗したら完了しない） |
| 他の端末での更新（409） | 自動で上書きせず「最新の内容を読み込む」ボタン付きで知らせる。押すと入力を破棄して取り直す |
| 写真 | 追加・削除はその場で保存され Revision が進む。その後は詳細を取り直すが、他の項目の未保存の入力は保持する。画像は認可付きの `GET /photos/{id}/content` から Cookie 付きで取得し、最大 80枚をメモリにキャッシュする |
| 承認・差戻し | 表示時の Revision を送る。409（他の管理者が先に処理）は再読込を促す。差戻し理由の入力エラー（422）はダイアログ内に出す |
| 一覧の読込 | 新しい読込を始めたら前の要求を取り消し、古い応答で上書きしない（`LoadState`） |
| 二重送信の防止 | 実行中のコマンドは押せない（`AsyncCommand`）。更新系の操作中は画面のボタンも止める |

## 7. 詳細設計

### 7.1 主要クラス

| クラス | 責務 |
|---|---|
| `ApiClient` | `HttpClient` の保持、CSRF の取得・再送、problem+json → `ApiError`、401 で `SessionExpired` を通知。エンドポイントは `AuthApi`・`ScheduleApi`・`InspectionApi` など11群に分ける |
| `ApiError` / `ErrorMessages` | `status`・`code`・`detail`・項目別エラーを保持。表示文言はサーバーの `detail` を優先し、なければ `code` から決める（Web版の `errors.ts` と同じ） |
| `MainWindowViewModel` | ログイン画面とシェルの切り替え、ダイアログの重ね表示（`IDialogHost`）、セッション切れの処理 |
| `Session` | ログイン中の文脈（API・ログイン者・業務日の今日・選択肢のキャッシュ 60秒・写真キャッシュ）。ログアウトで破棄 |
| `ShellViewModel` | メニュー、画面遷移と未保存の確認（`INavigator`）、ログアウト |
| `PageViewModel` | 画面の基底。お知らせ、更新中の状態、`HasUnsavedChanges`、表示・離脱時の処理 |
| `LoadState` | 読込中・エラー・初回か更新か、要求の取り消しと追い越しの防止 |
| `FormDialogViewModel` | 入力ダイアログの基底。送信中は閉じない、サーバーの項目別エラーを `～Error` プロパティに配る |

### 7.2 差し替え口（`Infrastructure/Platform.cs`）

ViewModel は Avalonia や OS の機能に直接触らず、次のインターフェースを通す。アプリでは Avalonia の実装を使い、テストでは偽物に差し替える。

| インターフェース | アプリでの実装 | テストでの実装 |
|---|---|---|
| `IUiThread` | `Dispatcher.UIThread` | その場で実行 |
| `IUiTimer`（自動更新・入力待ち） | `DispatcherTimer` | 手で進めるタイマー |
| `IImageDecoder` | `Bitmap`（サムネイルは幅 240px に縮小） | 画像を作らない |
| `IFileDialogs` | `StorageProvider`（OS 標準のダイアログ） | 選ぶファイルを指定 |
| `IDialogHost` | `MainWindowViewModel` | 決めた答えで閉じる |
| `INavigator` | `ShellViewModel` | 遷移先を記録 |

### 7.3 Web版との対応

| Web版（`frontend/`） | デスクトップ版 |
|---|---|
| `lib/api/client.ts`（fetch＋CSRF） | `Client/Api/ApiClient.cs` |
| `lib/api/endpoints.ts`・`types.ts` | `Client/Api/Endpoints.cs`・`Models.cs` |
| `lib/format.ts`・`judge.ts`・`labels.ts`・`status.ts`・`equipment.ts` | `Client/Domain/Format.cs`・`Judge.cs`・`Labels.cs`、`Controls/Controls.cs`（識別色） |
| `features/inspections/values.ts` | `Client/Domain/InspectionValues.cs` |
| `features/admin/masters/templateRows.ts`・`scheduleForm.ts` | `Client/Domain/TemplateRows.cs` |
| TanStack Query（読込・再取得） | `LoadState` |
| `NavigationGuard`（未保存の警告） | `PageViewModel.HasUnsavedChanges`＋`ShellViewModel.NavigateAsync` |
| `ConfirmDialog`・`FormDialog` | `ConfirmDialogViewModel`・`FormDialogViewModel`（ウィンドウ内に重ねて表示） |
| `app/(member)`・`app/(admin)` のページ | `ViewModels/Member`・`ViewModels/Admin` |

## 8. 設定・配布

### 8.1 設定

| ファイル | 場所 | 内容 |
|---|---|---|
| `appsettings.json` | 実行ファイルと同じフォルダ | `Api:BaseUrl`（接続先）。ビルド・発行時に出力へコピーし、1ファイル発行でも別ファイルとして置く（配布後に書き換え可能） |
| `settings.json` | Windows `%APPDATA%\FacilityInspection`、macOS `~/Library/Application Support/FacilityInspection`、Linux `~/.config/FacilityInspection` | 最後のログインIDのみ |

`appsettings.json` がない・値が空のときは既定の接続先を使う。読めないときは理由をログイン画面に出し、既定の接続先で続ける。

### 8.2 配布

| 対象 | 方法 |
|---|---|
| Windows | `scripts/publish.ps1`（または `publish.sh win-x64`）で .NET 同梱の1ファイル実行形式 |
| macOS | `scripts/publish.sh osx-arm64`／`osx-x64` で `設備点検.app` を作成。署名・公証はしていない（初回は右クリック →「開く」） |
| Linux | `scripts/publish.sh linux-x64`。日本語フォント（例：`fonts-noto-cjk`）が必要 |

## 9. テスト

### 9.1 構成

| プロジェクト | 件数 | 観点 |
|---|---|---|
| `FacilityInspection.Client.Tests` | 62（170ケース） | **API の契約**：全エンドポイントのパス・HTTP メソッド・本文・クエリ、CSRF の付け方、写真の multipart、表にない API の検出。**API クライアント**：CSRF の再送、problem+json、401、通信エラー。**ロジックと境界値**：数値入力、異常判定、業務日の切り替わり（日本時間 0時・年またぎ・うるう日）、下書き本文、点検票の検証 |
| `FacilityInspection.Desktop.Tests` | 120 | **ViewModel**：ログイン・ログアウト・セッション切れ、未保存の確認、点検の開始・入力・下書き保存・完了・409・開始の取消・写真、承認・差戻し、予定・マスタ・点検票・担当者・操作履歴、ページングと絞り込み、読込の追い越し |

### 9.2 方式

- ViewModel のテストは、偽の API（`HttpMessageHandler`）・偽のダイアログ・手で進めるタイマーを使い、画面を出さずに実行する（`tests/FacilityInspection.Desktop.Tests/TestKit.cs`）。
- 差し替え口が静的な設定のため、ViewModel のテストは並列実行しない。
- テストが不具合を検出できることを、処理をわざと壊して確かめた（「完了の前に未保存分を保存する」順序、検索の入力待ち）。
- CI（`.github/workflows/desktop.yml`）は `desktop/` の変更時に Windows・macOS・Linux でビルドとテストを行う。

### 9.3 画面の確認

自動テストの対象外である表示・操作感は、本番 API（`facility-api.oybusin.com`）に接続して全画面を目視で確認した（2026-12-17、4.1 のキャプチャ）。

## 10. 制約・既知の事項

| 項目 | 内容 |
|---|---|
| オフライン | 対象外。通信できないときはエラーを示し、入力は画面上に残す（保存はされない） |
| 写真の撮影 | カメラは起動しない。撮影済みのファイルを選んで追加する |
| macOS の署名 | 署名・公証をしていないため、配布方法に合わせて別途行う |
| .NET SDK | `global.json` は 10.0.100 以上を指定し、新しいメジャー版（11 など）での実行も許す（`rollForward: latestMajor`） |
| Avalonia の版 | 11.3 系に固定。更新するときは `Avalonia.*` をすべて同じ版にそろえる |

## 11. 確定事項・保留事項と変更履歴

| 種別 | 項目 | 方針 |
|---|---|---|
| 確定 | バックエンド | 変更しない。Web版と同じ API・認証・データを使う |
| 確定 | 対象 | デスクトップ（Windows・macOS・Linux）のみ。タブレット・スマートフォンは Web版 |
| 確定 | 接続先 | `appsettings.json` で固定し、画面では変えない |
| 確定 | 資格情報 | パスワード・Cookie を端末に保存しない |
| 保留 | 自動更新・インストーラー | 配布の人数・方法が決まってから検討 |
| 保留 | macOS の署名・公証 | 社外配布する場合に対応 |

| 版 | 日付 | 更新内容 |
|---|---|---|
| 0.1 | 2026-12-18 | 新規作成：目的・要件（DSK-001〜008）、構成、画面一覧とキャプチャ、認証・業務処理方式、差し替え口、設定・配布、テスト |
