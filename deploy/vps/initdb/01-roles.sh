#!/bin/sh
# 初回起動時（ボリュームが空のとき）だけ実行される。
# 詳細設計書 4.1 / 5.2：DDL用 facility_migrator と DML用 facility_app を分離する。
set -eu

psql -v ON_ERROR_STOP=1 \
  --username "$POSTGRES_USER" \
  --dbname "$POSTGRES_DB" \
  -v migrator_pw="$FACILITY_MIGRATOR_PASSWORD" \
  -v app_pw="$FACILITY_APP_PASSWORD" \
  -v maintenance_pw="$FACILITY_MAINTENANCE_PASSWORD" <<'SQL'
CREATE ROLE facility_migrator LOGIN PASSWORD :'migrator_pw';
CREATE ROLE facility_app      LOGIN PASSWORD :'app_pw';
CREATE ROLE facility_maintenance LOGIN PASSWORD :'maintenance_pw';

-- DBとpublicスキーマの所有者をMigration用ロールにする
ALTER DATABASE facility_inspection_db OWNER TO facility_migrator;
ALTER SCHEMA public OWNER TO facility_migrator;

REVOKE ALL ON DATABASE facility_inspection_db FROM PUBLIC;
GRANT CONNECT ON DATABASE facility_inspection_db TO facility_migrator, facility_app, facility_maintenance;
GRANT USAGE ON SCHEMA public TO facility_app, facility_maintenance;

-- facility_migrator が今後作るテーブル・シーケンスに対して、アプリはDMLのみ
ALTER DEFAULT PRIVILEGES FOR ROLE facility_migrator IN SCHEMA public
  GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO facility_app;
ALTER DEFAULT PRIVILEGES FOR ROLE facility_migrator IN SCHEMA public
  GRANT USAGE, SELECT ON SEQUENCES TO facility_app;
SQL
