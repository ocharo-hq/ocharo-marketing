import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { h, type Component } from 'vue';
import { createMemoryHistory, createRouter, RouterView } from 'vue-router';
import { vi } from 'vitest';
import { configureIntegration, refreshIntegration } from '@ocharomarketing/connect';

import { createMarketingWorkspace, MarketingWorkspaceKey } from '../../src/application/common';
import { signedIn, workspaceFixture, type Rights } from './MarketingApp';

type Json = Record<string, unknown>;
/** Answers one stubbed route; a `Response` goes out as it is, anything else as 200 JSON. */
type Answer = (body: Json, query: URLSearchParams) => unknown;

/** One write the page sent. */
export interface SentCall {
  readonly route: string;
  readonly body: Json;
}

/** An hour (ms). */
export const Hour = 3_600_000;

/** An instant `hours` from now, on the wire. */
export function fromNow(hours: number): string {
  return new Date(Date.now() + hours * Hour).toISOString();
}

/** A problem-details answer. */
export function problem(status: number, detail?: string, more: Json = {}): Response {
  return Response.json({ title: 'Marketing command rejected', status, detail, ...more }, { status });
}

/** An answer that never reaches the page, whatever the API did. */
export function lost(): never {
  throw new TypeError('Failed to fetch');
}

/** The approved post every plan of these tests sends. */
export const draft = {
  id: 'draft',
  title: 'Nimcha post',
  productId: 'product',
  presetId: 't02-bone',
  locale: 'uz',
  caption: 'Reviewed exact caption',
  channels: ['telegram'],
  mediaIds: [],
  revision: 2,
  approvedRevision: 2,
  status: 'approved',
  createdAt: '2026-09-01T00:00:00Z',
  updatedAt: '2026-09-01T00:00:00Z',
};

export function plan(id: string, scheduledAt: string, overrides: Json = {}): Json {
  return {
    id,
    draftId: 'draft',
    draftRevision: 2,
    draftTitle: `Post ${id}`,
    channel: 'telegram',
    scheduledAt,
    status: 'planned',
    ...overrides,
  };
}

const identity = {
  connectionId: 'telegram',
  provider: 'telegram',
  revision: 3,
  accountId: 'bot123',
  destinationId: '-100123',
  displayName: 'Ocharo channel',
  capabilities: ['text', 'photo'],
  verifiedAt: '2026-09-01T00:00:00Z',
};

/** A delivery as the API writes it, null values left out. */
export function operation(planId: string, dueAt: string, overrides: Json = {}): Json {
  return {
    id: `operation-${planId}`,
    scheduleId: planId,
    provider: 'telegram',
    connectionId: 'telegram',
    connectionRevision: 3,
    status: 'queued',
    phase: 'authorized',
    dueAt,
    authorizedAt: '2026-09-01T00:00:00Z',
    updatedAt: '2026-09-01T00:00:00Z',
    snapshot: { draft, identity, media: [] },
    priorAttempts: [],
    canConfirm: false,
    canQueueAgain: false,
    canCancel: false,
    canReconcile: false,
    reconciliationMessage: 'Receipt details are available without contacting the provider.',
    ...overrides,
  };
}

/** The server's delivery switches: posts may go out up to six hours late. */
export const DeliverySettings = {
  publishingEnabled: true,
  metricReadsEnabled: false,
  accountVerificationEnabled: true,
  maximumLatenessMinutes: 360,
};

/** A workspace whose Telegram account is verified and allowed to send. */
export function planningWorkspace(overrides: Json = {}): Json {
  return {
    ...workspaceFixture(),
    drafts: [draft],
    connections: [
      {
        id: 'telegram',
        name: 'Telegram',
        kind: 'social',
        status: 'configured',
        capabilities: ['text', 'photo'],
        setupHint: '',
        documentationUrl: 'https://core.telegram.org/bots/api',
        connectionRevision: 3,
        verificationStatus: 'verified',
        executionEnabled: true,
        metricReadsEnabled: false,
        accountId: 'bot123',
        destinationId: '-100123',
        displayName: 'Ocharo channel',
        verifiedAt: '2026-09-01T00:00:00Z',
        canVerify: true,
      },
    ],
    deliverySettings: DeliverySettings,
    publicationOperations: [],
    ...overrides,
  };
}

