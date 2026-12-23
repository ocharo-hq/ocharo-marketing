import { afterEach, describe, expect, it, vi } from 'vitest';

import { createMarketingWorkspace } from '../src/application/common';
import { ChannelType, LocaleType } from '../src/domain/marketing';
import CalendarPage from '../src/presentation/delivery/pages/CalendarPage.vue';
import { workspaceFixture } from './helpers/MarketingApp';
import {
  closePlanningPages,
  dialog,
  draft,
  findButton,
  fromNow,
  lost,
  openPlanningPage,
  operation,
  plan,
  planningWorkspace,
  press,
  problem,
  settle,
  text,
  type,
} from './helpers/PlanningDesk';
import { choose, closePosts, field, listed, openPosts, post, postsWorkspace } from './helpers/PostsDesk';

afterEach(() => {
  closePlanningPages();
  closePosts();
});

type Json = Record<string, unknown>;
type Routes = NonNullable<Parameters<typeof openPlanningPage>[1]>['routes'];

describe('a queue action whose answer was lost', () => {
  const due = fromNow(5);
  /** Opens the review of plan `a` and authorizes it; `queue` answers the first attempt. */
  async function authorize(queue: NonNullable<Routes>[string]) {
    const opened = await openPlanningPage(CalendarPage, {
      path: '/page?plan=a',
      workspace: planningWorkspace({ schedules: [plan('a', due)] }),
      routes: { 'GET /drafts/draft': () => ({ ...draft, limitBreaches: [] }), 'POST /schedules/a/queue': queue },
    });
    await press('Review delivery');
    dialog()!.querySelector<HTMLInputElement>('input[type="checkbox"]')!.click();
    await settle();
    await press('Add to delivery queue');
    return opened;
  }
  const row = () => document.querySelector('#plan-a')!.textContent!;

  it('closes the review when the re-read desk holds the operation', async () => {
    let state: Json = {};
    const { desk, sent } = await openPlanningPage(CalendarPage, {
      path: '/page?plan=a',
      workspace: planningWorkspace({ schedules: [plan('a', due)] }),
      routes: {
        'GET /drafts/draft': () => ({ ...draft, limitBreaches: [] }),
        'GET /workspace': () => ({ ...planningWorkspace({ schedules: [plan('a', due)] }), ...state }),
        'POST /schedules/a/queue': (body) => {
          state = { publicationOperations: [operation('a', due, { id: body.operationId })] };
          return lost();
        },
      },
    });
    await press('Review delivery');
    dialog()!.querySelector<HTMLInputElement>('input[type="checkbox"]')!.click();
    await settle();
    await press('Add to delivery queue');
    expect(dialog()).toBeNull();
    expect(desk.notice.value).toContain('The reviewed post is queued');
    expect(desk.error.value).toBeNull();
    expect(sent).toHaveLength(1);
  });

  it.each([
    ['nothing answers', () => lost()],
    ['a gateway answers', () => new Response(null, { status: 502 })],
  ])('says nobody knows, and never that the post stays unsent: %s', async (_name, answer) => {
    const { desk } = await authorize(answer);
    expect(dialog()!.textContent).toContain('It is not known whether the post is queued');
    expect(text()).not.toContain('The post was not queued');
    expect(desk.error.value).toContain('No answer came back');
    await press('Not now');
    expect(row()).not.toContain('Nobody has authorized this delivery');
    expect(row()).toContain('Check the status before you act or post by hand');
    await press('Check status');
    expect(row()).toContain('Nobody has authorized this delivery');
  });

  it('is sent again from the open review as the same operation', async () => {
    let attempts = 0;
    const { sent } = await authorize((body) =>
      ++attempts === 1 ? lost() : operation('a', due, { id: body.operationId }),
    );
    await press('Add to delivery queue');
    expect(sent.map(({ body }) => body.operationId)).toEqual([sent[0]!.body.operationId, sent[0]!.body.operationId]);
    expect(dialog()).toBeNull();
  });

  it('says why the API refused it, and shows the plan as it stands now', async () => {
    const { state, routes } = await openPlanningPage(CalendarPage, {
      path: '/page?plan=a',
      workspace: planningWorkspace({ schedules: [plan('a', due)] }),
      routes: { 'GET /drafts/draft': () => ({ ...draft, limitBreaches: [] }) },
    });
    routes['POST /schedules/a/queue'] = () => {
      state.workspace = planningWorkspace({ schedules: [plan('a', due, { status: 'cancelled' })] });
      return problem(409, 'The plan was cancelled.', { reason: 'plan_cancelled' });
    };
    await press('Review delivery');
    dialog()!.querySelector<HTMLInputElement>('input[type="checkbox"]')!.click();
    await settle();
    await press('Add to delivery queue');
    expect(dialog()!.textContent).toContain('The post was not queued');
    expect(dialog()!.textContent).toContain('The plan was cancelled.');
    expect(row()).toContain('Cancelled');
  });
});

