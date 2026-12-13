# syntax=docker/dockerfile:1
# Build context: repository root  (docker compose sets this; see docker-compose.yml)
FROM python:3.13.17-slim

# Extra root CAs for a TLS-inspecting LOCAL network. Off by default: a production build never trusts
# local CAs, even if certs/ happens to contain files. Only docker-compose (local dev) sets it to true.
# TLS verification itself is never disabled; this only adds trusted roots.
ARG INCLUDE_LOCAL_CA=false
COPY certs/ /tmp/certs/
RUN if [ "$INCLUDE_LOCAL_CA" = "true" ]; then \
        (cp /tmp/certs/*.crt /usr/local/share/ca-certificates/ 2>/dev/null || true); \
    fi \
    && rm -rf /tmp/certs && update-ca-certificates

COPY --from=ghcr.io/astral-sh/uv:0.13.13 /uv /usr/local/bin/uv

ENV UV_COMPILE_BYTECODE=1 \
    UV_LINK_MODE=copy \
    UV_PYTHON_DOWNLOADS=never \
    UV_PROJECT_ENVIRONMENT=/opt/venv \
    SSL_CERT_FILE=/etc/ssl/certs/ca-certificates.crt \
    PYTHONUNBUFFERED=1 \
    PATH=/opt/venv/bin:$PATH

WORKDIR /app
# Install exactly what uv.lock pins (no dev tools in the image).
COPY ai-service/pyproject.toml ai-service/uv.lock ai-service/.python-version ./
RUN uv sync --locked --no-dev
# The local CA may help the download above; it stays in the runtime image only for local runs (docker-compose sets
# RUNTIME_LOCAL_CA=true behind a TLS-inspecting network). Cloud images trust the public roots only.
ARG RUNTIME_LOCAL_CA=false
RUN if [ "$RUNTIME_LOCAL_CA" != "true" ]; then \
        rm -f /usr/local/share/ca-certificates/*.crt && update-ca-certificates --fresh > /dev/null; \
    fi

COPY ai-service/app ./app

RUN useradd --uid 10001 --no-create-home appuser
USER appuser
EXPOSE 8000
CMD ["uvicorn", "--factory", "app.main:create_app", "--host", "0.0.0.0", "--port", "8000"]
