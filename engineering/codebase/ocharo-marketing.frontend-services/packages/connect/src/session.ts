import { computed, ref } from 'vue';

import { AntiforgeryDefaults } from '@wod-sdk-beta/fe/foundation/http';
import { AppErrorFactory, ResultExtensions, type Result } from '@wod-sdk-beta/fe/foundation/results';

/** Represents what the signed-in person may do here and until when. */
export interface IntegrationSession {
  active: boolean;
  canEdit: boolean;
  canApprove: boolean;
  expiresAt?: string;
}

/** Represents the signed-in person; a profile field Identity does not send is `null`. */
export interface IntegrationAccount {
  readonly userId: string;
  readonly name: string | null;
  readonly email: string | null;
  readonly phoneNumber: string | null;
  /** An absolute HTTPS link to the person's picture. */
  readonly picture: string | null;
}

/** @internal Represents one readable answer of the session route. */
interface DecodedSession {
  readonly authenticated: boolean;
  readonly identity: string | null;
  readonly account: IntegrationAccount | null;
  readonly permissions: readonly string[];
  readonly csrfToken: string | null;
  readonly expiresAt: string | null;
}

/** @internal The answer that ends a session. */
const SignedOut: DecodedSession = {
  authenticated: false,
  identity: null,
  account: null,
  permissions: [],
  csrfToken: null,
  expiresAt: null,
};

/** The last session the API answered; `null` before its first answer. */
export const integrationSession = ref<IntegrationSession | null>(null);
/** The English source of what is wrong with the connection; empty when nothing is. */
export const integrationError = ref('');
/** Whether a session read is running. */
export const integrationChecking = ref(false);
/** Whether another person or organization signed in while this tab was open. */
export const integrationIdentityChanged = ref(false);
/** Whether a session is active. */
export const integrationAccess = computed(() => integrationSession.value?.active === true);
/** The app path a sign-in returns to, set as a session ends. */
export const integrationReturnPath = ref<string | null>(null);
/** The signed-in Ocharo account, while a session is active; `null` otherwise. */
export const integrationAccount = ref<IntegrationAccount | null>(null);
/** Whether `signOutIntegration` waits for the server. */
export const integrationSigningOut = ref(false);

/** Represents one expiry of a signed-in session. */
export interface IntegrationExpiry {
  readonly returnUrl: string;
}

const expiryListeners = new Set<(expiry: IntegrationExpiry) => void>();
/** @internal What a return path must not hold: an escape, a space or a control character. */
const UnsafePathRegex = /[\\% \p{Cc}]/u;
/** @internal The query parameter a failed sign-in callback adds to the return address. */
const SignInErrorParameter = 'signInError';
let permissionNamespace: string | null = null;
let csrfToken: string | null = null;
let identity: string | null = null;
let generation = 0;
let refreshing: Promise<void> | undefined;
const unavailable = 'Connection status is unavailable. Your unsaved work stays here.';
const expired = 'Your sign-in expired. Sign in again; your unsaved work stays here.';
const accountChanged = 'Your Ocharo account changed. Reload this app before continuing.';
const signOutFailed = 'Could not sign out. Try again.';
const signOutNeedsReload = 'This tab could not confirm its Ocharo sign-in. Reload the app, then sign out.';
const signOutUnavailable = 'Ocharo could not end this sign-in. Your work stays here; try again shortly.';

/** Names the permissions this app reads, `{permissionNamespace}:edit` and `:approve`; call it before the first read. */
export function configureIntegration(options: { readonly permissionNamespace: string }): void {
  const namespace = options.permissionNamespace.trim();
  if (!namespace) throw new Error('A permission namespace is required.');
  permissionNamespace = namespace;
}

/** @internal Narrows a value to a plain object. */
function record(value: unknown): Record<string, unknown> | null {
  return value !== null && typeof value === 'object' && !Array.isArray(value)
    ? (value as Record<string, unknown>)
    : null;
}

