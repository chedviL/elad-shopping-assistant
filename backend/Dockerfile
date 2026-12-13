# syntax=docker/dockerfile:1
# Build context: repository root  (docker compose sets this; see docker-compose.yml)

# ---------- storefront (Angular) ----------
FROM node:24.20.0-bookworm-slim AS web
ARG INCLUDE_LOCAL_CA=false
COPY certs/ /tmp/certs/
# Local TLS-inspecting networks only (npm registry); off in the cloud build.
RUN if [ "$INCLUDE_LOCAL_CA" = "true" ] && ls /tmp/certs/*.crt >/dev/null 2>&1; then cat /tmp/certs/*.crt > /tmp/local-ca.pem; fi
ENV NODE_EXTRA_CA_CERTS=/tmp/local-ca.pem
WORKDIR /web
COPY frontend/package.json frontend/package-lock.json ./
RUN touch /tmp/local-ca.pem && npm ci --no-audit --no-fund
COPY frontend/ ./
RUN npm run build -- --configuration production

# ---------- build ----------
FROM mcr.microsoft.com/dotnet/sdk:10.0.405 AS build
# Extra root CAs for a TLS-inspecting LOCAL network (NuGet restore). Build stage only: the runtime image
# below never contains them. Off by default; only docker-compose (local dev) sets it to true.
ARG INCLUDE_LOCAL_CA=false
COPY certs/ /tmp/certs/
RUN if [ "$INCLUDE_LOCAL_CA" = "true" ]; then \
        (cp /tmp/certs/*.crt /usr/local/share/ca-certificates/ 2>/dev/null || true); \
    fi \
    && update-ca-certificates

WORKDIR /src
# Restore first (cached layer), strictly from the committed lock files.
COPY backend/global.json backend/Directory.Build.props backend/Directory.Packages.props ./
COPY backend/Shopping.Domain/Shopping.Domain.csproj backend/Shopping.Domain/packages.lock.json Shopping.Domain/
COPY backend/Shopping.Application/Shopping.Application.csproj backend/Shopping.Application/packages.lock.json Shopping.Application/
COPY backend/Shopping.Infrastructure/Shopping.Infrastructure.csproj backend/Shopping.Infrastructure/packages.lock.json Shopping.Infrastructure/
COPY backend/Shopping.Api/Shopping.Api.csproj backend/Shopping.Api/packages.lock.json Shopping.Api/
RUN dotnet restore Shopping.Api/Shopping.Api.csproj --locked-mode

COPY backend/Shopping.Domain/ Shopping.Domain/
COPY backend/Shopping.Application/ Shopping.Application/
COPY backend/Shopping.Infrastructure/ Shopping.Infrastructure/
COPY backend/Shopping.Api/ Shopping.Api/
# Low-memory build: no long-lived MSBuild/Roslyn servers, workstation GC.
ENV MSBUILDDISABLENODEREUSE=1 DOTNET_CLI_USE_MSBUILD_SERVER=0 UseSharedCompilation=false DOTNET_gcServer=0
RUN dotnet publish Shopping.Api/Shopping.Api.csproj -c Release -o /app --no-restore

# ---------- runtime ----------
FROM mcr.microsoft.com/dotnet/aspnet:10.0.16 AS runtime
WORKDIR /app
COPY --from=build /app .
# The storefront is served by ASP.NET Core from wwwroot (StorefrontHosting: SPA fallback, cache and security headers).
COPY --from=web /web/dist/frontend/browser ./wwwroot
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
# Non-root user provided by the official image.
USER $APP_UID
ENTRYPOINT ["dotnet", "Shopping.Api.dll"]
