import { mount, type VueWrapper } from '@vue/test-utils';
import { h, type Component } from 'vue';
import { createMemoryHistory, createRouter, RouterView } from 'vue-router';
import { vi } from 'vitest';
import { configureIntegration, refreshIntegration } from '@ocharomarketing/connect';

import { createMarketingWorkspace, MarketingWorkspaceKey } from '../../src/application/common';
import PostComposerRoute from '../../src/bootstrap/PostComposerRoute.vue';
import TodayPage from '../../src/presentation/common/pages/TodayPage.vue';
import AtlasPage from '../../src/presentation/posts/pages/AtlasPage.vue';
import PostsPage from '../../src/presentation/posts/pages/PostsPage.vue';
import { signedIn, workspaceFixture, type Rights } from './MarketingApp';
import { problem, settle } from './PlanningDesk';

type Json = Record<string, unknown>;
/** Answers one stubbed route; a `Response` goes out as it is, anything else as 200 JSON. */
export type PostAnswer = (body: Json, query: URLSearchParams) => unknown;

/** One request the page sent. */
export interface PostCall {
  readonly route: string;
  readonly body: Json;
  readonly query: Json;
}

/** A stored post as the API writes it. */
export function post(id: string, overrides: Json = {}): Json {
  return {
    id,
    title: `Post ${id}`,
    productId: 'product',
    presetId: 't02-bone',
    locale: 'uz',
    caption: `Caption ${id}`,
    channels: ['telegram'],
    mediaIds: ['front'],
    revision: 1,
    approvedRevision: null,
    status: 'draft',
    createdAt: '2026-09-27T00:00:00Z',
    updatedAt: '2026-09-27T00:00:00Z',
    limitBreaches: [],
    ...overrides,
  };
}

/** A post as the workspace lists it: without the limits it breaks. */
export function listed(value: Json): Json {
  return Object.fromEntries(Object.entries(value).filter(([name]) => name !== 'limitBreaches'));
}

/** A stored image as the API writes it. */
export function image(id: string, overrides: Json = {}): Json {
  return {
    ...workspaceFixture().assets[0],
    id,
    fileName: `${id}.png`,
    url: `/api/marketing/assets/${id}`,
    ...overrides,
  };
}

export function postsWorkspace(overrides: Json = {}): Json {
  return { ...workspaceFixture(), ...overrides };
}

/** One page of a list, cut to what the request asks. */
export function pageOf(items: readonly unknown[], query: URLSearchParams): Json {
  const pageNumber = Number(query.get('pageNumber') ?? 1);
  const pageSize = Number(query.get('pageSize') ?? 50);
  const start = (pageNumber - 1) * pageSize;
  return { items: items.slice(start, start + pageSize), pageNumber, pageSize, totalCount: items.length };
}

const mounted: VueWrapper[] = [];

/** Mounts the posts' places on their real addresses against a stubbed API; an unknown route answers 404. */
export async function openPosts(
  path: string,
  options: { workspace?: Json; routes?: Record<string, PostAnswer> } & Rights = {},
) {
  const state = { workspace: options.workspace ?? postsWorkspace() };
  const routes: Record<string, PostAnswer> = {
    'GET /cards/renderer': () => ({ isAvailable: true, message: null }),
    ...options.routes,
  };
  const calls: PostCall[] = [];
  vi.stubGlobal(
    'fetch',
    vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = new URL(String(input instanceof Request ? input.url : input), 'https://localhost');
      const method = (init?.method ?? 'GET').toUpperCase();
      if (url.pathname === '/api/identity/session') return Response.json({ data: signedIn(options) });
      const route = `${method} ${url.pathname.replace('/api/marketing', '')}`;
      const body = typeof init?.body === 'string' ? (JSON.parse(init.body) as Json) : {};
      calls.push({ route, body, query: Object.fromEntries(url.searchParams) });
      if (route === 'GET /workspace' && !routes[route]) return Response.json(state.workspace);
      const answer = routes[route];
      if (!answer) return problem(404, `No stub for ${route}`);
      const value = await answer(body, url.searchParams);
      return value instanceof Response ? value : Response.json(value ?? null);
    }),
  );
  configureIntegration({ permissionNamespace: 'marketing' });
  await refreshIntegration();
  const elsewhere = (name: string): Component => ({ render: () => h('p', name) });
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      { path: '/', component: TodayPage },
      { path: '/posts', component: PostsPage },
      { path: '/posts/new', component: PostComposerRoute },
      { path: '/posts/:id', component: PostComposerRoute },
      { path: '/atlas', component: AtlasPage },
      { path: '/:pathMatch(.*)*', component: elsewhere('Another place') },
    ],
  });
  const desk = createMarketingWorkspace((target) => void router.push(target));
  await desk.refresh();
  await router.push(path);
  const wrapper = mount(RouterView, {
    global: {
      plugins: [router],
      provide: { [MarketingWorkspaceKey as symbol]: desk },
      stubs: { CardPreview: true },
    },
    attachTo: document.body,
  });
  mounted.push(wrapper);
  await settle();
  /** The requests one route received. */
  const sent = (route: string) => calls.filter((call) => call.route === route);
  return { wrapper, router, desk, state, routes, calls, sent };
}

export function closePosts(): void {
  mounted.splice(0).forEach((wrapper) => wrapper.unmount());
  document.body.innerHTML = '';
}

/** A field by its accessible name. */
export function field(label: string): HTMLInputElement {
  const found = document.querySelector<HTMLInputElement>(
    `input[aria-label="${label}"], textarea[aria-label="${label}"]`,
  );
  if (!found) throw new Error(`No field "${label}"`);
  return found;
}

/** Chooses one act of a menu the way a person does; resolves the names the menu offered. */
export async function choose(menu: string, item: string): Promise<string[]> {
  const trigger = document.querySelector<HTMLElement>(`button[aria-label="${menu}"]`);
  if (!trigger) throw new Error(`No menu "${menu}"`);
  trigger.dispatchEvent(new PointerEvent('pointerdown', { bubbles: true, button: 0, ctrlKey: false }));
  trigger.click();
  await settle();
  const items = [...document.querySelectorAll<HTMLElement>('[role="menuitem"]')];
  const found = items.find((entry) => entry.textContent?.trim() === item);
  if (!found) throw new Error(`No act "${item}" in: ${items.map((entry) => entry.textContent?.trim()).join(', ')}`);
  found.click();
  await settle();
  return items.map((entry) => entry.textContent?.trim() ?? '');
}

/** An answer that waits until the test gives it. */
export function later<T>() {
  let resolve!: (value: T) => void;
  const pending = new Promise<T>((settled) => (resolve = settled));
  return { pending, resolve };
}
