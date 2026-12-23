import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { feedbackBus } from '@ocharomarketing/connect/Feedback';

import CreativeImportsPage from '../src/presentation/posts/pages/CreativeImportsPage.vue';
import ResultsPage from '../src/presentation/results/ResultsPage.vue';
import { overview } from './helpers/Overview';
import {
  closePlanningPages,
  draft,
  findButton,
  openPlanningPage,
  plan,
  planningWorkspace,
  press,
  problem,
  settle,
  text,
  type,
} from './helpers/PlanningDesk';

type Json = Record<string, unknown>;

beforeEach(() => {
  vi.spyOn(feedbackBus, 'notify');
});
afterEach(closePlanningPages);

const metric = (planId: string, value: number): Json => ({
  id: `metric-${planId}-${value}`,
  scheduleId: planId,
  connectionId: 'x',
  provider: 'x',
  receiptId: 'receipt',
  name: 'views',
  value,
  availability: 'observed',
  observedAt: '2026-10-06T06:00:00Z',
  scope: 'post',
  aggregation: 'cumulative',
});
const cache = (planId: string, value: number, overrides: Json = {}): Json => ({
  scheduleId: planId,
  observations: [metric(planId, value)],
  history: [metric(planId, value)],
  historyTruncated: false,
  ...overrides,
});
const published = (...ids: string[]) =>
  planningWorkspace({ schedules: ids.map((id) => plan(id, '2026-10-05T06:00:00Z', { status: 'published' })) });
const reads = () =>
  vi
    .mocked(fetch)
    .mock.calls.map(([url]) => String(url))
    .filter((url) => url.includes('/metrics'));
const notified = () => vi.mocked(feedbackBus.notify).mock.calls.map(([notice]) => notice.description);

describe('saved results', () => {
  it('reads the metrics of every published plan at once', async () => {
    await openPlanningPage(ResultsPage, {
      workspace: published('one', 'two', 'three'),
      routes: {
        'GET /operations': () => overview(),
        'GET /operations/metrics': () => [cache('one', 1200), cache('two', 34), cache('three', 5)],
      },
    });
    expect(reads()).toEqual(['/api/marketing/operations/metrics']);
    expect(text()).toContain('1,200');
  });

  it('asks nothing while no post is published', async () => {
    await openPlanningPage(ResultsPage, { routes: { 'GET /operations': () => overview() } });
    expect(reads()).toEqual([]);
  });

  it('says when the history covers only the latest plans', async () => {
    const totals = { products: 1, assets: 1, drafts: 1, schedules: 640, generationJobs: 0, publicationOperations: 0 };
    const routes = {
      'GET /operations': () => overview(),
      'GET /operations/metrics': () => [cache('one', 1200)],
    };
    await openPlanningPage(ResultsPage, { workspace: { ...published('one'), totals }, routes });
    expect(text()).toContain('Taken from the latest 1 of 640 plans.');
    closePlanningPages();
    await openPlanningPage(ResultsPage, {
      workspace: { ...published('one'), totals: { ...totals, schedules: 1 } },
      routes,
    });
    expect(text()).not.toContain('Taken from the latest');
  });

  it('reads a plan the shared answer left out, instead of calling it empty', async () => {
    await openPlanningPage(ResultsPage, {
      workspace: published('one', 'older'),
      routes: {
        'GET /operations': () => overview(),
        'GET /operations/metrics': () => [cache('one', 12)],
        'GET /schedules/older/metrics': () => cache('older', 777),
      },
    });
    expect(text()).toContain('777');
    expect(text()).not.toContain('No saved observations.');
  });

  it('says a failed read failed, and reads again', async () => {
    let isUp = false;
    await openPlanningPage(ResultsPage, {
      workspace: published('one'),
      routes: {
        'GET /operations': () => overview(),
        'GET /operations/metrics': () => (isUp ? [cache('one', 12)] : problem(503)),
      },
    });
    expect(text()).toContain('Saved results are unavailable right now.');
    expect(text()).not.toContain('No saved observations.');
    isUp = true;
    await press('Retry');
    expect(text()).toContain('Views');
    expect(text()).not.toContain('unavailable right now');
  });

  it('counts the history it shows and reads the rest on request', async () => {
    const older = Array.from({ length: 30 }, (_, index) => metric('one', index));
    await openPlanningPage(ResultsPage, {
      workspace: published('one'),
      routes: {
        'GET /operations': () => overview(),
        'GET /operations/metrics': () => [cache('one', 29, { history: older.slice(-20), historyTruncated: true })],
        'GET /schedules/one/metrics': () => cache('one', 29, { history: older }),
      },
    });
    expect(text()).toContain('Showing the latest 20 observations');
    await press('Read more history');
    expect(text()).toContain('Observation history · 30');
    expect(text()).not.toContain('Showing the latest');
  });

  it('flags the last channel read only when it went wrong', async () => {
    const lastAttempt = (status: string) => ({ attemptedAt: '2026-10-06T06:00:00Z', status, message: 'Read' });
    await openPlanningPage(ResultsPage, {
      workspace: published('one', 'two'),
      routes: {
        'GET /operations': () => overview(),
        'GET /operations/metrics': () => [
          cache('one', 1, { lastAttempt: lastAttempt('succeeded') }),
          cache('two', 2, { lastAttempt: lastAttempt('failed') }),
        ],
      },
    });
    expect(text().match(/Needs attention/g)).toHaveLength(1);
  });
});

