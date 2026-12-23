# ventures.ocharo-blog — Architecture

*Last updated: 2026-12-23*

```mermaid
flowchart LR
  Studio[Vue Studio /studio/] --> API[OcharoBlog.Api]
  API --> DB[(PostgreSQL blog: stories + revisions, topics, settings)]
  API --> Files[(WoD Files, or the local blob folder: images)]
  API --> Blobs[(Local blob folder: WebP copies made here)]
  Worker[Scheduled publishing job] --> DB
  API -->|server-rendered| Public[/ /journal/ /topics/ feed.xml sitemap.xml/]
  API -->|site.zip| Static[Any static host]
  CAT[Ocharo Catalogue /api/public/catalogue] -->|pieces| API
```

| Project | Responsibility |
|---|---|
| `OcharoBlog.Api` | Admin API (`/api/blog/*`), public site + preview controllers, Studio SPA fallback (`/studio/{**path:nonfile}`), local-pilot boundary |
| `OcharoBlog.Application` | `ArticleService` (validation, lifecycle, `PublishDueAsync`, revisions), `TopicService`, `SiteSettingsService`, `SiteRenderer` (encoded HTML, RSS, sitemap, robots), `SiteService` (live pages, preview, export) |
| `OcharoBlog.Infrastructure` | `MediaStore`, `CatalogueFeed` (60 s cache; an outage answers 503 on catalogue pages, a malformed product is left out and logged), `BrandKit` (60 s cache, degrades to site settings), `ScheduledPublisher` (run by the periodic job `scheduled-publishing`), `BlogSeeder` |
| `OcharoBlog.Persistence` | EF Core on PostgreSQL schema `blog`, bespoke SQL migrations, revision checks in a transaction, unique slugs, the one-time SQLite import |

## Brand

- `Blog:BrandBaseUrl` (dev `http://localhost:8287`) points at Ocharo Brand. When its public kit answers, the published on-light logo is copied into the blog media store by SHA-256 and replaces the settings logo, and the brand links replace the footer links — on live pages, previews and the static export alike.
- An active brand appearance with a link adds an event badge beside the logo on live pages and previews (the logo still links home); static exports leave it out because they cannot expire.
- Unreachable or unconfigured Brand service → the blog's own settings apply. `GET /api/blog/brand` tells Studio which source is live.

## Access

- The Studio and `/api/blog/*` admit a member of `Blog:OrganizationId` who has it as the active organization: reading
  needs the membership, saving the edit permission, going live the approve permission. The BFF resolves the session and
  checks its `X-Csrf-Token` first; public pages, session routes and technical routes pass untouched.
- A live export also admits a service token with the export scope, which stands for no person.

## Stories

- A text is refused with 400, naming the field and the character, when it holds what XML cannot: most controls, U+FFFE,
  U+FFFF or half of a surrogate pair. This covers every text of a story, a topic and the settings. An earlier release
  stored such characters, so a stored text is read without them, and the next save drops them.
- A renamed story keeps its former addresses. The links other stories hold to it and the featured story of the settings
  move with it; a save made on the old address at the same time stores the current one. A featured story that never
  existed is refused with 400.
- As it starts, the host takes over a rename v0.1.18 made after `migrate`: `blog.adopt_earlier_renames()` reads it from
  the story's history, moves the links and logs how many. A failure is a warning, and the next start tries again.

## Languages

- `ArticleDocument.Language` (en/uz/ru) + `TranslationKey` group editions; `POST /api/blog/articles/{id}/translate { language }` creates a linked draft.
- Public routes: English at `/…`, others at `/uz/…`, `/ru/…`; a language exists publicly once it has a published story (404 before). Each page links its editions with `hreflang` and a header switcher; interface strings come from the renderer's uz/ru/en table; topics carry uz/ru labels.
- A story joins a group when it is first translated. The group's key is the story's address, with `-2` and so on when
  another group holds that key; restoring an old revision keeps the group the story is in now.
- `/{lang}/feed.xml` per language; the static export writes `uz/` and `ru/` folders.

## Media

- An original is private: `/media/{sha256}` needs a signed-in person of the organization. A visitor gets a web copy only,
  `/media/{sha256}/preview` (1400 px) or `/media/{sha256}/preview/{480|900|1400}`, and only while the settings, the Brand
  logo or the cover of a published story shows the image. Each request asks again, so every media answer is `no-store`.
- A copy is WebP, upright and without the original's metadata, which may hold a place or a person's name.
- With `Files:BaseUrl` set, originals live in WoD Files once per SHA-256 under the app `editorial`, and a route redirects
  to a link that lives 15 minutes. An upload asks Files for the variants `s2`, `s4` and `s5` (480, 900, 1400 px).
- Files answers an asked width with the original when it made no variant, so Editorial asks once per file whether variants
  exist and makes the copy itself when none do. `MediaRenditions` makes each width once, two at a time, and keeps it
  under `previews/` in the local blob folder; a lost copy is made again.

