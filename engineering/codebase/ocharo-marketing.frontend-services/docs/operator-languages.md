# Operator languages

*Last updated: 2026-12-23*

Marketing desk and Editorial speak English only. Both start in `en` whatever language the browser prefers or an earlier
visit stored, and the account menu offers no choice.

The interface language covers navigation, labels, workflow messages, accessible names, dates and the SDK's own wording.
Authored content is separate: article and post languages, catalogue text, product names, captions, alt text, filenames
and source evidence keep the language their documents choose.

## Where the wording lives

All paths are under `packages/connect/src/`.

| File | Holds |
|---|---|
| `UseUiLocale.ts` | `useUiLocale()`: `t`, `formatDate`, `formatWhen`, `formatNumber`; dates show Tashkent time |
| `UiMessages.ts` | The English of every Uzbek source text a page or a stored notice still carries |
| `SdkMessages.ts` | The three SDK texts the suite words differently |
| `translations/` | The Uzbek and Russian tables, kept for later; no module an app loads imports them |

A new interface text is a plain English source passed to `t`; it needs no table row. A text no table knows, such as a
provider's answer, shows as it is.

## Offering languages again

The tables are complete (a test checks both languages). To bring the choice back, load a language's table with a dynamic
`import()` when the operator picks it, so the first script stays English.
