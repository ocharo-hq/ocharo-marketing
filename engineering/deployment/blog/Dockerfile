# syntax=docker/dockerfile:1

# The `blog` service of deploy.yml: the Editorial API, its public renderer and the /studio/ editor. The renderer is
# public; the editor signs in through Ocharo's Identity. State, sessions and the Data Protection key ring live in
# PostgreSQL (schemas `blog`, `blog_cache`); /data keeps the SQLite store `import-sqlite` reads once and the blobs
# stored before WoD Files.
#
# Multi-stage build: ONE image serving the .NET API + the Editorial SPA. The build context MUST be
# engineering/codebase/, which holds BOTH ocharo-blog.backend-services and ocharo-marketing.frontend-services, whose
# apps/editorial is the /studio/ editor.
#
# The restores read GitHub Packages (NuGet.config and .npmrc hold no token) with the BuildKit secret
# wod_packages_token, mounted only for the RUN that installs or publishes and kept out of every layer. The shared
# publish workflow passes it; a local build:
#
#   WOD_PACKAGES_TOKEN=... docker buildx build --secret id=wod_packages_token,env=WOD_PACKAGES_TOKEN \
#     -f engineering/deployment/blog/Dockerfile -t ocharoblog engineering/codebase
#
# A bare `docker run` does not boot: the host needs the target's PostgreSQL and Identity settings.

# ---- Stage 1: build the Vue workspace ----
FROM node:24.11.0-alpine AS spa
ARG APP_VERSION=0.0.0
ENV APP_VERSION=$APP_VERSION
WORKDIR /spa
RUN corepack enable && corepack prepare pnpm@10.33.2 --activate
COPY ocharo-marketing.frontend-services/ ./
# .npmrc reads ${WOD_PACKAGES_TOKEN}: the secret becomes that variable for this command only.
RUN --mount=type=secret,id=wod_packages_token,env=WOD_PACKAGES_TOKEN pnpm install --frozen-lockfile
RUN pnpm --filter @ocharomarketing/editorial build

# ---- Stage 2: publish the .NET API (no Node here; the SPA arrives from stage 1) ----
FROM mcr.microsoft.com/dotnet/sdk:11.0.100 AS build
ARG APP_VERSION=0.0.0
WORKDIR /src
COPY ocharo-blog.backend-services/ ./
# the built SPA lands in wwwroot so `dotnet publish` bundles it into the output.
COPY --from=spa /spa/apps/editorial/dist ./OcharoBlog.Api/wwwroot/studio
# The publish restores, so it takes the secret (WoD.* comes from GitHub Packages).
# VCS_REF is the commit the publish workflow builds; Directory.Build.props appends it to the version.
ARG VCS_REF
RUN --mount=type=secret,id=wod_packages_token,env=WOD_PACKAGES_TOKEN \
    dotnet publish OcharoBlog.Api/OcharoBlog.Api.csproj -c Release -o /app -p:BuildSpa=false -p:Version=${APP_VERSION}

# ---- Stage 3: runtime ----
FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS final
WORKDIR /app
# curl serves the deployment's /health probe; libfontconfig1 is what SkiaSharp's native library links.
RUN apt-get update && apt-get install --yes --no-install-recommends curl libfontconfig1 && rm -rf /var/lib/apt/lists/*
COPY --from=build /app ./
# SkiaSharp's native library links fontconfig; the build fails when it, or any library it needs, would not load.
RUN arch="$(dpkg --print-architecture | sed 's/amd64/x64/')" \
    && lib="/app/runtimes/linux-$arch/native/libSkiaSharp.so" \
    && test -f "$lib" \
    && ! ldd "$lib" | grep "not found"

# The SQLite store import-sqlite reads once, and blobs stored before WoD Files.
ENV ConnectionStrings__OcharoBlog="Data Source=/data/ocharo-blog.db" \
    Blog__DataRoot=/data
RUN mkdir -p /data && chown app:app /data
VOLUME ["/data"]

USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "OcharoBlog.Api.dll"]
