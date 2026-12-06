-- Run using psql -X -v ON_ERROR_STOP=1 as postgres on facility_inspection_db.
-- No committed changes; all actual INSERT tests are inside ROLLBACK.
-- Fixed pre-registration case: 2026-12-18 to 2027-03-31, 352 missing schedules.
BEGIN;
SET LOCAL lock_timeout = '5s';
SET LOCAL statement_timeout = '60s';

DO $guard$
BEGIN
    IF current_database() <> 'facility_inspection_db'
       OR current_user <> 'postgres' THEN
        RAISE EXCEPTION 'Run as postgres in facility_inspection_db';
    END IF;
    IF NOT has_function_privilege('facility_maintenance',
            'public.bulk_create_inspection_schedules(date,date,boolean,integer)', 'EXECUTE')
       OR has_function_privilege('facility_app',
            'public.bulk_create_inspection_schedules(date,date,boolean,integer)', 'EXECUTE')
       OR has_table_privilege('facility_maintenance', 'public.inspections', 'INSERT')
       OR has_table_privilege('facility_maintenance', 'public.audit_logs', 'INSERT')
       OR has_table_privilege('facility_maintenance', 'public.asp_net_users', 'SELECT') THEN
        RAISE EXCEPTION 'Unexpected privileges';
    END IF;
    IF EXISTS (
        SELECT 1 FROM public.inspection_schedules
        WHERE scheduled_date BETWEEN DATE '2026-12-18' AND DATE '2027-03-31'
    ) THEN
        RAISE EXCEPTION 'Fixed test requires an empty target period';
    END IF;
    PERFORM set_config('facility.test_schedules_before',
        (SELECT count(*)::text FROM public.inspection_schedules), true);
    PERFORM set_config('facility.test_inspections_before',
        (SELECT count(*)::text FROM public.inspections), true);
    PERFORM set_config('facility.test_audits_before',
        (SELECT count(*)::text FROM public.audit_logs), true);
END;
$guard$;

-- Verify the actual maintenance-role execution privilege.
SET LOCAL ROLE facility_maintenance;
DO $preview$
DECLARE r record;
BEGIN
    SELECT * INTO STRICT r FROM public.bulk_create_inspection_schedules(
        DATE '2026-12-18', DATE '2027-03-31', true, 352);
    IF r.candidate_count <> 352 OR r.existing_count <> 0
       OR r.pending_count <> 352 OR r.inserted_count <> 0
       OR r.inspection_count <> 0 OR r.audit_count <> 0
       OR r.batch_id IS NOT NULL THEN
        RAISE EXCEPTION 'Unexpected dry-run result: %', row_to_json(r);
    END IF;
    RAISE NOTICE 'PASS: dry run 352 candidates, zero writes';
END;
$preview$;
RESET ROLE;

DO $preview_counts$
BEGIN
    IF (SELECT count(*) FROM public.inspection_schedules)
          <> current_setting('facility.test_schedules_before')::bigint
       OR (SELECT count(*) FROM public.inspections)
          <> current_setting('facility.test_inspections_before')::bigint
       OR (SELECT count(*) FROM public.audit_logs)
          <> current_setting('facility.test_audits_before')::bigint THEN
        RAISE EXCEPTION 'Dry run changed the database';
    END IF;
END;
$preview_counts$;

SET LOCAL ROLE facility_maintenance;
DO $write_test$
DECLARE r record;
BEGIN
    -- Invalid input and incorrect expected count must not write anything.
    BEGIN
        PERFORM * FROM public.bulk_create_inspection_schedules(
            DATE '2027-03-31', DATE '2026-12-18', false);
        RAISE EXCEPTION USING ERRCODE = 'P0002', MESSAGE = 'Invalid range accepted';
    EXCEPTION WHEN invalid_parameter_value THEN
        RAISE NOTICE 'PASS: invalid range rejected';
    END;
    BEGIN
        PERFORM * FROM public.bulk_create_inspection_schedules(
            DATE '2026-12-18', DATE '2027-03-31', false, 351);
        RAISE EXCEPTION USING ERRCODE = 'P0002', MESSAGE = 'Wrong count accepted';
    EXCEPTION WHEN raise_exception THEN
        RAISE NOTICE 'PASS: wrong expected count rejected';
    END;

    SELECT * INTO STRICT r FROM public.bulk_create_inspection_schedules(
        DATE '2026-12-18', DATE '2027-03-31', false, 352);
    IF r.candidate_count <> 352 OR r.existing_count <> 0
       OR r.pending_count <> 352 OR r.inserted_count <> 352
       OR r.inspection_count <> 352 OR r.audit_count <> 352
       OR r.batch_id IS NULL THEN
        RAISE EXCEPTION 'Unexpected insert result: %', row_to_json(r);
    END IF;

    PERFORM set_config('facility.test_batch_id', r.batch_id, true);
    RAISE NOTICE 'PASS: three tables inserted 352 each, batch=%', r.batch_id;

    SELECT * INTO STRICT r FROM public.bulk_create_inspection_schedules(
        DATE '2026-12-18', DATE '2027-03-31', false, 0);
    IF r.candidate_count <> 352 OR r.existing_count <> 352
       OR r.pending_count <> 0 OR r.inserted_count <> 0
       OR r.inspection_count <> 0 OR r.audit_count <> 0
       OR r.batch_id IS NOT NULL THEN
        RAISE EXCEPTION 'Unexpected repeated run: %', row_to_json(r);
    END IF;
    RAISE NOTICE 'PASS: duplicate run creates zero rows';