const mounted: VueWrapper[] = [];

/** Mounts one page on its route against a stubbed API; an unknown route answers 404. */
export async function openPlanningPage(
  component: Component,
  options: { workspace?: Json; routes?: Record<string, Answer>; path?: string } & Rights = {},
) {
  const state = { workspace: options.workspace ?? planningWorkspace() };
  const routes: Record<string, Answer> = { ...options.routes };
  const sent: SentCall[] = [];
  vi.stubGlobal(
    'fetch',
    vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const { pathname, searchParams } = new URL(
        String(input instanceof Request ? input.url : input),
        'https://localhost',
      );
      const method = (init?.method ?? 'GET').toUpperCase();
      if (pathname === '/api/identity/session') return Response.json({ data: signedIn(options) });
      const route = `${method} ${pathname.replace('/api/marketing', '')}`;
      const body = typeof init?.body === 'string' ? (JSON.parse(init.body) as Json) : {};
      if (method !== 'GET') sent.push({ route, body });
      if (route === 'GET /workspace' && !routes[route]) return Response.json(state.workspace);
      const answer = routes[route];
      if (!answer) return problem(404, `No stub for ${route}`);
      const value = await answer(body, searchParams);
      return value instanceof Response ? value : Response.json(value ?? null);
    }),
  );
  configureIntegration({ permissionNamespace: 'marketing' });
  await refreshIntegration();
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      { path: '/page', component },
      { path: '/:pathMatch(.*)*', component: { render: () => h('p', 'Another place') } },
    ],
  });
  const desk = createMarketingWorkspace((path) => void router.push(path));
  await desk.refresh();
  await router.push(options.path ?? '/page');
  const wrapper = mount(RouterView, {
    global: { plugins: [router], provide: { [MarketingWorkspaceKey as symbol]: desk } },
    attachTo: document.body,
  });
  mounted.push(wrapper);
  await settle();
  return { wrapper, router, desk, state, routes, sent };
}

export function closePlanningPages(): void {
  mounted.splice(0).forEach((wrapper) => wrapper.unmount());
  document.body.innerHTML = '';
}

/** Waits for the answers and the work they start. */
export async function settle(): Promise<void> {
  for (let round = 0; round < 6; round++) {
    await flushPromises();
    await new Promise((resolve) => setTimeout(resolve, 0));
  }
}

export const text = () => (document.body.textContent ?? '').replace(/\s+/g, ' ');

export const dialog = () =>
  document.querySelector<HTMLElement>('[role="dialog"]:not([data-state="closed"]), [role="alertdialog"]');

/** Finds a button by its exact text or accessible name, in the open dialog first. */
export function findButton(label: string, within: ParentNode = dialog() ?? document): HTMLButtonElement | undefined {
  return [...within.querySelectorAll('button')].find(
    (item) => item.textContent?.trim() === label || item.getAttribute('aria-label') === label,
  );
}

/** Finds a button somebody may not use; its reason follows its text. */
export function findUnavailable(label: string, within: ParentNode = document): HTMLButtonElement | undefined {
  return [...within.querySelectorAll<HTMLButtonElement>('button[aria-disabled="true"]')].find((item) =>
    item.textContent?.trim().startsWith(label),
  );
}

export async function press(label: string, within?: ParentNode): Promise<void> {
  const found = findButton(label, within);
  if (!found) throw new Error(`No button "${label}" in: ${text().slice(0, 600)}`);
  if (found.disabled) throw new Error(`The button "${label}" is disabled`);
  found.click();
  await settle();
}

/** Types into a field the way a person does. */
export async function type(field: Element | null, value: string): Promise<void> {
  if (!field) throw new Error('No field to type into');
  (field as HTMLInputElement).value = value;
  field.dispatchEvent(new Event('input', { bubbles: true }));
  await settle();
}
