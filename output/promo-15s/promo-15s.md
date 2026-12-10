# Ocharo promo — 15 s motion piece

*Last updated: 2026-10-27*

Draft brand promo for Instagram Reels and Telegram: 1080×1920, 30 fps, H.264, silent.
`ocharo-promo-15s.mp4` is the render; `ocharo-promo-15s.html` is the source and plays in a browser as a looping preview.

## Storyboard

| Time | Scene |
|---|---|
| 0.0–3.0 s | Needle mark, then "Clothing, *textiles* and stories from Uzbekistan." line by line; a vermilion running stitch underlines it |
| 2.8–4.8 s | Six textile strips fall in and scroll against each other like warp threads |
| 4.8–8.1 s | The atlas strip widens to full screen; adras and beqasam wipe in, each with a numbered tag |
| 8.1–11.1 s | "Uzbek textiles in" — *dresses*, *chapans*, *jackets* cycle through one slot, filled with textile textures |
| 11.1–15.0 s | Charcoal iris, ikat bands, the reverse wordmark written left to right, "Contemporary Uzbek fashion", `@ocharostile` |

## Sources

- Copy uses recorded brand facts only: the brand README line, the garment list, the seeded descriptor and the Instagram handle. The brand has no recorded tagline, so the video invents none.
- Palette and type follow the Brand seed: ink `#20211E`, ivory `#F8F7F3`, vermilion `#DD492F`, stone `#646760`; Georgia with Helvetica Neue labels.
- Logos: `ocharo-symbol-ink.png` and `ocharo-wordmark-reverse.png` from Platform's logo family draft v4 (pending review).
- Textures: Studio's material library. Its manifest records them as AI-generated textile studies, not scans of Ocharo's fabrics. Swap in real fabric photography before public use.

## Rebuild

From `ocharo-ws/workbench`, with Studio's Playwright installed:

```bash
OCHARO_PLAYWRIGHT_MODULE=$PWD/ocharo-studio/engineering/codebase/ocharo-studio.frontend-services/node_modules/playwright node ocharo-marketing/output/promo-15s/render.cjs
```

`--stills=1.0,9.0,14.9` writes single frames to `stills/` instead of the video. All timing lives in `seek(t)`, so every frame is deterministic.
