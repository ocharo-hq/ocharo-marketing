# Transitions Gallery -- context

*Last updated: 2026-11-26*

Shared state for the chats on this work: `otto` (Sonnet entrance, status and replies), `ana` (Opus analyzer, data model and plan), `ian` (Sonnet build, driven by the developer). Each chat writes what it learns here.

## Goal

- Framing (developer, 2026-11-26): "the goal is to start our marketing apps now" -- the gallery is the first Marketing app piece built on that push.
- Build a Transitions Gallery in `ocharo-marketing`: one catalogue of reel transitions and animations that Claude, the scripts and Ocharo users share.
- Gate: read the sources, propose the data model and where the registry lives (repo file vs app DB), then wait for the developer's OK before building.
- Goal refined (developer, 2026-11-26, to `ana`):
  - one Claude chat builds the trendy transitions; it needs a gallery to choose from -- mocks only, white or gray frames are fine;
  - Claude must be able to push into the gallery a name, the animation and the Python code, for now;
  - an editing app comes later;
  - open: build it as an Ocharo app or a WoW2 app -- a possible own online video editor with a subscription later, free for Ocharo, which Ocharo Marketing uses directly for scheduled posts.
- Direction (developer, 2026-11-26, to `ana`): "video" does not fit as the name; probably 2 separate repos -- the editor stays only an editor, with a lot of its own code; a second editor on top of it works with trends specifically and keeps the main editor code out; trends start with IG Reels, which is what these transitions are for.

## Brief (developer, 2026-11-26)

- Registry: one record per style -- id, name, mechanic, use-for, energy, cut-on (kick / snare / onset), params + defaults, status (approved / mock / parked), preview GIF / MP4, render ref.
- Machine-readable export (JSON) so Claude and the Python builder read the same registry; the Python styles stay the render engine for now.
- Gallery UI: grid of looping previews, filter by energy / use / status, detail page with params.
- User flow: pick a transition per reel section; the selection saves as a section plan the builder can render.
- English UI only; follow the repo's `CLAUDE.md` and the WoW2 SDK conventions.

## Sources

Paths relative to `ocharo-ws/`.

| Source | Holds |
|---|---|
| `docs/video-styles.md` | style index 1-9, per-style params and status, new styles 10-16, candidate styles, shared rules, GIF recipe |
| `scripts/reel-styles/reel_styles.py` | render engine: shared helpers (`cover`, `ease`, `encode`, `frame_at`) and styles 1-6 (`demo_style1`..`demo_style6`) |
| `scripts/reel-styles/new_styles.py` | styles 10-16 as frame functions (`split_frame`, `marquee_frame`, `zoom_frame`, `flicker_frame`, `title_frame`, `strobe_frame`); video grid 15 lives in the reel builders |
| `scripts/reel-styles/build_pass_mocks.py` | styles 8 (`pass1_frame`) and 9 (`pass2_frame`) |
| `scripts/reel-styles/build_starboy*.py`, `build_full_apt.py` | reel builders chaining sections; style 7 open-out exists only inline here |
| `docs/video-styles/*.gif` | previews for styles 1, 2, 3, 4, 5, 6, 8, 9 only (270 × 480, 15 fps) |
| `workbench/photoshoots/2026-11-24-mediazone/post-production/drafts/reels/sonnet/v2-frame/*.mp4` | mock MP4s for styles 1-6, 8, 9 (the render refs the doc names) |
| same folder, whole reels | styles 10-16 have no standalone mock: they exist only as bars of `starboy_v2_6-styles.mp4` (15 bar 1, 10 bar 2, 11 bar 3, 12 bar 4, 13 bar 5, 14 bar 6) and `starboy_v3_strobe.mp4` (16 bar 3); style 7 only as the last bar of `apt-v2_full_8-bars.mp4` and `starboy_v1_6-bars.mp4` |
| `workbench/photoshoots/2026-11-24-mediazone/post-production/index/index.json` | shoot index, 754 assets; the builders resolve clips by `source-file` → `working-path` |
| `docs/music.md` | song grids and clean windows: APT. 149 BPM; Starboy bar 2.5766 s with kick offsets measured per bar |

## Facts gathered by `otto`