## Public pages

- Pages read published stories only, in the language and publication they show.
- A page answers `no-cache` with an ETag, so an unchanged one costs a 304. Catalogue pages and previews stay `no-store`,
  since a withdrawn release disappears at once. A stylesheet or script whose address names its version
  (`/site.css?v=...`) is kept for a year.
- The former address of a renamed, published story answers 301 to the current one, in the Blog, Atlas and Wear. The 301
  is `no-cache`, since a story may take its old address back; an export holds current addresses only.
- `/sitemap.xml` lists the Blog in every published language, Atlas, Wear and the Catalogue, with the last change of each
  story; it exists once the site has a base URL. Atlas and Wear have their own `/{app}/feed.xml`.
- A page describes itself with Open Graph, a card image and, for a story or a piece, schema.org data.
- An address that names no page answers 404 without building the page it would have had. Atlas, Wear and the Catalogue
  answer with their own not-found page, the one their exports carry; the Catalogue's keeps the asked language.
- A catalogue page links to itself in each language of the release. A piece or a section may be missing in one, and an
  edition has another id there, so each language's release is asked, for two seconds at most.
- Atlas, Wear and the Catalogue import their fonts from Google Fonts with `display=swap`. The import holds back the first
  paint until Google's style sheet arrives (2 s late means 2 s later), so each page opens both font hosts first; the
  font files themselves hold nothing back. The Blog uses system fonts only.

## Enquiries

- A piece's form posts to `/api/public/inquiries`. With script it sends JSON and shows the answer in place; without, the
  browser posts the form and gets a page: the reference, or why it was refused with the form filled in again.
- Only a success that names a `reference` is Marketing's and counts as saved. Any other success, such as a page of a proxy,
  answers 503 "may already be saved" and leaves a warning with its status.
- `submissionId` keeps a repeated send from making a second enquiry: it stays after an answer that may have been saved
  (5xx, 429, a lost connection) and changes after a refusal.
- One visitor sends six a minute; the page a seventh gets says to wait, without the form. Every limit per address counts
  an IPv4 address, or the /64 an IPv6 connection holds.
- A JSON enquiry holds up to 12,000 bytes and goes to Marketing as it came, in UTF-8, so a Cyrillic letter counts two.
- It carries a service token for the scope `marketing.inquiries.relay` at the resource `Blog:MarketingBaseUrl`. Without
  a client secret it goes unnamed; when Identity gives no token in 3 s, it does too and a warning says so. Marketing
  counts the named relay apart from visitors who write to it directly, and an unnamed one by its address.
- A refusal or a failure is logged with its status and never with what the visitor wrote.
- A static copy has no form: with a base URL it links to the live piece's form, without one it keeps the contact links.

## Static exports

- `/api/blog/export/{site|atlas|wear|catalogue}.zip` holds one app: its pages, `404.html`, feed, sitemap, `robots.txt`,
  the image copies its pages name and `publication.json` with the site's base URL. The archive is written to a temporary
  file, and a missing image, piece photograph or edition file refuses the export and names it.
- One export is built at a time; the next waits 30 seconds, then answers 429.
- `scripts/build-public.py` in the frontend workspace turns an export into the artifact of one host. It points links to
  the other apps at `OCHARO_PUBLIC_{ATLAS,WEAR,BLOG,CATALOGUE}_URL`, or at the live site while those are unset, and moves
  canonical addresses to the app's own host. A link or image the artifact does not hold stops the build;
  `OCHARO_ALLOW_UNRESOLVED_LINKS=1` lets it pass with a list.

## Seed

An empty blog is seeded from the standalone journal at boot, whole or not at all: images first, then topics, stories and
settings in one transaction, so a boot that stops half way seeds again.

## SDK usage and extraction candidates

- Uses `WoD.Sdk.Beta.Be 11.0.23-beta` (settings files, local-run check, validated settings, blob storage, mediator registration) and `@wod-sdk-beta/fe 0.0.97` (HTTP client, router with basename, error boundary, icons, session-expiry notice, config seam, `AppShell`, app and account menus with link rows, sidebar and glass bottom bar, Ocharo theme with its frame glass, and colour mode).
- Serves `GET /api/runtime-config` for the Studio's apps menu; the Studio wears the [Ocharo frame](../architecture.md#ocharo-frame-and-app-links).
- The host reads `appsettings.Target.json` and, on a local run with `LOCAL_SETTINGS=true`, `appsettings.Local.json` through the SDK's `AddSettingsFiles`; the OpenAPI document maps only on a local run (`IsLocalRun`), never on a Development host with `DEPLOY_ENVIRONMENT`.
- Candidates for later extraction (shared with the Catalogue): revisioned document store, content-addressed media store, local-pilot boundary; blog-specific: scheduled-publication worker pattern, static-site export.
