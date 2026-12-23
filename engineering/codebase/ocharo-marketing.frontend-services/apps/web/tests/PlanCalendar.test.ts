/// <reference types="node" />
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import ConnectionReadiness from '../src/presentation/connections/ConnectionReadiness.vue';
import CalendarPage from '../src/presentation/delivery/pages/CalendarPage.vue';
import {
  closePlanningPages,
  dialog,
  findButton,
  findUnavailable,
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

const zone = process.env.TZ;
beforeEach(() => {
  process.env.TZ = 'America/Los_Angeles';
  vi.useFakeTimers({ toFake: ['Date'], now: new Date('2026-10-07T06:00:00Z') });
});
afterEach(() => {
  closePlanningPages();
  vi.useRealTimers();
  if (zone === undefined) delete process.env.TZ;
  else process.env.TZ = zone;
});

const schedules = [
  plan('past', '2026-06-01T07:00:00Z'),
  plan('late', '2026-10-06T07:00:00Z'),
  // 20:30 UTC on Friday is Saturday in Tashkent.
  plan('night', '2026-10-09T20:30:00Z'),
  plan('next', '2026-10-13T07:00:00Z'),
];

const agenda = () => [...document.querySelectorAll('article')].map((item) => item.id);

describe('the week of plans', () => {
  it('lists the shown week only, and opens a delivery on demand', async () => {
    await openPlanningPage(CalendarPage, { workspace: planningWorkspace({ schedules }) });
    expect(agenda()).toEqual(['plan-late', 'plan-night']);
    expect(findButton('Review delivery')).toBeUndefined();
    await press('Delivery', document.querySelector('#plan-night')!);
    expect(findButton('Review delivery')).toBeDefined();
    await press('Next week');
    expect(agenda()).toEqual(['plan-next']);
  });

  it('puts a plan on its Tashkent day, whatever zone the browser is in', async () => {
    await openPlanningPage(CalendarPage, { workspace: planningWorkspace({ schedules }) });
    const saturday = [...document.querySelectorAll('div')].find(
      (item) => item.className.includes('min-h-48') && item.textContent?.trim().startsWith('Sat'),
    )!;
    expect(saturday.textContent).toContain('Post night');
    expect(saturday.textContent).toContain('01:30');
    expect(saturday.textContent).toContain('10');
  });

  it('opens the week and the delivery of the plan its address names', async () => {
    await openPlanningPage(CalendarPage, { path: '/page?plan=past', workspace: planningWorkspace({ schedules }) });
    expect(agenda()).toEqual(['plan-past']);
    expect(text()).toContain('The planned time has passed. Create a plan with a new time.');
  });

  it('tells a missed plan from a coming one, and points at decisions waiting in other weeks', async () => {
    await openPlanningPage(CalendarPage, {
      workspace: planningWorkspace({
        schedules,
        publicationOperations: [
          operation('next', '2026-10-13T07:00:00Z', { status: 'held', phase: 'held', canQueueAgain: true }),
        ],
      }),
    });
    expect(document.querySelector('#plan-late')!.textContent).toContain('Overdue');
    expect(document.querySelector('#plan-night')!.textContent).toContain('Planned');
    expect(text()).toContain('Deliveries of other weeks that wait for you: 1.');
  });

  it('asks before it cancels a plan', async () => {
    const { sent } = await openPlanningPage(CalendarPage, { workspace: planningWorkspace({ schedules }) });
    await press('Cancel', document.querySelector('#plan-night')!);
    expect(sent).toEqual([]);
    await press('Cancel plan');
    expect(sent.map((call) => call.route)).toEqual(['POST /schedules/night/cancel']);
  });

  it('moves a plan nothing was sent for, and offers it for no other', async () => {
    const started = { status: 'running', phase: 'dispatching', dispatchStartedAt: '2026-10-06T07:00:00Z' };
    const { sent, desk } = await openPlanningPage(CalendarPage, {
      workspace: planningWorkspace({
        schedules: [...schedules, plan('gone', '2026-10-08T07:00:00Z', { status: 'queued' })],
        publicationOperations: [operation('gone', '2026-10-08T07:00:00Z', started)],
      }),
      routes: { 'POST /schedules/night/move': () => plan('night', '2026-10-10T07:00:00Z') },
    });
    expect(findButton('Move', document.querySelector('#plan-gone')!)).toBeUndefined();
    await press('Move', document.querySelector('#plan-night')!);
    const time = dialog()!.querySelector<HTMLInputElement>('input[type="text"]')!;
    await type(time, '2026-10-10 12:00');
    time.dispatchEvent(new Event('blur'));
    await settle();
    await press('Move plan');
    expect(sent).toEqual([
      {
        route: 'POST /schedules/night/move',
        body: { scheduledAt: '2026-10-10T07:00:00.000Z', expectedScheduledAt: '2026-10-09T20:30:00Z' },
      },
    ]);
    expect(desk.notice.value).toContain('Plan moved');
  });

  it('tells a person without approval access why they cannot move or cancel a plan', async () => {
    const { sent } = await openPlanningPage(CalendarPage, {
      workspace: planningWorkspace({ schedules }),
      canApprove: false,
    });
    expect(text()).toContain('Only people with approval access can move or cancel a plan.');
    for (const act of ['Move', 'Cancel']) {
      findUnavailable(act, document.querySelector('#plan-night')!)!.click();
      await settle();
      expect(dialog()).toBeNull();
    }
    expect(sent).toEqual([]);
  });
});

describe('a week the desk does not list', () => {
  const coverage = { schedulesAfter: '2026-10-05T07:00:00Z' };
  /** The older plans, two pages of them in the week of 28 September. */
  const older = Array.from({ length: 130 }, (_, index) =>
    plan(`old-${index}`, new Date(Date.UTC(2026, 8, 29) + index * 60_000).toISOString(), { status: 'published' }),
  );
  const answer = (_: unknown, query: URLSearchParams) => {
    const [from, to] = [query.get('from')!, query.get('to')!].map(Date.parse) as [number, number];
    const found = [...older, plan('late', '2026-10-06T07:00:00Z', { draftTitle: 'An older copy' })].filter(
      ({ scheduledAt }) => Date.parse(String(scheduledAt)) >= from && Date.parse(String(scheduledAt)) < to,
    );
    const [pageNumber, pageSize] = [Number(query.get('pageNumber')), Number(query.get('pageSize'))];
    const items = found.slice((pageNumber - 1) * pageSize, pageNumber * pageSize);
    return { items, pageNumber, pageSize, totalCount: found.length };
  };

  it('is read whole, by its Tashkent days, and the desk’s copy of a plan stays', async () => {
    const reads: string[] = [];
    await openPlanningPage(CalendarPage, {
      workspace: planningWorkspace({ schedules, coverage }),
      routes: {
        'GET /schedules': (body, query) => {
          reads.push(`${query.get('from')} ${query.get('to')} ${query.get('pageNumber')}`);
          return answer(body, query);
        },
      },
    });
    expect(agenda()).toEqual(['plan-late', 'plan-night']);
    expect(text()).not.toContain('An older copy');
    await press('Previous week');
    expect(agenda()).toHaveLength(130);
    expect(reads).toEqual([
      '2026-10-04T19:00:00.000Z 2026-10-05T07:00:00.001Z 1',
      '2026-09-27T19:00:00.000Z 2026-10-04T19:00:00.000Z 1',
      '2026-09-27T19:00:00.000Z 2026-10-04T19:00:00.000Z 2',
    ]);
  });

  it('says a failed read failed instead of an empty week, and reads it again on request', async () => {
    const { routes } = await openPlanningPage(CalendarPage, {
      workspace: planningWorkspace({ schedules, coverage }),
      routes: { 'GET /schedules': () => problem(503) },
    });
    await press('Previous week');
    expect(text()).toContain('Some plans of this week could not be read');
    expect(text()).not.toContain('No plans in this week');
    routes['GET /schedules'] = answer;
    await press('Retry');
    expect(agenda()).toHaveLength(130);
    expect(text()).not.toContain('could not be read');
  });

  it('asks for nothing while the desk lists every plan', async () => {
    const read = vi.fn();
    await openPlanningPage(CalendarPage, {
      workspace: planningWorkspace({ schedules, coverage: {} }),
      routes: { 'GET /schedules': read },
    });
    await press('Previous week');
    expect(read).not.toHaveBeenCalled();
    expect(text()).toContain('No plans in this week');
  });
});

describe('verifying a channel account', () => {
  const connection = (planningWorkspace().connections as Record<string, unknown>[])[0]!;
  const open = (heldCount: number | undefined, canApprove = true) =>
    openPlanningPage(
      {
        components: { ConnectionReadiness },
        data: () => ({ connection }),
        template: '<ConnectionReadiness :connection />',
      },
      { canApprove, routes: { 'POST /connections/telegram/verify': () => ({ ...connection, heldCount }) } },
    );

  it.each([
    [undefined, 'status were checked.'],
    [2, 'Queued posts held until you review them again: 2.'],
  ])('tells how many queued posts it held (%s)', async (heldCount, message) => {
    const { desk } = await open(heldCount);
    await press('Verify account');
    expect(desk.notice.value?.endsWith(message)).toBe(true);
  });

  it('takes approval access', async () => {
    const { sent } = await open(undefined, false);
    expect(text()).toContain('Only people with approval access can verify a channel account.');
    findUnavailable('Verify account')!.click();
    await settle();
    expect(sent).toEqual([]);
  });
});
