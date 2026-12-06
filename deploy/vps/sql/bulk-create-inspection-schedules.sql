-- Facility Inspection / PostgreSQL 16
-- Install as postgres, not as facility_maintenance.
-- This script creates the narrowly scoped function; it does not create any schedules.
-- Use psql -X -v ON_ERROR_STOP=1. Run only against the intended Facility database.
BEGIN;
SET LOCAL lock_timeout = '5s';

DO $install$
BEGIN
    IF current_database() <> 'facility_inspection_db'
       OR current_user <> 'postgres' THEN
        RAISE EXCEPTION 'Install using postgres in facility_inspection_db';
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM pg_catalog.pg_roles
        WHERE rolname = 'facility_schedule_importer'
    ) THEN
        CREATE ROLE facility_schedule_importer
            NOLOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE
            NOINHERIT NOREPLICATION NOBYPASSRLS;
    END IF;

    -- Do not reuse a role with login or elevated privileges/memberships.
    IF EXISTS (
        SELECT 1 FROM pg_catalog.pg_roles
        WHERE rolname = 'facility_schedule_importer'
          AND (rolcanlogin OR rolsuper OR rolcreatedb OR rolcreaterole
               OR rolinherit OR rolreplication OR rolbypassrls)
    ) OR EXISTS (
        SELECT 1
        FROM pg_catalog.pg_auth_members m
        JOIN pg_catalog.pg_roles r
          ON r.oid = m.roleid OR r.oid = m.member
        WHERE r.rolname = 'facility_schedule_importer'
    ) THEN
        RAISE EXCEPTION 'Unexpected privileges or membership on importer role';
    END IF;
END;
$install$;

GRANT USAGE ON SCHEMA public TO facility_schedule_importer;
GRANT SELECT ON public.equipments, public.locations, public.factory_sites,
    public.inspection_templates, public.inspection_template_items,
    public.inspection_schedules
TO facility_schedule_importer;

-- Only the identity columns required for verifying active Inspector assignment.
GRANT SELECT (id, auth_user_id, is_active) ON public.operators
TO facility_schedule_importer;
GRANT SELECT (id, user_name) ON public.asp_net_users
TO facility_schedule_importer;
GRANT SELECT (user_id, role_id) ON public.asp_net_user_roles
TO facility_schedule_importer;
GRANT SELECT (id, name) ON public.asp_net_roles
TO facility_schedule_importer;

GRANT INSERT ON public.inspection_schedules, public.inspections, public.audit_logs
TO facility_schedule_importer;
GRANT SELECT (id) ON public.inspections, public.audit_logs
TO facility_schedule_importer;

