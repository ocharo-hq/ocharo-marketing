# Connect

*Last updated: 2026-12-23*

What the signed-in Ocharo apps of this workspace share: the session, the frame, the unsaved-work guard, failure messages
and the interface wording. The apps import it by subpath (`@ocharomarketing/connect/UseOcharoFrame`); `package.json`
lists every one. Nothing here imports an app.

## Session

`session.ts` reads Identity's session through the app's own API (`GET /api/identity/session`). Sign-in happens at
Identity; the API keeps the tokens and the browser holds only a secure session cookie. The CSRF token stays in memory
and goes out as `X-Csrf-Token` with every write to this origin.

| Answer | Effect |
|---|---|
| A signed-in session | Access follows its permissions, read under the name the app gave `configureIntegration` |
| Signed out, or a `401` | The session ends and its listeners hear it once; the open place turns read-only |
| The same person signs in again | The place unlocks with its edits as they were |
| Another person or organization | The places, the notice and the toasts go; writes stop until the operator reloads |
| No answer in 10 seconds, a `5xx`, an unreadable body | The last good session stays; the panel says so, reads go on |

- `SessionConnection.vue` reads the session every 30 seconds until it is known to have ended, and on window focus.
- A write that no session can authorize is not sent: `integrationFetch` answers it with a local `401`, code
  `SessionRequired`.
- A `403` or a stale-token `400` from the API reads the session again.
- A first visit without a session goes to sign-in once. A failed sign-in returns with `signInError` in the address and
  opens the app instead, so the two never loop.
- A write without an answer times out after 60 seconds. `slowIntegrationFetch` gives ten minutes to one that waits for a
  file or an outside service.
- Both belong to an app's `integration/` layer; the workspace lint refuses them under `presentation/`.

## Rights

`useRights()` is the one reader of what the signed-in person may not do: `editRefusal` and `approvalRefusal` hold the
reason, `null` while they may. An act the API would refuse shows its reason instead of failing:

```vue
<RightsButton needs="approve" approvers-only="Only people with approval access can plan a post." @click="plan"
  >Plan</RightsButton
>
```

`RightsButton.vue` is the SDK button that stays focusable and says the reason; a missing right is told before anything
the page still lacks. Keep it outside a disabled `<fieldset>`, which would hide the reason.

## Places

`PlaceOutlet.vue` renders the open route inside a frame's layout: the fieldset that turns read-only without a session,
the error boundary (the layout gives its `fallback` slot) and the `RouterView`.

- A place is named by its path and query (`RouteExtensions.pageKey`). Another record or query mounts it afresh.
- A move that changes only the hash, such as "Skip to main content", keeps the place as it is.
- Once another person signs in, the outlet renders nothing. The layout hides whatever else it shows of the workspace.

## Unsaved work

`UnsavedChangesGuard.vue` is the one guard an editor mounts. While `is-dirty` holds, it asks before every navigation
that leaves the place: another place, another record of the same route, another query. A hash-only move passes. The
browser asks before the page unloads, and the frame holds sign-out.

```vue
<UnsavedChangesGuard ref="guard" :is-dirty="isDirty || isSaving" />
```

All guards of one router share one blocker. With two dirty editors on a page a navigation asks one question, and one
"Leave without saving" leaves. After "Continue editing", each editor that is still dirty keeps holding. The browser's
Back stays a step back: leaving with it adds no page to the history.

An act inside the page that drops the edits, such as picking another row, asks first:

```ts
if (!(await guard.value?.confirmDiscard())) return;
```

An act that publishes, removes or discards asks first with `ConfirmModal.vue`: `await question.value?.confirm({ title,
description, action })` resolves the answer. After it, a focus whose control went with the act moves to the nearest
control left there (`FocusExtensions`).

## Versioned records

A record whose save names the revision it started from is edited through one state, whatever app owns it.

