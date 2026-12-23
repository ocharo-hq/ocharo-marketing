import { mount, type VueWrapper } from '@vue/test-utils';
import { h, type Component } from 'vue';
import { createMemoryHistory, createRouter, RouterView } from 'vue-router';
import { vi } from 'vitest';
import { configureIntegration, refreshIntegration } from '@ocharomarketing/connect';
import { ocharoAppsPlugin } from '@ocharomarketing/connect/OcharoAppsConfig';

import { createMarketingWorkspace, MarketingWorkspaceKey } from '../../src/application/common';
import InquiriesPage from '../../src/presentation/inquiries/InquiriesPage.vue';
import { SignedIn, workspaceFixture } from './MarketingApp';
import { problem, settle } from './PlanningDesk';

type Json = Record<string, unknown>;

/** One stored enquiry, null values left out as the API writes them. */
export interface StoredInquiry extends Json {
  id: string;
  revision: number;
  status: string;
}

/** One request the page sent to the enquiry routes. */
export interface InquiryCall {
  readonly method: string;
  readonly path: string;
  readonly query: URLSearchParams;
  readonly body: Json;
}

/** The instant every stubbed list was read at. */
export const ObservedAt = '2026-10-07T06:00:00Z';

/** An invented enquiry; a lower number came in later. */
export function inquiry(number: number, overrides: Json = {}): StoredInquiry {
  return {
    id: String(number).padStart(32, '0'),
    fingerprint: 'hash',
    name: `Visitor ${number}`,
    contactMethod: 'phone',
    contact: '+998 00 000 00 00',
    message: `Question ${number}`,
    sourcePath: '/catalogue/pieces/sample/',
    productId: 'sample',
    isProductUnverified: false,
    consent: true,
    createdAt: new Date(Date.UTC(2026, 9, 6) - number * 60_000).toISOString(),
    status: 'new',
    revision: 1,
    ...overrides,
  };
}

/** Keeps enquiries the way Marketing does: a searched, paged list and saves checked against a revision. */
export function inquiryStore(initial: readonly StoredInquiry[]) {
  const records = new Map(initial.map((item) => [item.id, item]));
  const activity: Record<string, Json[]> = {};
  const stored = (item: StoredInquiry): string => String(item.createdAt);
  const store = {
    records,
    activity,
    /** Saves an enquiry the way another operator would. */
    change(id: string, fields: Json): void {
      const current = records.get(id)!;
      records.set(id, { ...current, ...fields, revision: current.revision + 1 });
    },
    add(item: StoredInquiry): void {
      records.set(item.id, item);
    },
    list({ status, search, followUp, offset: from, limit: size }: Json): Json {
      const term = String(search ?? '').toLowerCase();
      const offset = Number(from ?? 0);
      const matching = [...records.values()]
        .filter((item) => !status || item.status === status)
        .filter((item) => followUp !== 'unassigned' || !item.assignedTo)
        .filter((item) => !term || JSON.stringify(item).toLowerCase().includes(term))
        .sort((a, b) => stored(b).localeCompare(stored(a)));
      const limit = Math.min(Number(size ?? 50), 100);
      return {
        total: matching.length,
        offset,
        limit,
        observedAt: ObservedAt,
        items: matching.slice(offset, offset + limit),
      };
    },
    update(id: string, body: Json): unknown {
      const current = records.get(id);
      if (!current) return problem(404, 'Enquiry not found.');
      if (body.expectedRevision !== current.revision) return problem(409, 'The enquiry changed. Reload it first.');
      const { assignedTo, followUpAt, nextStep } = body.followUp as Json;
      const fields = Object.entries({ status: body.status, note: body.note, assignedTo, followUpAt, nextStep });
      const next = { ...current, revision: current.revision + 1 } as StoredInquiry;
      for (const [field, value] of fields) {
        if (value === null || value === undefined) delete next[field];
        else next[field] = value;
      }
      records.set(id, next);
      (activity[id] ??= []).unshift({ ...next, recordedAt: ObservedAt, actor: 'operator-1' });
      return next;
    },
    history(id: string, query: URLSearchParams): Json {
      const all = activity[id] ?? [];
      const before = Number(query.get('beforeRevision') ?? Infinity);
      const limit = Number(query.get('limit') ?? 50);
      const older = all.filter((entry) => Number(entry.revision) < before);
      const items = older.slice(0, limit);
      return {
        total: all.length,
        items,
        ...(older.length > limit ? { nextBeforeRevision: items.at(-1)!.revision } : {}),
      };
    },
  };
  return store;
}

