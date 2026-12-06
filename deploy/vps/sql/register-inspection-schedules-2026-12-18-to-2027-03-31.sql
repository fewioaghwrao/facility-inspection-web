-- 設備点検アプリ：2026/12/18 ～ 2027/03/31 の本登録用SQL
-- PostgreSQL 16 / facility_inspection_db / facility_maintenance
-- 注意：このファイルを実行すると352件ずつ本登録されます（自動コミット時）。
-- 事前に導入SQL、ROLLBACKテスト、下記の事前確認を実施してください。
-- 事前確認と本登録の間は他の点検予定・マスター更新を停止してください。
-- 祝日・年末年始の除外なし：日次は月～金、週次は木曜。
--
-- 【事前確認】先にこのSELECTのみコメントを外して実行してください。
-- SELECT * FROM public.bulk_create_inspection_schedules(
--     DATE '2026-12-18', DATE '2027-03-31', true, 352
-- );
-- 期待値：candidate_count=352, existing_count=0, pending_count=352,
--         inserted_count=0, inspection_count=0, audit_count=0, batch_id=NULL

-- 【本登録】以下の1文を実行します。
-- 3テーブルは同一トランザクションで登録され、件数不一致等は全件中止。
-- 自動コミットOFFの場合は結果確認後にCOMMITしてください。
-- 期待値：352 / 0 / 352 / 352 / 352 / 352 / batch_id
SELECT *
FROM public.bulk_create_inspection_schedules(
    DATE '2026-12-18', DATE '2027-03-31', false, 352
);

-- 【登録後確認】COMMIT後に必要なSELECTを個別に実行してください。
-- SELECT to_char(scheduled_date, 'YYYY-MM') AS year_month,
--        count(*) AS schedule_count
-- FROM public.inspection_schedules
-- WHERE scheduled_date BETWEEN DATE '2026-12-18' AND DATE '2027-03-31'
--   AND NOT is_cancelled
-- GROUP BY 1 ORDER BY 1;
-- 期待値：48, 100, 96, 108（合計352件）
--
-- SELECT count(*) AS total_schedules, count(i.id) AS linked_inspections,
--        count(*) FILTER (WHERE i.id IS NULL) AS missing_inspections
-- FROM public.inspection_schedules s
-- LEFT JOIN public.inspections i ON i.inspection_schedule_id = s.id;
-- 期待値：496 / 496 / 0（既存144件から他の変更がなければ）
