#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
dc=(docker compose -f compose.prod.yml)
"${dc[@]}" run --rm --build migrate
"${dc[@]}" exec -T db psql -v ON_ERROR_STOP=1 -U postgres -d facility_inspection_db < sql/post-migrate.sql