END;
$write_test$;
RESET ROLE;

-- Inspect all inserted records as postgres, not through the restricted role.
DO $verify$
DECLARE
    n bigint;
    invalid_count bigint;
BEGIN
    IF (SELECT count(*) FROM public.inspection_schedules)
          <> current_setting('facility.test_schedules_before')::bigint + 352
       OR (SELECT count(*) FROM public.inspections)
          <> current_setting('facility.test_inspections_before')::bigint + 352
       OR (SELECT count(*) FROM public.audit_logs)
          <> current_setting('facility.test_audits_before')::bigint + 352 THEN
        RAISE EXCEPTION 'Unexpected table count changes';
    END IF;

    SELECT count(*), count(*) FILTER (WHERE
        s.id IS NULL OR i.id IS NULL OR s.is_cancelled IS DISTINCT FROM false
        OR i.status IS DISTINCT FROM 1 OR i.revision IS DISTINCT FROM 1
        OR i.performed_by_operator_id IS NOT NULL
        OR i.started_at_utc IS NOT NULL OR i.completed_at_utc IS NOT NULL
        OR i.reviewed_at_utc IS NOT NULL OR i.return_reason IS NOT NULL
        OR i.updated_at_utc IS NOT NULL OR s.updated_at_utc IS NOT NULL
        OR a.operator_id IS NOT NULL OR a.action_type IS DISTINCT FROM 1
        OR a.entity_type IS DISTINCT FROM 2 OR a.succeeded IS DISTINCT FROM true
        OR a.before_value IS NOT NULL
        OR a.after_value IS DISTINCT FROM jsonb_build_object(
            'scheduledDate', s.scheduled_date, 'equipmentId', s.equipment_id,
            'inspectionTemplateId', s.inspection_template_id,
            'assignedOperatorId', s.assigned_operator_id,
            'notes', s.notes, 'isCancelled', s.is_cancelled)
        OR EXISTS (SELECT 1 FROM public.inspection_results ir
                   WHERE ir.inspection_id = i.id)
    )
    INTO n, invalid_count
    FROM public.audit_logs a
    LEFT JOIN public.inspection_schedules s ON s.id = a.entity_id
    LEFT JOIN public.inspections i ON i.inspection_schedule_id = s.id
    WHERE a.correlation_id = current_setting('facility.test_batch_id');

    IF n <> 352 OR invalid_count <> 0 THEN
        RAISE EXCEPTION 'Invalid linked data: % rows / % invalid', n, invalid_count;
    END IF;
    IF EXISTS (
        WITH expected(month, n) AS (
            VALUES ('2026-12',48), ('2027-01',100),
                   ('2027-02',96), ('2027-03',108)
        ),
        actual AS (
            SELECT to_char(s.scheduled_date, 'YYYY-MM') AS month,
                   count(*) AS n
            FROM public.inspection_schedules s
            JOIN public.audit_logs a ON a.entity_id = s.id
            WHERE a.correlation_id = current_setting('facility.test_batch_id')
            GROUP BY 1
        )
        SELECT 1 FROM expected e FULL JOIN actual a USING (month)
        WHERE e.n IS DISTINCT FROM a.n
    ) THEN
        RAISE EXCEPTION 'Unexpected monthly schedule counts';
    END IF;
    RAISE NOTICE 'PASS: audit linkage, NotStarted/revision, no results, monthly counts';
END;
$verify$;

SELECT to_char(s.scheduled_date, 'YYYY-MM') AS year_month,
       count(*) AS schedules
FROM public.inspection_schedules s
JOIN public.audit_logs a ON a.entity_id = s.id
WHERE a.correlation_id = current_setting('facility.test_batch_id')
GROUP BY 1 ORDER BY 1;

ROLLBACK;

-- The target period was verified empty before the test.
-- Expected after rollback: 0, 0, 0.
SELECT
    count(*) AS target_schedules,
    count(i.id) AS target_inspections,
    count(*) FILTER (WHERE i.id IS NULL) AS missing_inspections
FROM public.inspection_schedules s
LEFT JOIN public.inspections i ON i.inspection_schedule_id = s.id
WHERE s.scheduled_date BETWEEN DATE '2026-12-18' AND DATE '2027-03-31';

SELECT count(*) AS total_schedules FROM public.inspection_schedules;
SELECT count(*) AS total_inspections FROM public.inspections;
