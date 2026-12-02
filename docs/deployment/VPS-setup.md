# Facility Inspection: VPS初期デプロイ案

2026-12-03 / 4GB・4 vCPU。既存Invoice・FAQは維持。バックエンドのみを先に構築する。フロントの配置先は未決定。Cookie/CSRFのためブラウザから同一オリジンでアクセスできる構成が必要。外部Next.jsのrewritesを利用する場合はCookie・CSRF・写真サイズ・公開APIの信頼境界を検証してから公開する。

## 1. ローカル作業

既存ブランチにこのZIPの相対パスで追加（Program.csのみ置換。未コミット変更があれば差分をマージ）。`git diff`、`dotnet test`、`docker build -t facility-api-check backend` を実施。`git add`前に秘密情報がないことを確認。既存設計書に「既存PostgreSQLを共用」とある箇所は専用コンテナ構成に更新する（このZIPでは設計書本文・CI未変更）。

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

各ステップの成功確認後に次へ。既存DBのデータは移行しない。再Migration時は先にバックアップしFacility API停止、直接書き込みも停止。initdbは空Volume時のみ実行。A5M2の権限はpost-migrate.sqlで明示的に付与する。日常のDB操作はマスターと点検予定の参照・追加に限定し、状態遷移や写真登録はAPIで実施。DB直接操作は監査ログとドメイン検証を迂回するためデモデータ専用とする。

## 4. Nginx / DNS / TLS（ドメイン確定後のみ）

候補は `facility-api.oybusin.com`。DNSにAレコードを追加し、VPSへの名前解決を確認。AAAAは実際にIPv6で到達可能な場合に設定。現在の既存Nginxの設定は以下。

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

TLS更新時のNginx reload hookが既存設定で動作することを確認する。新規DBポートをUFWやConoHaのセキュリティグループで公開しない。

## 5. A5M2

Windows PowerShell:

```powershell
ssh -i "$HOME\.ssh\id_ed25519_conoha" -o ExitOnForwardFailure=yes -N -L 127.0.0.1:15433:127.0.0.1:5433 deploy@163.44.124.217
```

A5M2: PostgreSQL / 127.0.0.1 / 15433 / facility_inspection_db / facility_maintenance / .envで生成した専用パスワード。まずSELECTを確認。新規マスターのID・外部キー・制約は詳細設計に従う。ロールの権限にないテーブルは操作しない。

## 6. 写真とバックアップ

写真はAPI経由で登録。ホスト上のphotosディレクトリに永続化。activeに手動で置くだけでは写真情報が登録されない。APIのバックアップ状態画面にはmanifestだけを読み取り専用でマウントする。

メンテナンス時間帯にA5M2を含むすべての書き込みを停止してから、`bash scripts/backup.sh --maintenance-window` を実行する。Facility APIのみ一時停止し、DBダンプとReady写真を取得・検証し、APIを再起動する。既存ローカル復元形式に合わせる。出力は `~/backups/facility-inspection/`、ステータスは `data/facility-inspection/backup-status/`。VPS外に暗号化して退避する。Data Protectionキーは別途安全に保管するか、災害復元時は再ログインを許容する。staging/trashの完全復元は対象外。実際の復元は隔離環境で実施し、DB・写真の整合性、権限、ログイン、点検を検証する。自動バックアップ・世代管理・復元専用スクリプトは次段階。稼働DBに対する自動リストアは用意しない。

## 7. 未検証事項

Dockerビルド、EF Migration、初期データ、A5M2接続、実際の写真アップロード、Cookie/CSRF、Nginx/TLS、バックアップ・復元は実機未検証。既存設計書/CI更新、公開デモのアカウント権限とリセット運用、フロント配置は別途確定する。
