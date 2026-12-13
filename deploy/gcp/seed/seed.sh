#!/bin/sh
# Runs inside Cloud Build as shopping-build (pgvector image, files unpacked to /workspace): restores the catalog once (insert-only: skipped when it is already there)
# and (re)creates the runtime role with table read/write only. Passwords come from Secret Manager (secretEnv).
set -eu
/workspace/cloud-sql-proxy --address 127.0.0.1 --port 5432 "$SQL_CONNECTION" &
PROXY=$!
i=0; until pg_isready -h 127.0.0.1 -p 5432 -q; do i=$((i+1)); [ $i -gt 60 ] && { echo "proxy not ready"; exit 1; }; sleep 1; done
export PGHOST=127.0.0.1 PGPORT=5432 PGUSER="$OWNER_USER" PGPASSWORD="$OWNER_PASSWORD" PGDATABASE="$DATABASE"

if [ "$(psql -tAc "select count(*) from information_schema.tables where table_schema='public' and table_name='products'")" = "1" ]; then
  echo "catalog already present: restore skipped"
else
  psql -v ON_ERROR_STOP=1 -q -f /workspace/shopping.sql
  echo "catalog restored"
fi

psql -v ON_ERROR_STOP=1 -q -v app_user="$APP_USER" -v app_password="$APP_PASSWORD" -v db="$DATABASE" <<'SQL'
SELECT format('CREATE ROLE %I LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE', :'app_user') WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = :'app_user') \gexec
SELECT format('ALTER ROLE %I WITH LOGIN PASSWORD %L', :'app_user', :'app_password') \gexec
SELECT format('GRANT CONNECT ON DATABASE %I TO %I', :'db', :'app_user') \gexec
SELECT format('GRANT USAGE ON SCHEMA public TO %I', :'app_user') \gexec
SELECT format('GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO %I', :'app_user') \gexec
SELECT format('GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO %I', :'app_user') \gexec
SELECT format('ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO %I', :'app_user') \gexec
SELECT format('ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT USAGE, SELECT ON SEQUENCES TO %I', :'app_user') \gexec
SQL

psql -tA -c "select 'products=' || count(*) from products" -c "select 'variants=' || count(*) from product_variants" \
  -c "select 'images=' || count(*) from product_images" -c "select 'search_documents=' || count(*) from product_search_documents" \
  -c "select 'embedded=' || count(*) from product_search_documents where embedding is not null" \
  -c "select 'migrations=' || count(*) from \"__EFMigrationsHistory\"" -c "select 'server=' || version()"
kill $PROXY
