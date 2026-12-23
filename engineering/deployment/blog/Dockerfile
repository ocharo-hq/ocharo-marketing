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
WORKDIR /spa
RUN corepack enable && corepack prepare pnpm@10.33.2 --activate
COPY --parents ocharo-marketing.frontend-services/./package.json ocharo-marketing.frontend-services/./pnpm-*.yaml ocharo-marketing.frontend-services/./.npmrc ocharo-marketing.frontend-services/./*/*/package.json ocharo-marketing.frontend-services/./*/package.json ./
# .npmrc reads ${WOD_PACKAGES_TOKEN}: the secret becomes that variable for this command only.
RUN --mount=type=secret,id=wod_packages_token,env=WOD_PACKAGES_TOKEN \
    --mount=type=cache,id=pnpm-store,target=/pnpm/store \
    pnpm install --frozen-lockfile --store-dir /pnpm/store
COPY ocharo-marketing.frontend-services/ ./
ARG APP_VERSION=0.0.0
ENV APP_VERSION=$APP_VERSION
RUN pnpm --filter @ocharomarketing/editorial build

# ---- Stage 2: publish the .NET API (no Node here; the SPA arrives from stage 1) ----
FROM mcr.microsoft.com/dotnet/sdk:11.0.100 AS build
WORKDIR /src
# The restore reads the project files alone, so a code change keeps its layer.
COPY --parents ocharo-blog.backend-services/./*.props ocharo-blog.backend-services/./NuGet.config ocharo-blog.backend-services/./*/*.csproj ocharo-blog.backend-services/./*.json ./
ARG TARGETARCH
# One build at a time holds the package cache, because NuGet's own locks stay inside a container.
RUN --mount=type=secret,id=wod_packages_token,env=WOD_PACKAGES_TOKEN \
    --mount=type=cache,id=nuget-packages,target=/root/.nuget/packages,sharing=locked \
    dotnet restore OcharoBlog.Api/OcharoBlog.Api.csproj -a $TARGETARCH -p:RestoreNoHttpCache=true
COPY ocharo-blog.backend-services/ ./
# the built SPA lands in wwwroot so `dotnet publish` bundles it into the output.
COPY --from=spa /spa/apps/editorial/dist ./OcharoBlog.Api/wwwroot/studio
# VCS_REF is the commit the publish workflow builds; Directory.Build.props appends it to the version.
ARG APP_VERSION=0.0.0
ARG VCS_REF
# The publish restores again, with the secret: a builder may drop the package cache and keep the layer above.
# It targets the image's architecture, because a portable publish ships the native files of every platform.
RUN --mount=type=secret,id=wod_packages_token,env=WOD_PACKAGES_TOKEN \
    --mount=type=cache,id=nuget-packages,target=/root/.nuget/packages,sharing=locked \
    dotnet publish OcharoBlog.Api/OcharoBlog.Api.csproj -c Release -o /app -a $TARGETARCH --no-self-contained \
    -p:RestoreNoHttpCache=true -p:BuildSpa=false -p:Version=${APP_VERSION} \
    && rm -rf */bin

# ---- Stage 3: runtime ----
FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS final
WORKDIR /app
# curl serves the deployment's /health probe; libfontconfig1 is what SkiaSharp's native library links.
RUN apt-get update && apt-get install --yes --no-install-recommends curl libfontconfig1 && rm -rf /var/lib/apt/lists/*
COPY --from=build /app ./
# SkiaSharp's native library links fontconfig; the build fails when it, or any library it needs, would not load.
RUN test -f libSkiaSharp.so && ! ldd libSkiaSharp.so | grep "not found"

# The SQLite store import-sqlite reads once, and blobs stored before WoD Files.
ENV ConnectionStrings__OcharoBlog="Data Source=/data/ocharo-blog.db" \
    Blog__DataRoot=/data
RUN mkdir -p /data && chown app:app /data
VOLUME ["/data"]

USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "OcharoBlog.Api.dll"]