- Status today: approved 1, 2, 8, 9 (8 and 9 parked -- no pass-like footage); mock 3, 4, 5, 6; 7 built inline, no standalone mock; 10-16 mocks "awaiting discussion".
- Id collision: the "Candidate styles (not built)" table reuses numbers 7-11 for different names (zoom-through, split match, video grid, rhythm flicker, title card), most of them later built as 10-15 -- the registry needs stable ids, not doc numbers.
- Cut-on today: every style cuts on kicks except 13 Rhythm flicker (onsets: kick, snare, hat); 14 Title card also uses the bar start.
- Engine params are module constants and kwargs, hard-wired to the APT shoot: `BPM = 149`, `KICKS = (0, 1.5, 2.5)`, a `STILLS` id → file map, `SHOOT` and `MUSIC` paths, frame rects such as `(100, 390, 980, 1530)`; a section plan needs these lifted to inputs (music grid, media refs, section start).
- Shared output rules: 1080 × 1920, 30 fps, H.264 + AAC 48 kHz, white `#FFFFFF` canvas, swap pop 1.06 → 1.00 over 5 frames.
- "Alternating" (style per 2-bar section, ending on a single frame or full grid) is "not built yet" -- the section-plan renderer is new work.

## Facts checked by `ana` (2026-11-26)

- `otto`'s facts above hold against the sources; the rows below add or correct.
- Nothing of the engine is in git: `docs/video-styles.md`, `docs/video-styles/*.gif` and `scripts/reel-styles/*.py` are untracked in `ocharo-ws`.
- Shoot media, mock MP4s and the licensed music sit under `ocharo-ws/workbench/`, which `ocharo-ws` ignores -- local only.
- `STILLS` keys (`253`, `441`) are positions in the `selects/photos` listing, not shoot index ids; index ids read `{stream}-{source stem}` (`bts-IMG_9131`) -- a plan must reference media by shoot + index `id`.
- The kick grid differs per song: APT. in beats (`0, 1.5, 2.5` at 149 BPM), Starboy measured per bar in frames (`BK`, 6-7 kicks a bar, extras at +30 / +39, snares on bar start and +9) -- a plan needs measured cut points per bar, not BPM alone.
- Each style's choreography -- cut frames, stills, push directions, grid states -- is hard-coded per section (`S2_STATES`, `S3_BAR5`, `S5_SEQ`): it is section content, not a style parameter.
- Code names differ from doc names: style 1 `framed single` / Crop-in, 2 `framed multi` / Grid build, 4 `contact sheet` / Proof sheet, 8 `pass1` / Relay grid, 9 `pass2` / Relay push.
- Styles end in different states (full-bleed, single frame, 2 slots, 2 × 2 grid, black, text) -- chaining two sections needs that state on each record.
- Blinds is limited to 1 section per reel.
- `ocharo-trends` catalogues short-form trend formats, transitions included (outfit swap) -- a style may cite a trend slug as its reference.

## Marketing repo state

- Apps (`engineering/codebase/ocharo-marketing.frontend-services/apps/`): `web` (desk), `editorial`, `atlas`, `wear`, `blog`, `catalogue`.
- Backend: `ocharo-marketing.backend-services` (Clean Arch -- `Api`, `Application`, `Domain`, `Infrastructure`, `Persistence`, `tests`).
- Planning: `engineering/planning/backlog.md`, `engineering/planning/version-track/v0.1/v0.1.md`; product docs under `product/`.
- Uncommitted work from another lane sits in `ocharo-blog.backend-services`, `ocharo-marketing.backend-services` (`Api`, `Application`, `Infrastructure`, `Persistence`, `tests`, `Directory.*.props`), `engineering/deployment/*Dockerfile` and `.github/workflows`; untracked `product/marketing/reels.md` and `output/` -- not ours; never revert or stage it.
- Desk `apps/web`: Vue on `@wow-two-beta/fe` 0.0.45 and `lucide-vue-next`; areas `automation`, `channels`, `connections`, `delivery`, `posts`, `products`, `results` under `src/presentation/`.
- The desk and editor still start in Uzbek with a language choice; English-only is the rule, the switch is later work.
- `ocharo-assets` owns the former Motion experiment and reusable models -- a candidate home for preview media or the render engine; Platform owns canonical brand facts.

## Open for `ana`

- Registry home: repo file (JSON / YAML in git, exported) vs Marketing app DB (seeded, exported) vs both.
- Stable style id scheme and how doc numbers map to it.
- Where preview media lives and is served from (`ocharo-ws` docs, `ocharo-assets`, Marketing public assets, WoW2 File Storage later).
- Which app hosts the gallery (`web` desk, `editorial`, or a new app) and which WoW2 SDK pieces it uses.
- Section plan shape: reel → music grid → sections (bars, style id, param overrides, media refs) the Python builder renders.

## Decisions

- None yet.
