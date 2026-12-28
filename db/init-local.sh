#!/bin/sh
# Local only. Creates the restricted role that the API uses. In Azure the migration job does this.
set -eu
psql -v ON_ERROR_STOP=1 -v password="$API_DB_PASSWORD" --username postgres --dbname app <<'SQL'
create role app_api login password :'password';
SQL