| Piece | Holds |
|---|---|
| `useVersionedEdit` | The stored version, the edits, what is unsaved, and the choice after someone else saved first |
| `useVersionedForm` | The same with the save: a `409` reads the record again and offers the choice |
| `EditExtensions` | The merge: field by field, a list item by item, my value where both changed |
| `SaveConflictAlert.vue` | The choice: Keep mine saves the merged edits on the new revision, Take theirs drops them |
| `FailureExtensions` | Whether a failed write may be done all the same, because nobody heard its end |

- `toForm` reads what an operator edits of a stored version; `save` receives those edits and that version.
- `merge` replaces the plain merge for a record with rules of its own, such as a cover that goes with its credit. It
  names what both people changed in the words the alert shows.
- `MergePlan` says how a record's parts relate: how a list tells its items apart, and the fields that only make sense
  together. A list it does not name is one value.
- An empty text, list or object equals no value, because the APIs store it as none.
- A refusal no newer version explains goes to `onRefused`; the edits stay.

### Lists

| Identity | Two items are the same when |
|---|---|
| `{ id }` | Their ids are equal. An item sent without an id is found by its content, else by its place |
| `{ fields }` | They are equal as a whole, else one of the fields is, and no other item says the same there |
| `'value'` | They are equal as a whole |

Two items that share nothing are never paired. When a new item of theirs may be a rewrite of one I changed or removed,
both stay and `doubles` names them: Keep mine then lays the merge on the page, says so, and waits for a person's save.

### An answer that was lost

- `useVersionedForm` remembers edits that went out unheard. A stored version that holds exactly them on the next
  revision is my own save: it is taken over without a question, with whatever was typed since.
- Another person's version, or one saved over mine, still opens the choice.
- `create` stores a record for the first time. After a lost answer `recover` finds the record it made before anything is
  sent again, so there is never a second one.

## Failures

- `requestFailureMessage(failure)` turns an SDK `ApiFailure` into copy that is safe to show. A `400`, `403`, `404`,
  `409`, `413`, `422`, `429` or `503` shows the API's own field message or detail, never its bare title, with the wait
  its `Retry-After` names. Any other server failure never shows server text.
- `useErrorToast(ref)` reports a page's error ref; clear it before the next attempt and the same text reports again.
- `useErrorChannel(ref)` reports and clears an app-wide ref, so every message shows.
- `notifyError(message)` reports one failure from an event.

Notices stand at the top centre, clear of a page's Save and of the save bars at its foot; on a phone they start below the
head.

## Start

`startOcharoApp` is the start both apps share: the session, the app links, the router and the mount. An app's own
`main.ts` names its permissions and its router.

## Frame

`useOcharoFrame` feeds the SDK `AppFrame`: the app menu, the trail, the versions, the account and sign-out. An app adds
its sections, its `PhoneNav` entries and its notices. As an icon rail, an app's sidebar keeps its labels for assistive
technology and shows them as tooltips; the frame owns the collapse control.

The app menu's addresses come from the first source that has the key:

1. `GET /api/runtime-config`, read once at startup without credentials, within a bounded wait.
2. The build's `VITE_OCHARO_*` variables.
3. The localhost addresses, in development only; a production build holds none.

An app without an address is left out of the menu. A malformed value is left out and reported; it never falls through to
the next source.

## First paint

`AppShell.html` is the page both apps serve, with a static splash; an app's `index.html` holds only its title, which
`tooling/OcharoViteConfig.ts` puts in. `public/` holds the icons, the wordmarks and `boot-splash.css`. `AppBoot.vue`
replaces the splash with `BootSplash.vue`, which looks the same, and then lifts it. `theme.js` applies the stored
colour mode before the first paint; `tooling/OcharoViteConfig.ts` generates it.

## Wording and time

- The interface is English only: [Operator languages](../../docs/operator-languages.md).
- `UiMessages.ts` ships only the English rows a frontend or backend source names. The other rows wait in
  `translations/RetiredSources.ts`, beside the Uzbek and Russian tables, which no app module imports.
- `TashkentExtensions` converts a date-time input's value to its instant and back in Tashkent time, whatever zone the
  browser is in.