describe('a cancel whose answer was lost', () => {
  const due = fromNow(5);
  const queuedPlan = (status = 'queued') => ({
    schedules: [plan('a', due, { status })],
    publicationOperations: [operation('a', due, { status, phase: status, canCancel: status === 'queued' })],
  });

  async function cancel(isDone: boolean) {
    let current = queuedPlan();
    const opened = await openPlanningPage(CalendarPage, {
      path: '/page?plan=a',
      routes: {
        'GET /workspace': () => planningWorkspace(current),
        'POST /schedules/a/cancel': () => {
          if (isDone) current = queuedPlan('cancelled');
          return lost();
        },
      },
    });
    await press('Cancel queue item');
    await press('Cancel delivery');
    return opened;
  }

  it('is told as done when the desk says so', async () => {
    const { desk, sent } = await cancel(true);
    expect(sent[0]!.body).toEqual({ expectedScheduledAt: due });
    expect(desk.notice.value).toBe('The delivery is cancelled. Nothing was sent.');
    expect(document.querySelector('#plan-a')!.textContent).toContain('Cancelled');
  });

  it('leaves the row in doubt otherwise', async () => {
    const { desk } = await cancel(false);
    expect(desk.error.value).toContain('No answer came back');
    expect(document.querySelector('#plan-a')!.textContent).toContain('No answer came back to the last act');
  });
});

describe('a first save whose answer was lost', () => {
  it('is taken over by the next one, so there is one post', async () => {
    const stored = new Map<string, Json>();
    let attempts = 0;
    const { sent, router } = await openPosts('/posts/new', {
      routes: {
        'POST /drafts': (body) => {
          const id = String(body.operationId);
          if (!stored.has(id)) stored.set(id, post(`post-${stored.size}`, { ...body, revision: 1 }));
          return ++attempts === 1 ? lost() : stored.get(id);
        },
        'PUT /drafts/post-0': (body) => post('post-0', { ...body, revision: 2 }),
        'GET /drafts/post-0': () => post('post-0', { caption: 'First, then more', revision: 2 }),
      },
    });
    await type(field('Post caption'), 'First');
    await press('Save');
    expect(text()).toContain('Unsaved');
    await type(field('Post caption'), 'First, then more');
    await press('Save');
    expect(stored.size).toBe(1);
    expect(sent('PUT /drafts/post-0')[0]!.body).toMatchObject({ caption: 'First, then more', expectedRevision: 1 });
    expect(router.currentRoute.value.path).toBe('/posts/post-0');
  });

  it('is not repeated once it was refused for what it held', async () => {
    let attempts = 0;
    const { sent, desk } = await openPosts('/posts/new', {
      routes: {
        'POST /drafts': (body) =>
          ++attempts === 1 ? problem(400, 'Use a shorter title.') : post('stored', { ...body, revision: 1 }),
        'GET /drafts/stored': () => post('stored'),
      },
    });
    await type(field('Post title'), 'A long title');
    await press('Save');
    expect(desk.error.value).toBe('Use a shorter title.');
    await type(field('Post title'), 'Short');
    await press('Save');
    expect(sent('POST /drafts').map(({ body }) => body.title)).toEqual(['A long title', 'Short']);
    expect(desk.notice.value).toBe('Post saved.');
  });
});

describe('a copy whose answer was lost', () => {
  it('is opened by the next press instead of made twice', async () => {
    let attempts = 0;
    const { sent, router } = await openPosts('/posts/one', {
      workspace: postsWorkspace({ drafts: [listed(post('one'))] }),
      routes: {
        'GET /drafts/one': () => post('one'),
        'GET /drafts/copy': () => post('copy'),
        'POST /drafts/one/duplicate': () => (++attempts === 1 ? lost() : post('copy')),
      },
    });
    await choose('Actions for Post one', 'Make a copy');
    expect(findButton('Save')).toBeDefined();
    await choose('Actions for Post one', 'Make a copy');
    const ids = sent('POST /drafts/one/duplicate').map(({ body }) => body.operationId);
    expect(ids).toEqual([ids[0], ids[0]]);
    expect(ids[0]).toMatch(/^[\da-f-]{36}$/);
    expect(router.currentRoute.value.path).toBe('/posts/copy');
  });
});