CREATE OR REPLACE FUNCTION public.bulk_create_inspection_schedules(
    p_from_date date,
    p_to_date date,
    p_dry_run boolean DEFAULT true,
    p_expected_insert_count integer DEFAULT NULL
)
RETURNS TABLE (
    candidate_count bigint,
    existing_count bigint,
    pending_count bigint,
    inserted_count bigint,
    inspection_count bigint,
    audit_count bigint,
    batch_id text
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
SET TimeZone = 'UTC'
AS $function$
DECLARE
    v_today date := (pg_catalog.clock_timestamp()
                        AT TIME ZONE 'Asia/Tokyo')::date;
    v_rules jsonb;
    v_rules_count bigint;
    v_distinct_equipment_count bigint;
    v_total bigint;
    v_pending bigint;
    v_candidates jsonb;
    v_schedule_count bigint;
    v_inspection_count bigint;
    v_audit_count bigint;
    v_batch_id text;
    v_now timestamptz := pg_catalog.clock_timestamp();
BEGIN
    IF p_from_date IS NULL OR p_to_date IS NULL OR p_dry_run IS NULL THEN
        RAISE EXCEPTION USING ERRCODE = '22023',
            MESSAGE = 'Dates and dry_run are required';
    END IF;
    IF NOT pg_catalog.isfinite(p_from_date)
       OR NOT pg_catalog.isfinite(p_to_date) THEN
        RAISE EXCEPTION USING ERRCODE = '22023',
            MESSAGE = 'Dates must be finite';
    END IF;
    IF p_from_date < v_today OR p_to_date < p_from_date
       OR p_to_date - p_from_date > 365 THEN
        RAISE EXCEPTION USING ERRCODE = '22023',
            MESSAGE = 'Specify today or later (JST), up to 366 calendar days';
    END IF;
    IF NOT p_dry_run AND p_expected_insert_count IS NULL THEN
        RAISE EXCEPTION USING ERRCODE = '22023',
            MESSAGE = 'Expected insert count is required for real registration';
    END IF;
    IF p_expected_insert_count IS NOT NULL
       AND p_expected_insert_count < 0 THEN
        RAISE EXCEPTION USING ERRCODE = '22023',
            MESSAGE = 'Expected insert count cannot be negative';
    END IF;

    -- Explicit demo rules confirmed in VPS on 2026-12-07.
    -- Holidays are not excluded: daily = Mon-Fri, weekly = Thu.
    -- Version/assignment changes must be reviewed and reflected in this SQL.
    WITH configured(equipment_code, template_code, template_version,
                    login_name, is_daily) AS (
        VALUES
            ('AC-001',  'AIR-COMPRESSOR-DAILY', 1, 'inspector1', true),
            ('AC-002',  'AIR-COMPRESSOR-DAILY', 1, 'inspector1', true),
            ('CWP-001', 'COOLING-PUMP-DAILY',   1, 'inspector2', true),
            ('CWP-002', 'COOLING-PUMP-DAILY',   1, 'inspector2', true),
            ('DC-001',  'DUST-COLLECTOR-WEEKLY',1, 'inspector3', false),
            ('PW-001',  'PURE-WATER-WEEKLY',    1, 'inspector3', false),
            ('VF-001',  'VENTILATION-WEEKLY',   1, 'inspector3', false),
            ('VF-002',  'VENTILATION-WEEKLY',   1, 'inspector3', false)
    ),
    validated AS (
        SELECT c.equipment_code, e.id AS equipment_id,
               t.id AS inspection_template_id,
               o.id AS assigned_operator_id, c.is_daily
        FROM configured c
        JOIN public.equipments e ON e.equipment_code = c.equipment_code
        JOIN public.locations l ON l.id = e.location_id
        JOIN public.factory_sites f ON f.id = l.factory_site_id
        JOIN public.inspection_templates t
          ON t.template_code = c.template_code
         AND t.version = c.template_version
         AND t.equipment_type = e.equipment_type
        JOIN public.asp_net_users u ON u.user_name = c.login_name
        JOIN public.operators o ON o.auth_user_id = u.id
        WHERE e.status = 1 AND l.is_active AND f.is_active
          AND t.is_active AND t.published_at_utc IS NOT NULL
          AND o.is_active
          AND EXISTS (
              SELECT 1 FROM public.inspection_template_items ti
              WHERE ti.inspection_template_id = t.id AND ti.is_active
          )
          AND EXISTS (
              SELECT 1 FROM public.asp_net_user_roles ur
              JOIN public.asp_net_roles ar ON ar.id = ur.role_id
              WHERE ur.user_id = u.id AND ar.name = 'Inspector'
          )
          AND NOT EXISTS (
              SELECT 1 FROM public.asp_net_user_roles ur
              JOIN public.asp_net_roles ar ON ar.id = ur.role_id
              WHERE ur.user_id = u.id AND ar.name IS DISTINCT FROM 'Inspector'
          )
    )
    SELECT count(*), count(DISTINCT v.equipment_code),
           coalesce(jsonb_agg(to_jsonb(v)), '[]'::jsonb)
    INTO v_rules_count, v_distinct_equipment_count, v_rules
    FROM validated v;

    IF v_rules_count <> 8 OR v_distinct_equipment_count <> 8 THEN
        RAISE EXCEPTION USING ERRCODE = 'P0001',
            MESSAGE = format('Invalid or ambiguous master mapping: %s rows / %s equipment (expected 8/8)',
                             v_rules_count, v_distinct_equipment_count);
    END IF;

    -- Generate once; skip all previously used equipment/date pairs,
    -- including cancelled schedules, so cancelled work is not resurrected.
    WITH rules AS (
        SELECT *
        FROM jsonb_to_recordset(v_rules) AS r(
            equipment_code text, equipment_id uuid,
            inspection_template_id uuid, assigned_operator_id uuid,
            is_daily boolean
        )
    ),
    calendar AS (
        SELECT p_from_date + g.n AS scheduled_date
        FROM generate_series(0, p_to_date - p_from_date) AS g(n)
    ),
    planned AS (
        SELECT c.scheduled_date, r.equipment_id,
               r.inspection_template_id, r.assigned_operator_id
        FROM calendar c CROSS JOIN rules r
        WHERE (r.is_daily AND EXTRACT(ISODOW FROM c.scheduled_date) BETWEEN 1 AND 5)
           OR (NOT r.is_daily AND EXTRACT(ISODOW FROM c.scheduled_date) = 4)
    ),
    checked AS (
        SELECT p.*, NOT EXISTS (
            SELECT 1 FROM public.inspection_schedules s
            WHERE s.equipment_id = p.equipment_id
              AND s.scheduled_date = p.scheduled_date
        ) AS is_new
        FROM planned p
    )
    SELECT count(*), count(*) FILTER (WHERE c.is_new),
           coalesce(
               jsonb_agg(to_jsonb(c) - 'is_new') FILTER (WHERE c.is_new),
               '[]'::jsonb
           )
    INTO v_total, v_pending, v_candidates
    FROM checked c;

    IF p_expected_insert_count IS NOT NULL
       AND v_pending <> p_expected_insert_count THEN
        RAISE EXCEPTION USING ERRCODE = 'P0001',
            MESSAGE = format('Expected %s new schedules; actual %s; no data written',
                             p_expected_insert_count, v_pending);
    END IF;

    IF p_dry_run OR v_pending = 0 THEN
        RETURN QUERY SELECT v_total, v_total - v_pending, v_pending,
            0::bigint, 0::bigint, 0::bigint, NULL::text;
        RETURN;
    END IF;

    v_batch_id := 'bulk-schedules-' || pg_catalog.gen_random_uuid()::text;

    -- One SQL statement, one caller transaction.
    -- A concurrent active duplicate causes UNIQUE violation and full failure;
    -- do not use DO NOTHING to silently change the expected batch count.
    WITH new_rows AS (
        INSERT INTO public.inspection_schedules (
            id, scheduled_date, equipment_id, inspection_template_id,
            assigned_operator_id, notes, is_cancelled,
            created_at_utc, updated_at_utc
        )
        SELECT pg_catalog.gen_random_uuid(), c.scheduled_date, c.equipment_id,
               c.inspection_template_id, c.assigned_operator_id,
               NULL, false, v_now, NULL
        FROM jsonb_to_recordset(v_candidates) AS c(
            scheduled_date date, equipment_id uuid,
            inspection_template_id uuid, assigned_operator_id uuid
        )
        RETURNING id, scheduled_date, equipment_id, inspection_template_id,
                  assigned_operator_id, notes, is_cancelled
    ),
    new_inspections AS (
        INSERT INTO public.inspections (
            id, inspection_schedule_id, status, performed_by_operator_id,
            started_at_utc, completed_at_utc, reviewed_at_utc, return_reason,
            revision, created_at_utc, updated_at_utc
        )
        SELECT pg_catalog.gen_random_uuid(), s.id, 1, NULL,
               NULL, NULL, NULL, NULL, 1, v_now, NULL
        FROM new_rows s
        RETURNING id
    ),
    new_audits AS (
        INSERT INTO public.audit_logs (
            id, occurred_at_utc, operator_id, action_type, entity_type,
            entity_id, before_value, after_value, reason, succeeded, correlation_id
        )
        SELECT pg_catalog.gen_random_uuid(), v_now, NULL, 1, 2,
               s.id, NULL, jsonb_build_object(
                   'scheduledDate', s.scheduled_date,
                   'equipmentId', s.equipment_id,
                   'inspectionTemplateId', s.inspection_template_id,
                   'assignedOperatorId', s.assigned_operator_id,
                   'notes', s.notes,
                   'isCancelled', s.is_cancelled
               ),
               format('DB bulk schedule import; session_user=%s', session_user),
               true, v_batch_id
        FROM new_rows s
        RETURNING id
    )
    SELECT (SELECT count(*) FROM new_rows),
           (SELECT count(*) FROM new_inspections),
           (SELECT count(*) FROM new_audits)
    INTO v_schedule_count, v_inspection_count, v_audit_count;

    IF v_schedule_count <> v_pending OR v_inspection_count <> v_pending
       OR v_audit_count <> v_pending THEN
        RAISE EXCEPTION 'Batch mismatch: schedules %, inspections %, audits %, expected %',
            v_schedule_count, v_inspection_count, v_audit_count, v_pending;
    END IF;

    RETURN QUERY SELECT v_total, v_total - v_pending, v_pending,
        v_schedule_count, v_inspection_count, v_audit_count, v_batch_id;
END;
$function$;

-- The non-login role needs CREATE only during the owner transfer.
GRANT CREATE ON SCHEMA public TO facility_schedule_importer;
ALTER FUNCTION public.bulk_create_inspection_schedules(date, date, boolean, integer)
    OWNER TO facility_schedule_importer;
REVOKE CREATE ON SCHEMA public FROM facility_schedule_importer;

REVOKE ALL ON FUNCTION public.bulk_create_inspection_schedules(date, date, boolean, integer)
    FROM PUBLIC, facility_app, facility_migrator, facility_maintenance;
GRANT EXECUTE ON FUNCTION public.bulk_create_inspection_schedules(date, date, boolean, integer)
    TO facility_maintenance;

-- Keep existing direct schedule INSERT during initial verification.
-- After successful test, run separately as postgres (and update post-migrate.sql):
-- REVOKE INSERT ON public.inspection_schedules FROM facility_maintenance;

COMMIT;
