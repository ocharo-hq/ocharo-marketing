# Backlog

*Last updated: 2026-12-23*

## Features

| Feature | State | Spec |
|---|---|---|
| Editorial and public apps | shipped v0.1 | [features](../../product/features/features.md) |
| Marketing operations | shipped v0.1 | [features](../../product/features/features.md) |
| Catalogue publication | shipped v0.1 | [features](../../product/features/features.md) |
| Named responsive web catalogues | shipped v0.1 | [features](../../product/features/features.md) |
| Operator languages | planned | [features](../../product/features/features.md) |
| Ocharo suite frame and app links | shipped v0.1 | [features](../../product/features/features.md) |
| File storage in WoD Files | shipped v0.1 | — |

## Specced next

ChatGPT builds these in the pull order of wow-two-ws `system/sessions/events-integration/tasks/tasks.md`; each row's spec is its id in the named file there. Delete a row when it ships, with any older row it covers.

| Item | Type | Notes |
|---|---|---|
| O04 Editorial calls the Image service; Desk drops its relay | engineering | spec in `tasks-platform.md` |
| O10 One public catalogue feed for Marketing and Blog (E4) | engineering | spec in `tasks-platform.md`; Marketing reads Catalogue alone, Blog still has `Blog:PlatformBaseUrl` and its Desk feed |
| O11 Post drafts move from Desk to Marketing | engineering | spec in `tasks-platform.md`; the migration it adds takes `004`, as `003` is used |

## Delivery

