#!/bin/sh
# Runs inside Cloud Build as shopping-build (PostgreSQL client image, files unpacked to /workspace).
#   migrate.sh backup : full logical dump of the cloud database into /workspace/backup (pushed as a private image next)
#   migrate.sh apply  : applies migration.sql (EF idempotent script, one transaction), re-grants the runtime role, and
#                       prints a catalog fingerprint before and after so an untouched catalog is visible in the log.
# Never prints secrets: passwords come from Secret Manager (secretEnv).
set -eu
MODE="$1"
/workspace/cloud-sql-proxy --address 127.0.0.1 --port 5432 "$SQL_CONNECTION" &
PROXY=$!
i=0; until pg_isready -h 127.0.0.1 -p 5432 -q; do i=$((i+1)); [ $i -gt 60 ] && { echo "proxy not ready"; exit 1; }; sleep 1; done
export PGHOST=127.0.0.1 PGPORT=5432 PGUSER="$OWNER_USER" PGPASSWORD="$OWNER_PASSWORD" PGDATABASE="$DATABASE"

fingerprint() {
  psql -tA -v ON_ERROR_STOP=1 \
    -c "select 'products=' || count(*) || ' md5=' || md5(coalesce(string_agg(t::text, '|' order by t::text), '')) from products t" \
    -c "select 'variants=' || count(*) || ' md5=' || md5(coalesce(string_agg(t::text, '|' order by t::text), '')) from product_variants t" \
    -c "select 'images=' || count(*) || ' md5=' || md5(coalesce(string_agg(t::text, '|' order by t::text), '')) from product_images t" \
    -c "select 'search_documents=' || count(*) || ' embedded=' || count(embedding) from product_search_documents" \
    -c "select 'conversations=' || count(*) from conversations" \
    -c "select 'migrations=' || string_agg(\"MigrationId\", ',' order by \"MigrationId\") from \"__EFMigrationsHistory\""
}

case "$MODE" in
  backup)
    mkdir -p /workspace/backup
    pg_dump --no-owner --no-privileges -Fc -f /workspace/backup/shopping.dump
    pg_restore -l /workspace/backup/shopping.dump > /workspace/backup/toc.txt
    fingerprint > /workspace/backup/fingerprint.txt
    printf 'FROM busybox:1.37.0\nCOPY shopping.dump toc.txt fingerprint.txt /backup/\n' > /workspace/backup/Dockerfile
    echo "backup: $(wc -c < /workspace/backup/shopping.dump) bytes, $(grep -c 'TABLE DATA' /workspace/backup/toc.txt) tables with data"
    cat /workspace/backup/fingerprint.txt
    ;;
  apply)
    echo "== before"; fingerprint
    psql -v ON_ERROR_STOP=1 -q -f /workspace/migration.sql
    psql -v ON_ERROR_STOP=1 -q -v app_user="$APP_USER" <<'SQL'
SELECT format('GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO %I', :'app_user') \gexec
SELECT format('GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO %I', :'app_user') \gexec
SQL
    echo "== after"; fingerprint
    ;;
  *) echo "usage: migrate.sh backup|apply"; exit 2 ;;
esac
kill $PROXY
