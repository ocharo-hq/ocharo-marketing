import { afterEach, describe, expect, it } from 'vitest';

import AutomationPage from '../src/presentation/automation/AutomationPage.vue';
import CalendarPage from '../src/presentation/delivery/pages/CalendarPage.vue';
import MonitoringPage from '../src/presentation/delivery/pages/MonitoringPage.vue';
import { MarketingDecoders } from '../src/integration/common';
import { workspaceFixture } from './helpers/MarketingApp';
import { overview } from './helpers/Overview';
import {
  closePlanningPages,
  dialog,
  draft,
  fromNow,
  openPlanningPage,
  operation,
  plan,
  planningWorkspace,
  press,
  problem,
  settle,
  text,
} from './helpers/PlanningDesk';
import { later } from './helpers/PostsDesk';

type Json = Record<string, unknown>;

afterEach(closePlanningPages);

const due = fromNow(5);
/** A desk that lists a plan and not its post. */
const cut = () =>
  planningWorkspace({
    drafts: [],
    schedules: [plan('a', due)],
    coverage: { draftsUpdatedAfter: '2026-09-10T00:00:00Z' },
  });
const changed = 'The planned revision is not the approved post any more. Create a new plan.';

/** Opens the delivery of a plan whose post the desk does not list. */
const open = (post: () => unknown, more: Json = {}) =>
  openPlanningPage(CalendarPage, {
    path: '/page?plan=a',
    workspace: cut(),
    routes: { 'GET /drafts/draft': post, ...more } as never,
  });

describe('a plan whose post the desk does not list', () => {
  it('claims nothing about the post before it was read', async () => {
    const { pending, resolve } = later<Json>();
    await open(() => pending);
    expect(text()).not.toContain('deleted');
    expect(text()).not.toContain(changed);
    resolve({ ...draft, limitBreaches: [] });
    await settle();
    expect(text()).not.toContain('has not loaded yet');
  });

  it('can be queued once its post was read', async () => {
    const { sent } = await open(() => ({ ...draft, limitBreaches: [] }), {
      'POST /schedules/a/queue': (body: Json) => operation('a', due, { id: body.operationId }),
    });
    await press('Review delivery');
    dialog()!.querySelector<HTMLInputElement>('input[type="checkbox"]')!.click();
    await settle();
    await press('Add to delivery queue');
    expect(sent.map((call) => call.route)).toEqual(['POST /schedules/a/queue']);
  });

  it('is refused only once its post proved to be gone', async () => {
    await open(() => problem(404));
    expect(text()).toContain(changed);
  });

  it('says a failed read is no answer', async () => {
    await open(() => problem(503));
    expect(text()).toContain('The post of this plan has not loaded yet.');
    expect(text()).not.toContain(changed);
  });
});

describe('numbers a cut desk cannot count', () => {
  const settings = {
    slots: [],
    draftNewCatalogueProducts: false,
    defaultPresetId: 't02-bone',
    defaultChannels: ['telegram'],
    defaultLocale: 'uz',
    captionTemplates: {},
    autoSyncHours: 0,
    autoFillDays: 0,
    revision: 4,
  };
  const automation = (workspace: Json) =>
    openPlanningPage(AutomationPage, {
      workspace,
      routes: {
        'GET /automation': () => settings,
        'GET /automation/status': () => ({ lastFillPlanned: 0 }),
        'GET /blog/stories': () => [],
        'GET /schedules': () => ({ items: [], pageNumber: 1, pageSize: 50, totalCount: 0 }),
      },
    });

  it('are not guessed', async () => {
    await automation(cut());
    expect(text()).toContain('Monitoring counts the approved posts without a plan.');
    expect(text()).not.toContain('Approved posts without a plan: ');
  });

  it('are counted while the desk lists everything', async () => {
    await automation(planningWorkspace({ coverage: {} }));
    expect(text()).toContain('Approved posts without a plan: 1.');
  });
});

describe('a delivery that waits for a decision', () => {
  const unknown = { status: 'unknown', phase: 'unknown', message: 'The outcome is uncertain.', canConfirm: true };
  const monitor = (identity: Json) => {
    const waiting = operation('old', fromNow(-1), unknown);
    const snapshot = waiting.snapshot as Json;
    const named = { ...waiting, snapshot: { ...snapshot, identity: { ...(snapshot.identity as Json), ...identity } } };
    return openPlanningPage(MonitoringPage, {
      workspace: planningWorkspace({
        schedules: [plan('old', fromNow(-1), { status: 'unknown' })],
        publicationOperations: [named],
      }),
      routes: { 'GET /operations': () => overview({ unknown: 1, attentionDeliveries: [named] }) },
    });
  };
  const example = () => [...document.querySelectorAll('input')].map((item) => item.placeholder).join(' ');

  it('shows a post address of its own public channel', async () => {
    await monitor({ username: 'ocharo_example' });
    await press('It is on the channel');
    expect(example()).toContain('https://t.me/ocharo_example/123');
  });

  it('shows a post address of its own private channel', async () => {
    await monitor({ username: undefined });
    await press('It is on the channel');
    expect(example()).toContain('https://t.me/c/123/123');
  });
});

describe('the wire of the desk', () => {
  const accepts = (value: unknown) => MarketingDecoders.accepts(MarketingDecoders.workspace, value);

  it('leaves out what was not cut', () => {
    const { coverage, ...rest } = workspaceFixture();
    expect(coverage).toBeDefined();
    expect(accepts({ ...rest, coverage: {} })).toBe(true);
    expect(accepts({ ...rest, coverage: { schedulesAfter: due } })).toBe(true);
    expect(accepts(rest)).toBe(false);
  });
});