/** @internal Whether a value is nonempty text. */
function filled(value: unknown): value is string {
  return typeof value === 'string' && value.length > 0;
}

/** @internal Reads a profile field as nonblank text; anything else is absent. */
function displayText(value: unknown): string | null {
  const text = typeof value === 'string' ? value.trim() : '';
  return text.length > 0 ? text : null;
}

/** @internal Accepts only an absolute HTTPS link. */
function httpsUrl(value: unknown): string | null {
  const link = displayText(value);
  if (!link) return null;
  try {
    return new URL(link).protocol === 'https:' ? link : null;
  } catch {
    return null;
  }
}

/** @internal Accepts an absolute HTTPS link or a local path. */
function safeDestination(value: unknown): string | null {
  const link = displayText(value);
  if (!link) return null;
  return link.startsWith('/') && !link.startsWith('//') ? link : httpsUrl(link);
}

/** @internal Decodes the session route's body; an untrusted shape fails as `unavailable`, never as signed out. */
function decodeSession(value: unknown): Result<DecodedSession> {
  const data = record(record(value)?.data);
  if (!data || typeof data.isAuthenticated !== 'boolean') return ResultExtensions.fail(AppErrorFactory.unavailable());
  if (!data.isAuthenticated) return ResultExtensions.ok(SignedOut);
  const person = record(data.person);
  if (!person || !filled(person.sub) || !filled(data.csrfToken) || !Array.isArray(data.permissions))
    return ResultExtensions.fail(AppErrorFactory.unavailable());
  const organization = record(data.organization);
  return ResultExtensions.ok({
    authenticated: true,
    identity: `${filled(organization?.id) ? organization.id : ''}:${person.sub}`,
    account: {
      userId: person.sub,
      name: displayText(person.name),
      email: displayText(person.email),
      phoneNumber: displayText(person.phoneNumber),
      picture: httpsUrl(person.picture),
    },
    permissions: data.permissions.filter((permission): permission is string => typeof permission === 'string'),
    csrfToken: data.csrfToken,
    expiresAt: displayText(data.expiresAt),
  });
}

/** How long one session read may take, in ms. */
export const SessionReadTimeoutMs = 10_000;

/** @internal Reads the session; only a 401 or a signed-out body means signed out, anything else is `unavailable`. */
async function fetchSession(): Promise<Result<DecodedSession>> {
  const sent = await ResultExtensions.fromPromise(
    () =>
      globalThis.fetch('/api/identity/session', {
        credentials: 'same-origin',
        cache: 'no-store',
        signal: AbortSignal.timeout(SessionReadTimeoutMs),
      }),
    () => AppErrorFactory.unavailable(),
  );
  if (!sent.ok) return sent;
  if (sent.value.status === 401) return ResultExtensions.ok(SignedOut);
  if (!sent.value.ok) return ResultExtensions.fail(AppErrorFactory.unavailable());
  const body = await ResultExtensions.fromPromise(
    (): Promise<unknown> => sent.value.json(),
    () => AppErrorFactory.unavailable(),
  );
  return body.ok ? decodeSession(body.value) : body;
}

/** @internal Whether the permissions grant an action under this app's namespace. */
function allows(permissions: readonly string[], action: 'edit' | 'approve') {
  return permissionNamespace !== null && permissions.includes(`${permissionNamespace}:${action}`);
}

/** @internal Ends the session in this tab and says why. */
function expire(message: string) {
  generation++;
  csrfToken = null;
  integrationAccount.value = null;
  if (integrationSession.value)
    integrationSession.value = {
      ...integrationSession.value,
      active: false,
      canEdit: false,
      canApprove: false,
    };
  integrationError.value = message;
}

/** @internal Tells the listeners once, as an active session ends. */
function announceExpiry(wasActive: boolean) {
  if (!wasActive || integrationSession.value?.active) return;
  const returnUrl = window.location.pathname + window.location.search;
  integrationReturnPath.value = returnUrl;
  for (const listener of [...expiryListeners]) listener({ returnUrl });
}

