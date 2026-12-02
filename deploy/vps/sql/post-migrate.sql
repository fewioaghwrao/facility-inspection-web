BEGIN;
REVOKE UPDATE, DELETE ON audit_logs FROM facility_app;
REVOKE INSERT, UPDATE, DELETE ON __ef_migrations_history FROM facility_app;
-- A5M2: デモ用マスターと予定の参照・追加に限定。認証・監査・写真には付与しない。
GRANT SELECT, INSERT ON factory_sites, locations, equipments,
  inspection_templates, inspection_template_items, inspection_schedules TO facility_maintenance;
GRANT SELECT ON inspections, inspection_results TO facility_maintenance;
COMMIT;
