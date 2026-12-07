# Facility Inspection: VPS構築・運用手順

2026-12-07更新 / ConoHa 4GB・4 vCPU / Ubuntu 24.04 LTS。既存Invoice・FAQを維持し、Facilityのバックエンドと専用PostgreSQL 16を配備済み。公開APIは <https://facility-api.oybusin.com>。ローカルNext.jsから接続して動作確認済み（フロント公開先は未決定）。

## 1. ローカル作業

リポジトリの `feature/vps-deployment`（2026-12-07時点のSQL導入コミット `1b2121b`）を使用する。変更はGitで管理し、VPSは `git pull --ff-only` で反映。ソース更新時に `git diff`、`dotnet test`、必要に応じてDockerビルドを実施。秘密情報はGitにコミットしない。

以下の初期構築コマンドは新規構築時のみ実行する。既存稼働環境の.env、DB Volume、写真、キーを上書き・削除しない。

## 2. VPS準備

ConoHaにリポジトリを配置（秘密鍵やトークンをZIPに含めない）。`deploy/vps` に移動する。

```bash
umask 077
cp .env.example .env
chmod 600 .env
# 以下を4回実行して異なるパスワードを.envの4項目に入力
openssl rand -hex 32
# Nginxの現在IPを FACILITY_PROXY_IP に設定
 docker inspect -f '{{(index .NetworkSettings.Networks "invoice-management-system-lite_invoice-network").IPAddress}}' invoice-system-nginx
nano .env
sudo install -d -o deploy -g 1654 -m 2770 /home/deploy/data/facility-inspection/photos
sudo install -d -o deploy -g 1654 -m 2750 /home/deploy/data/facility-inspection/backup-status
chmod +x initdb/01-roles.sh
# 値は画面表示しない
 docker compose -f compose.prod.yml config --quiet
```

`.env` のデータルート変更時はディレクトリ作成先も変更。DBポートはloopbackのみ。APIは既存の共有ネットワークに参加するので、Invoice DB等へのネットワーク上の分離は完全ではない。将来はプロキシ専用の外部ネットワークへ移行するとよりよい。NginxのIPが変われば.envを更新してAPIを再作成する。信頼するIPを全ネットワークに広げない。

## 3. DB、Migration、初期データ、API

```bash
docker compose -f compose.prod.yml up -d db
# healthy を確認後
bash scripts/migrate.sh
# デモデータが必要な場合だけ。公開用の初期パスワードを使わない。
read -rsp 'Manager password: ' DemoSeed__ManagerPassword; echo
read -rsp 'Inspector password: ' DemoSeed__InspectorPassword; echo
export DemoSeed__ManagerPassword DemoSeed__InspectorPassword
docker compose -f compose.prod.yml run --rm --build -e DemoSeed__Enabled=true -e DemoSeed__ManagerPassword -e DemoSeed__InspectorPassword api --seed-demo
unset DemoSeed__ManagerPassword DemoSeed__InspectorPassword
docker compose -f compose.prod.yml up -d --build api
docker compose -f compose.prod.yml ps
```

各ステップの成功確認後に次へ。既存DBのデータは移行しない。再Migration時は先にバックアップしFacility API停止、直接書き込みも停止。initdbは空Volume時のみ実行。A5M2の権限はpost-migrate.sqlで明示的に付与する。日常のDB操作は限定されたマスター・予定等の参照とデモデータ追加に限定する。期間一括登録は5.1のファンクションを必ず使用し、状態遷移や写真登録はAPIで実施。直接SQLによるマスター追加はAPIの検証・監査を迂回する点に注意する。

## 4. Nginx / DNS / TLS（初期構築・変更時）

確定ホストは `facility-api.oybusin.com`。Aレコード（163.44.124.217）を権威DNS ns-rs1/ns-rs2.gmoserver.jpへ追加済み。VPSへの名前解決確認済み。AAAAは実際にIPv6で到達可能な場合に設定。現在の既存Nginxの設定は以下。

`/home/deploy/apps/Invoice-management-system-lite/deploy/nginx/default.conf`

既存ファイルを別名でバックアップしてから `nginx/facility-http.conf` の内容を末尾に追記する。既存の4つのserverブロックは残す。ファイル単体のbind mountなので、エディタの原子的な置換ではコンテナ内が古いinodeを参照する場合がある。候補ファイルを作り差分を確認した後、ホスト上の既存ファイルに `cat candidate.conf > default.conf` で同じinodeのまま書く。保存後にコンテナ内の設定を確認する。