/** Calls `listener` each time a signed-in session expires; returns its unsubscribe. */
export function subscribeIntegrationExpired(listener: (expiry: IntegrationExpiry) => void): () => void {
  expiryListeners.add(listener);
  return () => {
    expiryListeners.delete(listener);
  };
}

/** @internal Applies one session read; an unavailable one keeps the last good session. */
async function readSession() {
  const version = generation;
  let wasActive = false;
  integrationChecking.value = true;
  try {
    const read = await fetchSession();
    if (version !== generation) return;
    if (!read.ok) {
      if (!integrationIdentityChanged.value) integrationError.value = unavailable;
      return;
    }
    const session = read.value;
    if (identity && session.identity && identity !== session.identity) {
      integrationIdentityChanged.value = true;
      expire(accountChanged);
      return;
    }
    if (integrationIdentityChanged.value) return;
    identity ??= session.identity;
    csrfToken = session.csrfToken;
    integrationAccount.value = session.account;
    wasActive = integrationSession.value?.active === true;
    const canEdit = session.authenticated && allows(session.permissions, 'edit');
    integrationSession.value = {
      active: session.authenticated,
      canEdit,
      canApprove: canEdit && allows(session.permissions, 'approve'),
      ...(session.expiresAt ? { expiresAt: session.expiresAt } : {}),
    };
    integrationError.value = '';
    announceExpiry(wasActive);
  } finally {
    integrationChecking.value = false;
  }
}

/** Reads the session again; calls that overlap share one read. */
export function refreshIntegration(): Promise<void> {
  refreshing ??= readSession().finally(() => {
    refreshing = undefined;
  });
  return refreshing;
}

/** Whether `search` carries the mark of a failed sign-in. */
export function hasSignInError(search = window.location.search): boolean {
  return new URLSearchParams(search).has(SignInErrorParameter);
}

/** @internal The path this app is served under. */
function appRoot(): string {
  return window.location.pathname.startsWith('/studio') ? '/studio/' : '/';
}

