# Local Ocharo Marketing runtime

*Last updated: 2026-12-23*

## Supported pilot

The supported runtime is PostgreSQL and private files behind sign-in. API binds HTTPS 8276 (HTTP 8277 stays reserved); Vue binds HTTPS 8358. Marketing signs in through Ocharo's Identity as BFF client `marketing`, on this machine the instance at `https://localhost:8404`. Private routes need membership of `Marketing:OrganizationId`, writes `marketing:edit` and publication actions `marketing:approve`; `/api/public/*` and the technical routes stay anonymous. Writes require the same origin or the explicit local Vite origin on port 8358; unrelated browser origins are rejected.

Run the backend from its solution directory in a managed terminal:

```bash
dotnet watch --non-interactive --project OcharoMarketing.Api/OcharoMarketing.Api.csproj run --launch-profile https
```

Run the frontend from `ocharo-marketing.frontend-services/` with Node 24.11.0 and pnpm 10.33.2 on PATH:

```bash
pnpm dev
```

## Local settings

The `https` launch profile sets `ASPNETCORE_ENVIRONMENT=Development` and `LOCAL_SETTINGS=true`, so the run reads
`OcharoMarketing.Api/appsettings.Local.json` after `appsettings.Development.json` through the SDK's `AddSettingsFiles`.
The file is gitignored and excluded from image builds; tests, review scripts and containers never read it.
`appsettings.Development.json` holds deployable defaults only.
Machine values belong in the local file:

```json
{
  "Identity": {
    "Client": {
      "Authority": "https://localhost:8404",
      "ClientId": "marketing",
      "ClientSecret": "<the marketing client's secret>",
      "CookieName": "__Host-ocharo-marketing",
      "PostSignOutRedirectPath": "/"
    }
  },
  "Marketing": {
    "OrganizationId": "<Ocharo's organization id in that Identity>",
    "CatalogueBaseUrl": "https://localhost:8278"
  }
}
```

Startup refuses without the client block or `Marketing:OrganizationId`, and with a key the settings do not name. Without
`Marketing:CatalogueBaseUrl`, a catalogue sync is refused and an enquiry's product stays unverified. Provider
credentials stay in environment or local secret configuration. A deployed target's settings mount as
`appsettings.Target.json`.

On this host Node 24 lives at `/Users/max/.nvm/versions/node/v24.11.0/bin`. The system's default Node 20 does not meet the workspace engine requirement. Keep runtimes attached to managed sessions and inspect readiness before handing over their URLs.

## Build and package

The API's default `BuildSpa` target installs from the frozen lockfile, typechecks/builds Vue, copies the complete `apps/web/dist` to `wwwroot`, and refreshes publish content. Set `BuildSpa=false` only when another verified stage supplies matching SPA output. Backend-only tests may use that switch while frontend changes are tested independently.

The build removes the exact evaluated `wwwroot` content items before replacing Vite output, then includes the current files. This keeps removed asset hashes out of incremental build and publish manifests. Two consecutive stale-file regression builds and publishing passed with the existing `obj` cache; evidence is in `engineering/operations/verification/incremental-spa-build.json`.

Fonts are embedded for deterministic offline rendering; their notice/license files accompany output. Playwright Chromium is required for PNG/PDF rendering. Provider calls are not needed to render existing product assets.