```bash
docker exec invoice-system-nginx nginx -t
# 成功時のみ
docker exec invoice-system-nginx nginx -s reload
sudo certbot certonly --webroot -w /home/deploy/apps/Invoice-management-system-lite/deploy/certbot/www -d facility-api.oybusin.com
```

証明書発行成功後、Facility用HTTPブロックだけを `nginx/facility-https.conf` の2ブロックに置換し、再度 nginx -t と reload。失敗時はバックアップから同一inodeへの書き戻しをして再検証。Invoice側のGit管理ファイルにも変更を反映する。既存Nginxの再作成・停止は不要。

```bash
curl -fsS https://facility-api.oybusin.com/health/live
curl -fsS https://facility-api.oybusin.com/health/ready
curl -fsS https://api.oybusin.com/health
curl -fsS https://faq-api.oybusin.com/health
```

2026-12-04：HTTP 301、HTTPS live/ready 200、既存Invoice/FAQ 200、certbot.timer稼働、reload hook（`reload-nginx.sh`）確認済み。以下の更新試験も成功済み。

```bash
sudo certbot renew --cert-name facility-api.oybusin.com --dry-run --run-deploy-hooks
```
新規DBポートをUFWやConoHaのセキュリティグループで公開しない。

## 5. A5M2

Windows PowerShell:

```powershell
ssh -i "$HOME\.ssh\id_ed25519_conoha" -o ExitOnForwardFailure=yes -N -L 127.0.0.1:15433:127.0.0.1:5433 deploy@163.44.124.217
```

A5M2: PostgreSQL / 127.0.0.1 / 15433 / facility_inspection_db / facility_maintenance / .envで生成した専用パスワード。まずSELECTを確認。新規マスターのID・外部キー・制約は詳細設計に従う。ロールの権限にないテーブルは操作しない。

### 5.1 A5M2点検予定一括登録（導入・検証済み）

新規環境でファンクションを導入する場合はVPS上で次を実行する。現環境では2026-12-07に導入済み。テストSQLは対象期間が空の初回登録前専用であり、登録済みの現環境にそのまま再実行しない。

```bash
cd ~/apps/facility-inspection-web/deploy/vps
docker compose -f compose.prod.yml exec -T db \
  psql -X -v ON_ERROR_STOP=1 -U postgres -d facility_inspection_db \
  < sql/bulk-create-inspection-schedules.sql

# 初回本登録前のみ：3表追加・異常系・重複防止・ROLLBACK
docker compose -f compose.prod.yml exec -T db \
  psql -X -v ON_ERROR_STOP=1 -U postgres -d facility_inspection_db \
  < sql/test-bulk-inspection-schedules.sql
```

A5M2の `facility_maintenance` にて事前確認を実行する。下記は2026-12-07に実行した履歴（現在は登録済みなので、期待件数352のまま再実行すると拒否される）。

```sql
-- 事前確認（dry run）
SELECT * FROM public.bulk_create_inspection_schedules(
    DATE '2026-12-18', DATE '2027-03-31', true, 352
);

-- 本登録（期待件数指定必須）
SELECT * FROM public.bulk_create_inspection_schedules(
    DATE '2026-12-18', DATE '2027-03-31', false, 352
);
```

将来の追加はJSTの当日以降・最大366日を指定してdry runし、pending_countを確認後、本登録でその期待件数を指定する。登録時は他の予定・マスター更新を停止。自動コミットOFFなら確認後COMMITする。取消済み含む既存設備・日付は再登録されない。祝日除外は行わない。担当者・設備・点検票の変更がある場合はファンクション内の固定ルールを見直す。

```sql
SELECT COUNT(*) AS total_schedules, COUNT(i.id) AS linked_inspections,
       COUNT(*) FILTER (WHERE i.id IS NULL) AS missing_inspections
FROM inspection_schedules s
LEFT JOIN inspections i ON i.inspection_schedule_id = s.id;
```

監査確認はVPS上でpostgresを使用（保守ロールには直接参照権限なし）。

```bash
docker compose -f compose.prod.yml exec -T db psql -X -U postgres -d facility_inspection_db -c "
SELECT correlation_id, COUNT(*) AS audit_count,
       COUNT(DISTINCT entity_id) AS schedule_count,
       BOOL_AND(succeeded) AS all_succeeded,
       MIN(occurred_at_utc) AT TIME ZONE 'Asia/Tokyo' AS created_at_jst
FROM audit_logs WHERE correlation_id LIKE 'bulk-schedules-%'
GROUP BY correlation_id ORDER BY MIN(occurred_at_utc) DESC;"
```