| Item | Type | Notes |
|---|---|---|
| Add campaign motion to website product cards | `product` | **Very important.** Add to the main Ocharo website and evaluate for collection pages. [Brand site concept](../research/brand-site-concept.md#campaign-motion-in-the-product-grid) · [Instagram Reel](https://www.instagram.com/reel/Da_gM5sta4l/) |
| Channel onboarding and OAuth token lifecycle | `feature` | Account-specific scopes, authorized tests, secure refresh and revocation. The [delivery increment](../architecture/delivery-increment.md) is built; external execution stays disabled. |
| Authorized publication and reconciliation | `feature` | Durable stage checkpoints, a concrete destination, provider receipts. |
| Actual metrics and manual observations | `feature` | Proven metric semantics, timestamps, unavailable states. |
| T03–T06 templates and motion | `feature` | Suitable real assets, readable proofs, selected designs. |
| Hosted access for the SMM operators | `product` | Authenticated operators, backups, protected assets, deployment evidence. |
| Newsletter capture and story-to-campaign preparation | `feature` | Kept from the [historical Blog backlog](../research/previous-work/blog/backlog.md); account needs in [external setup](../research/previous-work/external-setup.md). |
| Reusable SDK capability vectors | `engineering` | Complete inventory, package verification, consumer adoption ([SDK extraction](../architecture/sdk-extraction.md)). |
| Merge or keep an independent generalized product | `product` | Decide from observed use and the maintenance boundary. |

## Marketing desk

| Item | Type | Notes |
|---|---|---|
| A copied post keeps the original's card images | `fix` | They show the old title until they are rendered again, and a new render is headed "Copy of …" until the post is renamed (`MarketingService.DuplicateAsync`). |
| The phone's More badge hides its icon | `fix` | From about 100 new enquiries; cap the count at "99+" (`packages/connect/src/PhoneNav.vue`). |

## Public sites

| Item | Type | Notes |
|---|---|---|
| Atlas, Wear and Catalogue load their fonts from Google | `fix` | `publications.css` imports DM Sans and Manrope from Google Fonts, which blocks the first paint; serve them with the site. |
| Unused classes in the Blog's theme | `engineering` | `.section-note`, `.desktop-break` and `.article-contact` in `Theme/site.css` style nothing the renderer writes. `apps/blog/public/och-style.css` repeats them, and the archive build `och-build.mjs` still writes `desktop-break`. |

## SDK gaps

Each is a fix for the SDK, not a product workaround; the narrow product adapter stays until a published release closes the gap.

| Item | Type | Notes |
|---|---|---|
| `FilePickerProps` lacks the native `accept` attribute | `engineering` | Strict Vue templates reject it (still open in 0.0.41). Adapter `apps/web/src/presentation/products/MediaPicker.vue`; delete it once the SDK declares `accept`. |
| `SelectPickerTriggerProps` lacks `aria-label` | `engineering` | Strict Vue templates reject it (still open in 0.0.41). Adapter `apps/web/src/presentation/common/PickerTrigger.vue`; delete it once the SDK declares native accessible naming. |
| `MarkdownEditor` view-mode labels have no locale key | `engineering` | Editorial's translated selector hides the SDK one (`SectionTextEditor.vue`) until the SDK localizes them. |
| The router exposes no app-wide unsaved-work state | `engineering` | `useNavigationBlocker` guards navigation only, so a frame cannot hold sign-out on it. Registry `packages/connect/src/UnsavedWork.ts` goes once the SDK exposes the blockers' combined state. |
| `SelectPicker` lacks native `required`, `fieldset[disabled]` inheritance and `aria-label` | `engineering` | Adapter `packages/connect/src/MarketingSelect.vue`; delete it once the SDK picker validates, inherits disabled state and takes accessible naming (still open in 0.0.41). |
| `MIGRATION.md` skips published versions | `engineering` | No rows for 0.0.29, 0.0.30 or 0.0.37 onward; the SDK records every published version. |
| The stored-JSON preset reads numbers as enum values | `engineering` | `StoredJsonOptionsFactory` allows them, so Marketing keeps its own `MarketingJson`, which refuses them. Once the package refuses them too, compare the two against stored rows and swap. |

## Identity follow-ups

| Item | Type | Notes |
|---|---|---|
| A removed person's queued publication | `product` | Editorial's `ScheduledPublisher` and Marketing's `PublicationBackgroundService` record no person, so a removed person's scheduled story or plan still publishes. Decide whether a removal withdraws them before live publishing turns on. |
| Local containers boot alone | `fix` | `deployment/docker-compose.yml` and `deployment/blog/docker-compose.yml` set no `Identity:Client:*` or organization id, and run no PostgreSQL with Identity's set. |
| SDK BFF session strategy | `engineering` | `@wod-sdk-beta/fe` 0.0.38+ ships a BFF session strategy that may replace the hand-rolled `packages/connect/src/session.ts`; check it covers CSRF, the identity-change rule and return paths ([architecture](../architecture/architecture.md#sign-in-and-session-expiry)). |
| Blog's `config check` reads Identity keys while building | `fix` | A missing `Identity:Client:Authority` or `Identity:Resource:Uri` crashes the verb instead of reporting a finding, because `AddAccess` reads them at registration; validate them as settings instead. |
| Public writes inside the BFF | `engineering` | Each host branches `/api/public/*` around `UseIdentityBff`, whose antiforgery check refuses a signed-in visitor's form; an SDK exemption for public writes replaces the branch. |
| Page headings carry the navigation label | `fix` | Pages keep editorial headlines ("Each channel's purpose") as `<h1>`; align with the shell convention when the pages are next reworked. |
| Each app keeps its own Data Protection key store | `engineering` | Marketing and Blog each carry a `PostgresXmlRepository`; a release after the 11.0.23 pin has `AddPostgresDataProtectionKeys`. Re-pin and adopt it, carrying the keys over, or members sign in again. |

## Convention sweep

WoD convention breaks, most found on 2026-11-09, grouped by theme; the top row is the next to pull. Each id is a row of the [sweep](../research/convention-sweep.md).

| Item | Type | Notes |
|---|---|---|
| Marketing services return `Result` | `engineering` | Marketing's services and repositories raise the SDK `AppException`, which the mediator turns into a result; return `Result<T>` instead. Follows M-20 ([sweep](../research/convention-sweep.md)). |
| Marketing's main services have no Application contract | `engineering` | The posting, publication, records, automation and catalogue sync services are plain classes in Infrastructure that callers take by type; give each an interface in Application. |
| Blog services and rendering placement | `engineering` | Blog's services and site rendering still sit in Application; move behaviour to Infrastructure as Marketing's handlers are. |
| Retire the SQLite volumes | `engineering` | Once `import-sqlite` has run on dev and prod for Marketing and Blog, drop the `marketing-data` and `blog-data` volumes, the legacy SQLite settings, the import gate and verbs, and `Microsoft.Data.Sqlite`. |
