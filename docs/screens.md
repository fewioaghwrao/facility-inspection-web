# 画面一覧

デモ環境（<https://facility-inspection-web.vercel.app>）の画面です。データはすべて架空のデモデータです。

## 共通

### ログイン

ログインIDとパスワード（表示切替あり）

![ログイン](images/screens/login.png)

### ログアウト確認

ログイン者を示し、未保存の入力があれば警告

![ログアウト確認](images/screens/logout-dialog.png)

## 点検担当者

### 今日の点検

カレンダーで日付を選び、その日の割当点検を開始・再開

![今日の点検](images/screens/member-schedule.png)

### 点検開始の確認

誤操作を防ぐ確認ダイアログ

![点検開始の確認](images/screens/member-start-dialog.png)

### 点検入力

項目ごとの入力・異常の自動判定・写真・下書き保存・完了

![点検入力](images/screens/member-inspection-detail.png)

### 担当点検一覧

状態と期間で絞り込み

![担当点検一覧](images/screens/member-history.png)

## 保全管理者

### ダッシュボード

当日の進捗、承認待ち・差戻し・異常、最近の異常

![ダッシュボード](images/screens/admin-dashboard.png)

### 承認待ち一覧

完了した点検を確認して承認・差戻し

![承認待ち一覧](images/screens/admin-approvals.png)

### 承認待ち詳細

結果と操作履歴を見て承認・差戻し（理由必須）

![承認待ち詳細](images/screens/admin-approval-detail.png)

### 異常一覧

基準外・異常の項目を一覧

![異常一覧](images/screens/admin-abnormal.png)

### 異常詳細

異常の項目・コメント・写真

![異常詳細](images/screens/admin-abnormal-detail.png)

### 未実施一覧

期限を過ぎて開始されていない予定

![未実施一覧](images/screens/admin-not-started.png)

### 点検実施状況

全点検を状態・工場・期間で検索

![点検実施状況](images/screens/admin-inspections.png)

### 点検実施詳細

点検の結果と操作履歴

![点検実施詳細](images/screens/admin-inspection-detail.png)

### 予定管理

カレンダーで予定を追加・変更・取消

![予定管理](images/screens/admin-schedules.png)

### 予定追加

設備に合う点検票へ自動で絞り込み

![予定追加](images/screens/admin-schedule-add.png)

### 予定変更

![予定変更](images/screens/admin-schedule-edit.png)

### 設備台帳

設備・設置場所・工場の管理

![設備台帳](images/screens/admin-equipments.png)

### 設備追加

![設備追加](images/screens/admin-equipment-add.png)

### 点検票一覧

版ごとの点検票（下書き・公開・使用中）

![点検票一覧](images/screens/admin-templates.png)

### 点検票の新規作成

![点検票の新規作成](images/screens/admin-template-new.png)

### 点検票の編集

項目の追加・並べ替え・数値の基準、公開

![点検票の編集](images/screens/admin-template-detail.png)

### 担当者

担当者の追加・編集・パスワード再設定・無効化

![担当者](images/screens/admin-operators.png)

### 操作履歴

期間・操作者・操作の種類で絞り込み

![操作履歴](images/screens/admin-audit-logs.png)