/** Builds the sign-in address that returns to `returnPath`, or to the app's root when that is not a local app path. */
export function signInUrl(returnPath = window.location.pathname + window.location.search): string {
  const valid =
    /^\/(?!\/)/.test(returnPath) && !UnsafePathRegex.test(returnPath) && !/^\/api(?:[/?#]|$)/i.test(returnPath);
  let target = appRoot();
  if (valid) {
    // A sign-in that failed moments ago is not carried into the next one.
    const url = new URL(returnPath, window.location.origin);
    url.searchParams.delete(SignInErrorParameter);
    target = url.pathname + url.search + url.hash;
  }
  return `/api/identity/sign-in?returnUrl=${encodeURIComponent(target)}`;
}

/** Reads the first session; `false` means the browser is leaving to sign in, so the app must not mount. */
export async function initializeIntegration(): Promise<boolean> {
  await refreshIntegration();
  if (integrationSession.value && !integrationSession.value.active && !integrationError.value && !hasSignInError()) {
    window.location.assign(signInUrl());
    return false;
  }
  return true;
}

/** The problem code of a write this app did not send, as no session can authorize it. */
export const SessionRequiredCode = 'SessionRequired';

/** @internal Answers a write this app did not send with a local `401` problem. */
function sessionRequired(): Response {
  return Response.json(
    { status: 401, title: 'Unauthorized', code: SessionRequiredCode },
    {
      status: 401,
      headers: { 'Content-Type': 'application/problem+json' },
    },
  );
}

/** How long a write may take before its answer counts as lost, in ms. */
export const WriteTimeoutMs = 60_000;
/** How long a write may take that waits for a file or an outside service, in ms. */
export const SlowWriteTimeoutMs = 600_000;

/** @internal Creates a fetch with this origin's session; a write without an answer in `limitMs` times out. */
function createIntegrationFetch(limitMs: number): typeof fetch {
  return async (input, init) => {
    const request = input instanceof Request ? input : undefined;
    const url = new URL(request?.url ?? String(input), window.location.href);
    if (url.origin !== window.location.origin) return globalThis.fetch(input, init);
    const method = (init?.method ?? request?.method ?? 'GET').toUpperCase();
    const headers = new Headers(init?.headers ?? request?.headers);
    headers.delete('X-Csrf-Token');
    const protectedWrite = !['GET', 'HEAD', 'OPTIONS'].includes(method);
    let signal = init?.signal ?? request?.signal;
    if (protectedWrite) {
      if (!integrationSession.value?.active || !csrfToken || integrationIdentityChanged.value) return sessionRequired();
      headers.set('X-Csrf-Token', csrfToken);
      const limit = AbortSignal.timeout(limitMs);
      signal = signal ? AbortSignal.any([signal, limit]) : limit;
    }
    const response = await globalThis.fetch(input, {
      ...init,
      headers,
      credentials: 'same-origin',
      ...(protectedWrite ? { redirect: 'error', signal } : {}),
    });
    if (response.status === 401) {
      const wasActive = integrationSession.value?.active === true;
      // After another person signed in, the earlier edits are gone; do not promise them.
      expire(integrationIdentityChanged.value ? accountChanged : expired);
      announceExpiry(wasActive);
    } else if (
      url.pathname.startsWith('/api/') &&
      !url.pathname.startsWith('/api/identity/') &&
      (response.status === 403 || (await antiforgeryFailed(response)))
    )
      // The session's permissions or token changed since the last read.
      void refreshIntegration();
    return response;
  };
}

/** Sends a request with this origin's session; a write no session can authorize resolves a local `401` unsent. */
export const integrationFetch = createIntegrationFetch(WriteTimeoutMs);

/** Sends a request as `integrationFetch` does, and lets a write wait for a file or an outside service. */
export const slowIntegrationFetch = createIntegrationFetch(SlowWriteTimeoutMs);

/** @internal Whether a response refuses a missing or stale CSRF token. */
async function antiforgeryFailed(response: Response): Promise<boolean> {
  if (response.status !== 400) return false;
  try {
    return record(await response.clone().json())?.code === AntiforgeryDefaults.rejectionCode;
  } catch {
    return false;
  }
}

/** Represents how a sign-out ended; `message` is display-safe. */
export type IntegrationSignOut = { readonly ok: true } | { readonly ok: false; readonly message: string };

/** Ends the session and sends the browser to end the Ocharo sign-in; a refused sign-out changes nothing. */
export async function signOutIntegration(): Promise<IntegrationSignOut> {
  if (integrationSigningOut.value) return { ok: false, message: '' };
  if (!integrationSession.value?.active) return { ok: false, message: signOutFailed };
  integrationSigningOut.value = true;
  try {
    const response = await integrationFetch('/api/identity/sign-out', {
      method: 'POST',
      cache: 'no-store',
    });
    if (response.ok) {
      const endSessionUrl = safeDestination(
        record(record(await response.json().catch(() => null))?.data)?.endSessionUrl,
      );
      generation++;
      csrfToken = null;
      integrationAccount.value = null;
      integrationReturnPath.value = window.location.pathname + window.location.search;
      if (integrationSession.value)
        integrationSession.value = {
          ...integrationSession.value,
          active: false,
          canEdit: false,
          canApprove: false,
        };
      integrationError.value = '';
      window.location.assign(endSessionUrl ?? appRoot());
      return { ok: true };
    }
    if (response.status === 401) return { ok: true };
    return {
      ok: false,
      message:
        response.status === 400 || response.status === 403
          ? signOutNeedsReload
          : response.status === 503
            ? signOutUnavailable
            : signOutFailed,
    };
  } catch {
    return { ok: false, message: signOutFailed };
  } finally {
    integrationSigningOut.value = false;
  }
}