`deployment/Dockerfile` and `deployment/blog/Dockerfile` build the deployed images ([Wheelhouse](#wheelhouse)). Startup needs `Identity:Client:*` and `Marketing:OrganizationId`, which `deployment/docker-compose.yml` does not set.

## Durable data

Both APIs keep their state in PostgreSQL: Marketing in schema `marketing`, Blog in `blog`, each with its sign-in sessions in `{app}_cache` and its Data Protection key ring in its own schema. Bespoke SQL sets own both schemas (`Persistence/Migrations/`); a local run applies them at boot, a deployed boot only checks levels, and the deploy's `migrate` step applies them. A local run needs `DatabaseSettings:ConnectionString` in `appsettings.Local.json` and Identity's set in the same database, since both sets key into Identity's organizations and people. Private blobs stored before WoD Files stay under `App_Data/` locally and `/data` deployed; neither belongs in source control or public `wwwroot`. The daily job `marketing-write-operations` deletes completed write-operation rows older than 30 days and takes no setting.

Draft revisions also preserve title, subtitle, fabric selection, scale and placement for reopening the same editable card. Approved export ZIPs are keyed by draft and revision. Editing invalidates current approval without changing previous revision contents or schedule snapshots. Local render jobs use frozen HTML; expired rendering leases may retry. Interrupted external image work becomes unknown and requires provider inspection before another paid operation.

## Providers and publishing

Provider configuration is server-side under `Providers:OpenAi`, `Providers:Gemini`, `Providers:Telegram`, `Providers:X`, `Providers:Instagram`, and `Providers:WhatsApp`. All provider options default disabled. Store credentials in environment or local secret configuration, never tracked files. HTTP provider logging and redirects are disabled.

Image and text preparation run only after explicit configuration and a user command. No live provider was invoked during implementation verification. A plan goes out only after an operator queues it on a verified connection, while `Marketing:EnableLivePublishing` is on; it defaults to false. At a stop, a post being sent gets `Marketing:Publication:ShutdownGrace` (5 s) to end, else it is kept as `unknown` for a person to settle. Configured credentials are not proof of provider connectivity or publication.

A queued post more than `Marketing:Publication:MaximumLateness` (6 h) late is held, not sent. A send that fails for a
passing reason is tried again after `RetryDelay` (1 min), twice as long each time up to 30 min, at most
`MaximumAttempts` (10) times within that lateness. `ClaimLease` (10 min) must exceed 5 minutes.

## Wheelhouse

`deploy.yml` (descriptor 2, `product: ocharo`) and `.github/workflows/publish-docker-image.yml` (the shared
`delivery.yml` of `wow-two-platform.pipelines` at tag `v0.18.0`, and the only CI file) put Marketing in Wheelhouse
beside Platform and Studio. Both hosts sign in through Ocharo's Identity, which `ocharo-platform`'s descriptor deploys.

| Service | Image | Serves | Site | Volume at `/data` |
|---|---|---|---|---|
| `marketing` | `deployment/Dockerfile` | Marketing API and the operator desk (`apps/web`) | `marketing`, behind sign-in | `marketing-data`: blobs stored before Files; the SQLite store until imported |
| `blog` | `deployment/blog/Dockerfile` | Editorial API: the public renderer (`/`, `/journal`, `/topics`, `/atlas`, `/wear`, `/catalogue`), the `/studio/` editor and its API | `blog`: the renderer public, the editor behind sign-in | `blog-data`: blobs stored before Files; the SQLite store until imported |

- Marketing is Identity client 3 and Editorial client 4, at fixed indexes in `ocharo-platform`'s `deploy.yml`. Each host
  links `Identity:Client:Authority` and `ClientSecret` with `from` to keys that descriptor declares.
- `blog` and `marketing` each link `Identity:Resource:Uri` to their own site: the audience of the Editorial's export
  tokens, and of the Blog's enquiry relay to Marketing. `blog` links `Blog:DeskBaseUrl` to Desk's site.
- Owner keys, per environment: `Marketing:OrganizationId` and `Blog:OrganizationId`, Ocharo's organization id in that
  environment's Identity; on `identity`, each client's `RedirectUris:0` `{site}/api/identity/callback` and
  `PostSignOutRedirectUris:0` `{site}/`, and `Identity:Server:Resources:6:Uri`, Marketing's site URL with the slash.
  A deploy refuses without them.
- Private routes need membership of the bound organization, writes `{marketing,editorial}:edit`, publication actions
  `{marketing,editorial}:approve`. `/api/public/*`, the technical routes and the Blog's published pages and media stay
  anonymous; `/preview` and unpublished media stay private.
- Both services `need` PostgreSQL; Wheelhouse fills `DatabaseSettings:ConnectionString` and, for the `migrate` step,
  `Migrations:ConnectionString` from the target's `ocharo_{env}`. Sessions and key rings live there, so a restart or
  deploy keeps everyone signed in.
- Revocation signals: each host links `Identity:Client:SignalUrl`, and `blog` also `Identity:Resource:SignalUrl`, with
  `from` to the owner keys `ocharo-platform`'s `identity` declares. Marketing's generation jobs record who asked: losing
  access stops one, and signing out leaves it running. Editorial's token deny list lives in memory, so a restart forgets it
  and a token's own lifetime stays the limit.
- Editorial calls Desk's background removal as itself with an Identity service token (`desk.remove-background`), having
  checked the person's `editorial:edit` first. `Blog:DeskBaseUrl` links to Desk's site; unset, removal reads unavailable.
- Cross-origin writes stay refused. Behind the ingress each host trusts forwarded headers from loopback and
  `Deployment:TrustedProxies` only.
- Wheelhouse derives the two required settings, `AllowedHosts` and `Deployment:TrustedProxies`. The `OcharoApps:*` menu
  links are the optional `url` keys. The cross-app origins link with `from` to each app's site: `Marketing:CatalogueBaseUrl`,
  `Marketing:BlogBaseUrl`, `Blog:CatalogueBaseUrl`, `Blog:BrandBaseUrl` and `Blog:MarketingBaseUrl`.
- The Marketing image has no browser, so card PNG/PDF rendering is unavailable on a deployed host; providers and live
  publishing stay off by default.
- Atlas, Wear, Blog and Catalogue static builds take a published export: an archive a signed-in editor downloaded
  (`OCHARO_EXPORT_ARCHIVE`), or a live fetch with the `public-build` client's service token (`editorial.export`,
  `OCHARO_EXPORT_CLIENT_SECRET`), which nothing stores in CI. On a deployed host the Editorial's public renderer serves
  published revisions at runtime. CI builds them from fixtures.
- CI runs each backend's tests, both frontends' scripts, the fixture builds, the compose validation and the descriptor
  check (the pipelines' `release.py validate` and `deployment/tests`), each when its paths change; `renovate/**`
  branches and pull requests run CI only. CI and the image builds need the Actions secret `WOD_PACKAGES_TOKEN`.
  Publication builds the changed images as `ghcr.io/ocharo-hq/ocharo-marketing/{marketing,blog}`, and a `main` build
  releases `vX.Y.Z`.
- Noindex stays until the owner's launch decision.

## Release v0.1.19

Marketing and Blog each take migration `003`. Each image holds its web app, so Marketing's API and desk ship together,
as do the Blog's API and Editorial: a plan is queued only with the time its operator saw (`expectedScheduledAt`), which
the earlier desk does not send.

### Before the deploy

- Settings: remove `Marketing:PlatformBaseUrl` and `Marketing:BrandSlug` from every environment. Both are gone, and an
  unknown key stops the start. `Blog:PlatformBaseUrl` stays.
- Blog settings: the start now also refuses an unknown key, a bad `Blog:BrandSlug`, `Blog:MaximumImageBytes` above
  20 MiB and a `Blog:MarketingBaseUrl`, `Blog:DeskBaseUrl` or `Blog:CatalogueAdminUrl` that is not HTTPS.
- Identity: deploy `ocharo-platform`'s descriptor, which lets client 4 ask for the scope `marketing.inquiries.relay`,
  and type `Identity:Server:Resources:6:Uri`. Until Identity grants the scope, enquiries reach Marketing unnamed, and
  all Blog visitors share one limit of 8 a minute instead of the relay's 60.
- Connections verified by an earlier release hold no public channel name. Verify one again before a `t.me/{name}/…` or
  `x.com/{name}/status/…` address can confirm its post; a bare id, `t.me/c/…` and `x.com/i/…` work without.

### Rehearsal

Run each service's `migrate` from the release's image on a copy of live data, with `Migrations:ConnectionString`
pointing at the copy, and read the warnings in PostgreSQL's log: they name each corrected row.

Marketing's run first refuses every row the new shape cannot hold, naming the place and the count, and changes nothing.
What it changes without refusing shows only before the run, so read it on the copy first:

```sql
SET default_transaction_read_only = on;

-- A. Repeated plans: all but one of each group become cancelled, and so does a delivery of theirs nobody sent.
SELECT draft_id, draft_revision, json ->> 'channel' AS channel, scheduled_at,
       string_agg(id || '=' || status, ' ') AS plans
FROM marketing.schedules WHERE status <> 'cancelled'
GROUP BY 1, 2, 3, 4 HAVING count(*) > 1;

-- B. A cancelled plan whose delivery still waits: the run cancels it with its plan; one whose sending had begun
-- becomes 'unknown', for a person to settle.
SELECT s.id AS plan, o.id AS operation, o.status, o.due_at,
       CASE WHEN o.dispatch_started_at IS NULL THEN 'cancelled' ELSE 'unknown' END AS after_run
FROM marketing.publication_operations AS o JOIN marketing.schedules AS s ON s.id = o.schedule_id
WHERE s.status = 'cancelled' AND o.status IN ('queued', 'held', 'running');
```

- A database that ran an earlier draft of Marketing's `003` (a local one: no release carried it) rolls back to level 002
  and applies again.
- Marketing's `003` commits statement by statement, so a stopped run is safe to run again.
- Between `migrate` and the restart, the earlier Marketing image answers 500 to a new plan, a slot fill and a sync that
  adds a product, 404 to an enquiry sent before, and shows default automation settings whose changes are lost. The new
  host takes over the enquiries saved meanwhile.
- `003-story-integrity` is a contract since `v0.1.19`: the release before keeps serving and saving while it is applied.
  It waits up to five seconds a try for open saves, three tries, then `migrate` exits `3` (busy) with nothing changed:
  run it again.
- A story renamed between `migrate` and the switch keeps its old address: the new release takes such renames over as it
  starts and logs how many. A rename the old release makes in its last seconds, after that start, is taken over at the
  next start, so restart `blog` once if someone renamed a story during the deploy.
- In that window the old release answers 500 to translating a story whose address has about 90 characters. Nothing is
  saved; translate it again after the switch.

### Going back

`v0.1.18` refuses to start on either migrated schema. Run each service's rollback first, with the `v0.1.19` image, which
holds its `Rollback.sql`:

```bash
dotnet OcharoMarketing.Api.dll migrate rollback --set marketing --to 2 --confirm <database>
dotnet OcharoBlog.Api.dll migrate rollback --set blog --to 2 --confirm <database>
```

Marketing's rollback loses an enquiry's unverified-piece mark, the automation settings' revision, a product's withdrawn
mark, finished card documents and write operation ids; a plan the run cancelled stays cancelled.

## PostgreSQL move

Each environment moves its SQLite data once, after the first deploy that brings PostgreSQL (`v0.1.11` on dev). The
deploy's `migrate` step creates the empty schemas; until the import runs, each app answers its data routes and the
public Blog 503 `import_pending`, and its seeds and workers skip their work. Run per service, from that release's image,
with the service's rendered settings and its `/data` volume mounted:

| Step | Command | Expect |
|---|---|---|
| 1 | `dotnet OcharoMarketing.Api.dll import-sqlite --dry-run` | exit 0, `import-result` outcome `verified`, every table `matches` |
| 2 | `dotnet OcharoMarketing.Api.dll import-sqlite` | exit 0, outcome `imported`, the store renamed `*.imported-<UTC>.db` |
| 3 | `dotnet OcharoBlog.Api.dll import-sqlite --dry-run` | exit 0, `verified` |
| 4 | `dotnet OcharoBlog.Api.dll import-sqlite` | exit 0, `imported` |
| 5 | restart both services | the Files backfill runs; data routes answer |

- The verb copies every table in one transaction, compares per-table row counts and SHA-256s of the canonical rows
  read back from PostgreSQL, and commits only on a full match; its last line `import-result {json}` carries counts and
  hashes, never row data.
- The Blog's verb corrects the copied rows as `003-story-integrity` corrects a store already in PostgreSQL: it runs the same
  file over them before they enter `blog`. Each correction is a `corrected:` line on stderr with its count and keys; a
  row no rule can correct ends the run with exit `2` and the count of such rows.
- The Blog's verb opens the store read-only and refuses a table or a column it does not know that holds data. One run
  goes at a time. A dry run does all of it, rolls back and renames nothing; a real one renames the `-wal`, `-shm` and
  `-journal` files with the store, the `.db` last. A store whose rows are all in `blog` already is only retired.
- Exit `0` done, nothing to import, or already imported; `1` refused (a non-empty target holding other rows); `2`
  failed, rolled back (a mismatch, or an organization or person id Identity does not hold, named by table, column and
  count).
- The retired store stays on the volume as the rollback copy until the volume is dropped after the Files migration.
- Writes the old release accepts between the `migrate` step and the restart stay only in the SQLite store; the import
  reads the store after the restart, so they are copied too.
- Prod runs the same steps after its deploy, with the same verbs.
