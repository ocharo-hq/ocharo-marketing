import { afterEach, describe, expect, it } from 'vitest';

import TodayPage from '../src/presentation/common/pages/TodayPage.vue';
import {
  closePlanningPages,
  DeliverySettings,
  dialog,
  draft,
  findButton,
  findUnavailable,
  fromNow,
  openPlanningPage,
  operation,
  plan,
  planningWorkspace,
  press,
  problem,
  settle,
  text,
  type SentCall,
} from './helpers/PlanningDesk';

type Json = Record<string, unknown>;

afterEach(closePlanningPages);

const seen = fromNow(5);
const elsewhere = fromNow(100);
const stored = { 'GET /drafts/draft': () => ({ ...draft, limitBreaches: [] }) };
const review = () => press('Review delivery of Post a');
/** The writes on plans; the page's card preview posts too. */
const onPlans = (sent: readonly SentCall[]) => sent.filter(({ route }) => route.startsWith('POST /schedules/'));
const authorize = async () => {
  dialog()!.querySelector<HTMLInputElement>('input[type="checkbox"]')!.click();
  await settle();
  await press('Add to delivery queue');
};

describe('queueing a plan from Today', () => {
  it('asks for the same authorization as the calendar and queues the time on screen', async () => {
    let isQueued = false;
    const { sent, desk, routes } = await openPlanningPage(TodayPage, { routes: stored });
    routes['GET /workspace'] = () =>
      planningWorkspace({
        schedules: [plan('a', seen, isQueued ? { status: 'queued' } : {})],
        publicationOperations: isQueued ? [operation('a', seen)] : [],
      });
    routes['POST /schedules/a/queue'] = (body: Json) => {
      isQueued = true;
      return operation('a', seen, { id: body.operationId });
    };
    await desk.refresh();
    await settle();

    await review();
    expect(dialog()!.textContent).toContain('Authorize delivery');
    expect(findButton('Add to delivery queue')!.disabled).toBe(true);
    await authorize();

    expect(onPlans(sent).map(({ route }) => route)).toEqual(['POST /schedules/a/queue']);
    expect(onPlans(sent)[0]!.body).toMatchObject({ expectedScheduledAt: seen, expectedDraftRevision: 2 });
    expect(dialog()).toBeNull();
    expect(desk.notice.value).toContain('The reviewed post is queued.');
    expect(findButton('Review delivery of Post a')).toBeUndefined();
  });

  it.each([
    ['stays among the next plans', []],
    ['moved past the plans Today shows', [plan('b', fromNow(6)), plan('c', fromNow(7)), plan('d', fromNow(8))]],
  ])('queues nothing and asks again when the plan moved and %s', async (_, others) => {
    let at = seen;
    const { sent } = await openPlanningPage(TodayPage, {
      routes: {
        ...stored,
        'GET /workspace': () => planningWorkspace({ schedules: [plan('a', at), ...others] }),
        'POST /schedules/a/queue': (body) => {
          if (body.expectedScheduledAt === elsewhere) return operation('a', elsewhere, { id: body.operationId });
          at = elsewhere;
          return problem(409, 'The plan was moved meanwhile.', { reason: 'schedule_changed', scheduledAt: elsewhere });
        },
      },
    });
    await review();

    await authorize();

    expect(onPlans(sent).map(({ body }) => body.expectedScheduledAt)).toEqual([seen]);
    expect(dialog()!.textContent).toContain('Someone else moved this plan');
    expect(findButton('Add to delivery queue')!.disabled).toBe(true);
    await authorize();
    expect(onPlans(sent).map(({ body }) => body.expectedScheduledAt)).toEqual([seen, elsewhere]);
    expect(dialog()).toBeNull();
  });

  it('offers it only for a plan that can still be queued, and says what stops it', async () => {
    await openPlanningPage(TodayPage, {
      workspace: planningWorkspace({
        schedules: [plan('a', seen), plan('b', fromNow(6), { status: 'queued' })],
        deliverySettings: { ...DeliverySettings, publishingEnabled: false },
        publicationOperations: [operation('b', fromNow(6))],
      }),
      routes: stored,
    });

    expect(findButton('Review delivery of Post a')!.disabled).toBe(true);
    expect(text()).toContain('Automatic publishing is off.');
    expect(findButton('Review delivery of Post b')).toBeUndefined();
  });

  it('tells a person who cannot approve why they cannot queue', async () => {
    await openPlanningPage(TodayPage, {
      canApprove: false,
      workspace: planningWorkspace({ schedules: [plan('a', seen)] }),
      routes: stored,
    });

    const queue = findUnavailable('Review delivery')!;
    expect(queue.textContent).toContain('Only people with approval access can queue, cancel or settle a delivery.');
    queue.click();
    await settle();
    expect(dialog()).toBeNull();
  });
});