describe('a write that makes or pays for something', () => {
  type Desk = ReturnType<typeof createMarketingWorkspace>;
  const image = (name = 'coat.png') => new File(['x'], name, { type: 'image/png', lastModified: 1 });
  const card = (title: string) => ({ productId: 'product', presetId: 't02-bone', title, locale: LocaleType.Uzbek });
  const generation = (prompt: string) => ({ provider: 'openai', prompt, referenceAssetIds: [] });
  const batch = (locale: LocaleType) => ({
    productIds: ['product'],
    locale,
    presetId: 't02-bone',
    channels: [ChannelType.Telegram],
    template: null,
  });
  const story = (locale: LocaleType) => ({
    link: 'https://blog.example.test/one',
    productId: 'product',
    channels: [ChannelType.Telegram],
    locale,
    presetId: 't02-bone',
  });
  const acts: readonly [string, (desk: Desk) => Promise<unknown>, (desk: Desk) => Promise<unknown>][] = [
    ['generation-jobs', (desk) => desk.generate(generation('A')), (desk) => desk.generate(generation('B'))],
    ['cards/render', (desk) => desk.renderCard(card('A')), (desk) => desk.renderCard(card('B'))],
    ['assist/text', (desk) => desk.assist('A', 'caption', 'uz'), (desk) => desk.assist('B', 'caption', 'uz')],
    ['automation/drafts', (desk) => desk.createDrafts(batch('uz')), (desk) => desk.createDrafts(batch('ru'))],
    ['automation/fill', (desk) => desk.fillSlots(14), (desk) => desk.fillSlots(7)],
    ['blog/stories/draft', (desk) => desk.draftFromStory(story('uz')), (desk) => desk.draftFromStory(story('ru'))],
    [
      'assets',
      (desk) => desk.upload(image(), 'Shoot', 'front'),
      (desk) => desk.upload(image('b.png'), 'Shoot', 'front'),
    ],
  ];

  /** Answers each write in turn and collects the operation ids it named. */
  function serve(route: string, answers: readonly (() => Response)[]) {
    const ids: string[] = [];
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
        const { pathname } = new URL(String(input instanceof Request ? input.url : input), 'https://localhost');
        if (pathname === '/api/marketing/workspace') return Response.json(workspaceFixture());
        if (pathname !== `/api/marketing/${route}`) return problem(404);
        const body = init?.body instanceof FormData ? Object.fromEntries(init.body) : JSON.parse(String(init?.body));
        ids.push(String(body.operationId));
        return answers[ids.length - 1]?.() ?? problem(400, 'Refused.');
      }),
    );
    return { ids, desk: createMarketingWorkspace(vi.fn()) };
  }

  it.each(acts)('is repeated under its first id until it is answered: %s', async (route, act, other) => {
    const { ids, desk } = serve(route, [() => lost(), () => new Response(null, { status: 504 })]);
    await act(desk);
    expect(desk.error.value).toContain('nothing is done twice');
    await act(desk);
    await act(desk);
    expect(ids[0]).toMatch(/^[\da-f]{8}-[\da-f-]{27}$/);
    expect(new Set(ids).size).toBe(1);
    await other(desk);
    expect(ids[3]).not.toBe(ids[0]);
  });

  it('is a new one after its answer came', async () => {
    const job = { id: 'job', kind: 'image', provider: 'openai', prompt: 'A', status: 'queued', outputAssetIds: [] };
    const done = () => Response.json({ ...job, createdAt: '2026-09-01T00:00:00Z' });
    const { ids, desk } = serve('generation-jobs', [done, done]);
    await desk.generate(generation('A'));
    await desk.generate(generation('A'));
    expect(ids[1]).not.toBe(ids[0]);
  });

  it.each([
    [502, 'Text generation failed.'],
    [409, 'The text of this request is lost.'],
  ])('says a paid answer is lost for good, and pays again only on the next press (%i)', async (status, detail) => {
    const { ids, desk } = serve('assist/text', [
      () => problem(status, detail, { reason: 'operation_unknown' }),
      () => Response.json({ text: 'New text', provider: 'openai', model: 'test' }),
    ]);
    await desk.assist('A', 'caption', 'uz');
    expect(ids).toHaveLength(1);
    expect(desk.error.value).toContain('it may be paid for');
    await desk.assist('A', 'caption', 'uz');
    expect(ids[1]).not.toBe(ids[0]);
  });

  it('is waited for while its first request still runs', async () => {
    const running = () => problem(409, 'The first request still runs.', { reason: 'operation_running' });
    const { ids, desk } = serve('assist/text', [running, running]);
    await desk.assist('A', 'caption', 'uz');
    expect(desk.error.value).toBe('The first request still runs.');
    await desk.assist('A', 'caption', 'uz');
    expect(ids[1]).toBe(ids[0]);
  });
});
