# Data-only seed image (deploy/gcp/seed-database.ps1): the dump of the local shopping_demo database (catalog R2.2,
# images, search documents with their embeddings) and seed.sh. Small on purpose: Cloud Build pulls PostgreSQL and the
# Cloud SQL proxy itself; only this image goes to the private Artifact Registry.
FROM busybox:1.37.0
COPY seed.sh shopping.sql /seed/
# chmod: the proxy image runs as a non-root user and copies its binary into /workspace in the next step
ENTRYPOINT ["sh", "-c", "cp /seed/* /workspace/ && chmod 777 /workspace"]