**2026-12-07実績**：ROLLBACKテストは全PASS、144件に復帰。本登録07:20:48 JST、352件（2026-12:48、2027-01:100、02:96、03:108）、総予定496・総実績496・未紐付け0、監査352・対象352・全成功。フロント動作確認済み。直接INSERT権限の見直しとpost-migrate.sqlへの反映は未実施。実施する場合は後方互換性とMigration再適用時の権限を確認する。

## 6. 写真とバックアップ

写真はAPI経由で登録。ホストの `/home/deploy/data/facility-inspection/photos` に永続化。activeに手動配置するだけでは写真情報は登録されない。APIにはバックアップ状態のmanifestだけを読み取り専用でマウントする（Web管理画面は設けない）。

メンテナンス時間帯にA5M2を含むすべての書込みを停止する。`bash scripts/backup.sh --maintenance-window` はFacility APIを一時停止し、DBダンプ・Ready写真・manifestを取得・検証し、APIを再起動する。DBロール（pg_dumpallのglobals）とData Protectionキー（永続Volumeの /app/keys）は、同じ停止期間中に別途取得する。現行backup.sh単体にはこの2種類の取得は含まれない。統合手順・自動化は今後整備する。

2026-12-07の初回バックアップ（登録前、セットID `20261206T213501Z`）は下記を取得済み。

| ファイル | 内容 |
|---|---|
| db.dump | PostgreSQLカスタム形式ダンプ |
| db-globals.sql | DBロール等（機密情報を含む） |
| auth-keys.tar | ASP.NET Core Data Protectionキー（機密情報を含む） |
| photos.zip / photos-manifest.csv | Ready写真20枚・ファイル照合一覧 |
| manifest.json / SHA256SUMS | バックアップ記録・全6ファイルSHA-256 |

出力：`~/backups/facility-inspection/<セットID>/`、Windows退避先：`$HOME\VPS-backups\facility-inspection\<セットID>`。VPS側とWindows側のハッシュ照合はいずれも全OK、再起動後3アプリのhealth正常を確認。登録後セットは未取得。暗号化してアクセス制限し、Gitや公開クラウドに置かない。DBロールのバックアップにはパスワードハッシュ、認証キーにはCookie保護に必要な情報が含まれ得る。

復元は隔離環境で行い、DB・ロール・ファンクション・写真・認証キー・ログイン・点検を検証する。稼働DBへ自動復元しない。自動バックアップ、保持世代・暗号化、RPO/RTO、復元試験は次段階。

## 7. フロント接続・認証確認

`frontend/.env.local` に以下を設定してNext.jsを再起動する。

```dotenv
API_ORIGIN=https://facility-api.oybusin.com
```

ブラウザはローカルNext.js（http://localhost:3000）を開く。相対経路のAPIアクセスをrewritesでHTTPSのVPS APIへ中継し、ブラウザ上の同一オリジンを維持する。VPSにフロント自体は未配備。

| ログインID | 用途・状態 |
|---|---|
| admin | MaintenanceManager。パスワード `XAdminAdmin1234!`（見学者用に公開）。2026-12-04にパスワード再設定・ロック解除済み |
| inspector1～3 | Inspector、各担当設備 |
| inspector9 | 無効、ログイン不可 |

ローカル初期値（`Admin1234!` 等）とVPSのパスワードは異なる。VPSではロックアウト設定（5回失敗、15分）を維持する。見学者が admin でパスワード変更・データ改変・ロックアウトを起こした場合は、管理者パスワードの再設定またはバックアップからの復元で初期状態へ戻す。公開する admin のパスワード以外（点検担当・DBロール・.env）はGit・ログに記載しない。

## 8. 実施状況（2026-12-07）

- [x] 2GB→4GB増強、OSメンテナンス後にInvoice/FAQ動確
- [x] Dockerビルド、Migration、初期Seed、API・DB稼働
- [x] DNS、HTTPS、certbot更新dry-run、既存サービスの正常性
- [x] VPS API接続によるフロントログイン・一括登録後の画面動作確認
- [x] A5M2接続、一括登録SQL導入、ROLLBACK・本登録・監査・整合性確認
- [x] 登録前DB・DBロール・写真・認証キーバックアップ、Windows転送とハッシュ照合
- [ ] 登録後バックアップ、隔離復元試験
- [ ] 直接INSERT権限・post-migrate.sqlの見直し
- [ ] 定期バックアップ、暗号化・世代管理、監視方針
- [ ] フロント公開先決定・公開環境でのCookie/CSRF・写真等の再検証