describe('results recorded by hand', () => {
  const observation = (title: string): Json => ({
    observation: {
      id: 'observation',
      channel: 'instagram',
      postUrl: 'https://example.test/post',
      title,
      publishedAt: '2026-10-05T06:00:00Z',
      observedAt: new Date().toISOString(),
      reach: 12_500,
      evidenceNote: 'Insights',
    },
    recordedAt: '2026-10-06T06:00:00Z',
    recordedBy: 'operator-1',
    source: 'manual',
  });
  const field = (selector: string) => document.querySelector(`form ${selector}`);
  const send = async () => {
    document.querySelector('form')!.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
    await settle();
  };
  async function open(record: (body: Json) => unknown) {
    const page = await openPlanningPage(ResultsPage, {
      routes: {
        'GET /operations': () => overview({ observations: [observation('Reel')], observationCount: 500 }),
        'POST /operations/observations': record,
      },
    });
    await press('Add observation');
    await type(field('input[maxlength="160"]'), 'Reel');
    await type(field('input[type="url"]'), 'https://example.test/post');
    await type(field('input[type="number"]'), '7');
    await type(field('textarea'), 'Insights');
    return page;
  }

  it('says how many of all records are shown', async () => {
    await openPlanningPage(ResultsPage, {
      routes: { 'GET /operations': () => overview({ observations: [observation('Reel')], observationCount: 500 }) },
    });
    expect(text()).toContain('Showing the latest 1 of 500 records.');
    expect(text()).toContain('12,500');
  });

  it('reports the same problem every time it stops a save', async () => {
    const { sent } = await open(() => ({}));
    await type(field('input[type="datetime-local"]'), '');
    await send();
    await send();
    const message = 'Fill in when the post was published and when you read its results.';
    expect(notified().filter((description) => description === message)).toHaveLength(2);
    expect(sent).toEqual([]);
  });

  it('records corrected values after a lost answer instead of being refused forever', async () => {
    const stored = new Map<string, unknown>();
    const { sent, desk } = await open((body) => {
      const id = String(body.id);
      if (stored.has(id)) return problem(409, 'That observation identifier already records different values.');
      stored.set(id, body);
      if (stored.size === 1) return problem(503);
      return { observation: body, recordedAt: '2026-10-07T06:00:00Z', recordedBy: 'operator-1', source: 'manual' };
    });
    await send();
    await type(field('input[type="number"]'), '9');
    await send();
    expect(desk.error.value).toBe('That observation identifier already records different values.');
    await send();
    expect(sent.map(({ body }) => body.views)).toEqual([7, 9, 9]);
    expect(new Set(sent.map(({ body }) => body.id)).size).toBe(2);
    expect(document.querySelector('form')).toBeNull();
  });
});

describe('Studio imports', () => {
  const choose = async (input: Element, name: string) => {
    Object.defineProperty(input, 'files', { configurable: true, value: [new File(['x'], name)] });
    input.dispatchEvent(new Event('change', { bubbles: true }));
    await settle();
  };
  async function open(answer: () => unknown) {
    const page = await openPlanningPage(CreativeImportsPage, { routes: { 'POST /creative-imports': answer } });
    const [manifest, image] = document.querySelectorAll('input[type="file"]');
    await choose(manifest!, 'review.json');
    await choose(image!, 'look.png');
    page.wrapper.findComponent({ name: 'MarketingSelect' }).vm.$emit('update:modelValue', 'product');
    await settle();
    document.querySelector('form')!.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
    await settle();
    return page;
  }

  it('asks for the piece until one is chosen', async () => {
    await openPlanningPage(CreativeImportsPage);
    expect(text()).toContain('Choose an existing piece');
  });

  it('shows why the API refused the export', async () => {
    const reason = 'The Studio review manifest is invalid or does not match its image.';
    const { desk } = await open(() => problem(400, reason));
    expect(desk.error.value).toBe(reason);
    expect(findButton('Import as a draft')!.disabled).toBe(false);
  });

  it('links the draft the export became', async () => {
    await open(() => ({ draft, reused: false }));
    expect(text()).toContain('Imported as a draft for review.');
    expect(document.querySelector('a')!.getAttribute('href')).toBe('/posts/draft');
  });

  it('says when an earlier import answered, with or without its draft', async () => {
    await open(() => ({ draft, reused: true }));
    expect(text()).toContain('This export was imported before. Its first draft is kept.');
    closePlanningPages();
    await open(() => ({ reused: true }));
    expect(text()).toContain('its draft is gone');
    expect(document.querySelector('a')).toBeNull();
  });
});