const mounted: VueWrapper[] = [];

/** Mounts a page of the enquiry desk against a store; `intercept` answers a request instead of it. */
export async function openInquiries(
  initial: readonly StoredInquiry[],
  options: { component?: Component; intercept?: (call: InquiryCall) => unknown } = {},
) {
  const store = inquiryStore(initial);
  const calls: InquiryCall[] = [];
  const state = { intercept: options.intercept };
  vi.stubGlobal(
    'fetch',
    vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = new URL(String(input instanceof Request ? input.url : input), 'https://localhost');
      if (url.pathname === '/api/identity/session') return Response.json({ data: SignedIn });
      if (url.pathname === '/api/marketing/workspace') return Response.json(workspaceFixture());
      const path = url.pathname.replace('/api/marketing', '');
      const method = (init?.method ?? 'GET').toUpperCase();
      const body = typeof init?.body === 'string' ? (JSON.parse(init.body) as Json) : {};
      const call: InquiryCall = { method, path, query: url.searchParams, body };
      calls.push(call);
      const answer = (await state.intercept?.(call)) ?? respond(call);
      return answer instanceof Response ? answer : Response.json(answer);
    }),
  );
  function respond({ method, path, query, body }: InquiryCall): unknown {
    const [, , id = '', part] = path.split('/');
    if (!path.startsWith('/inquiries')) return problem(404, `No stub for ${path}`);
    if (method === 'POST' && id === 'search') return store.list(body);
    if (method === 'PUT') return store.update(id, body);
    if (part === 'activity') return store.history(id, query);
    return store.records.get(id) ?? problem(404, 'Enquiry not found.');
  }
  configureIntegration({ permissionNamespace: 'marketing' });
  await refreshIntegration();
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      { path: '/inquiries', component: options.component ?? InquiriesPage },
      { path: '/elsewhere', component: { render: () => h('p', 'Another place') } },
    ],
  });
  const desk = createMarketingWorkspace((path) => void router.push(path));
  await desk.refresh();
  await router.push('/inquiries');
  const wrapper = mount(RouterView, {
    global: {
      plugins: [router, ocharoAppsPlugin({ addresses: { blog: 'https://public.example.test/' } })],
      provide: { [MarketingWorkspaceKey as symbol]: desk },
    },
    attachTo: document.body,
  });
  mounted.push(wrapper);
  await settle();
  return { wrapper, router, desk, store, calls, state };
}

export function closeInquiries(): void {
  mounted.splice(0).forEach((wrapper) => wrapper.unmount());
  document.body.innerHTML = '';
}

/** Finds the card of one enquiry by its visitor. */
export function card(number: number): HTMLElement {
  const found = findCard(number);
  if (!found) throw new Error(`No card for visitor ${number}`);
  return found;
}

export function findCard(number: number): HTMLElement | undefined {
  return [...document.querySelectorAll('article')].find(
    (item) => item.querySelector('h2')?.textContent?.trim() === `Visitor ${number}`,
  );
}

export const note = (number: number) => card(number).querySelector<HTMLTextAreaElement>('textarea[maxlength="3000"]')!;
export const owner = (number: number) => card(number).querySelector<HTMLInputElement>('input[maxlength="100"]')!;
export const nextStep = (number: number) =>
  card(number).querySelector<HTMLTextAreaElement>('textarea[maxlength="500"]')!;
export const dueDate = (number: number) =>
  card(number).querySelector<HTMLInputElement>('input[type="datetime-local"]')!;

/** Submits one enquiry's form the way its Save button does. */
export async function saveCard(number: number): Promise<void> {
  card(number)
    .querySelector('form')!
    .dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
  await settle();
}

/** Applies the list's filters as typed. */
export async function applyFilters(): Promise<void> {
  document.querySelector('form')!.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
  await settle();
}

/** Brings the tab back on screen. */
export async function returnToTab(): Promise<void> {
  document.dispatchEvent(new Event('visibilitychange'));
  await settle();
}
