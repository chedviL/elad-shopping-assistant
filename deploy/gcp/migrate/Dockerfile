# Migration image (deploy/gcp/migrate-database.ps1): migrate.sh and the EF idempotent script for
# 20261214040902_UserAccountsAndConversationHistory. Small on purpose, like the seed image.
FROM busybox:1.37.0
COPY migrate.sh migration.sql /migrate/
ENTRYPOINT ["sh", "-c", "cp /migrate/* /workspace/ && chmod 777 /workspace"]
