import { afterEach, describe, expect, it } from 'vitest';

import { DeliveryExtensions, type ScheduleModel, type WorkspaceModel } from '../src/domain/marketing';
import TodayPage from '../src/presentation/common/pages/TodayPage.vue';
import CalendarPage from '../src/presentation/delivery/pages/CalendarPage.vue';
import {
  closePlanningPages,
  DeliverySettings,
  dialog,
  draft,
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
} from './helpers/PlanningDesk';

afterEach(closePlanningPages);

const due = fromNow(5);
const stored = { 'GET /drafts/draft': () => ({ ...draft, limitBreaches: [] }) };
const unheard = 'No answer came back to the last act on this delivery, so it may be done already.';
/** The text of Today's list of coming plans. */
const coming = () =>
  [...document.querySelectorAll('section')]
    .find((item) => item.querySelector('h2')?.textContent?.trim() === 'Upcoming plan')!
    .textContent!.replace(/\s+/g, ' ');
const authorize = async () => {
  dialog()!.querySelector<HTMLInputElement>('input[type="checkbox"]')!.click();
  await settle();
  await press('Add to delivery queue');
};

describe('what Today says about a delivery', () => {
  const reason = 'The connected account changed. Verify it and queue again.';

  it.each([
    [
      { status: 'held', phase: 'authorization_revoked', canQueueAgain: true },
      'planned',
      'Held',
      'Nothing was sent and nothing will be until the post is queued again.',
    ],
    [{ status: 'queued', phase: 'retry_scheduled' }, 'queued', 'Retrying', 'The next attempt runs by itself.'],
  ])('names the state and why, in the words of the calendar: %o', async (delivery, status, label, words) => {
    await openPlanningPage(TodayPage, {
      workspace: planningWorkspace({
        schedules: [plan('a', due, { status })],
        publicationOperations: [operation('a', due, { ...delivery, message: reason })],
      }),
    });

    expect(coming()).toContain(label);
    expect(coming()).toContain(words);
    expect(coming()).toContain(`Reason: ${reason}`);
    expect(coming()).not.toContain('Planned Move');
  });

  it('adds nothing to a plan that waits for its time', async () => {
    await openPlanningPage(TodayPage, {
      workspace: planningWorkspace({
        schedules: [plan('a', due), plan('b', fromNow(6), { status: 'queued' })],
        publicationOperations: [operation('b', fromNow(6))],
      }),
      routes: stored,
    });

    expect(coming()).toContain('Planned');
    expect(coming()).toContain('Queued');
    expect(coming()).not.toContain('Nobody has authorized this delivery');
    expect(coming()).not.toContain('The delivery is authorized.');
  });

  it('says the post may be queued already after a lost answer, until the desk is read again', async () => {
    const { desk } = await openPlanningPage(TodayPage, {
      workspace: planningWorkspace({ schedules: [plan('a', due)] }),
      routes: { ...stored, 'POST /schedules/a/queue': () => lost() },
    });
    await press('Review delivery of Post a');
    await authorize();
    await press('Not now');

    expect(coming()).toContain(unheard);
    expect(coming()).toContain('Check the status before you act or post by hand.');
    await desk.refresh();
    await settle();
    expect(coming()).not.toContain(unheard);
  });
});

describe('a queue the API refuses with a conflict', () => {
  const reason = 'The plan was cancelled.';

  it.each([
    ['Today', TodayPage, 'Review delivery of Post a'],
    ['the calendar', CalendarPage, 'Review delivery'],
  ])('is told in the dialog only, and the desk is read again: %s', async (_, page, review) => {
    const { desk, state, routes } = await openPlanningPage(page, {
      path: '/page?plan=a',
      workspace: planningWorkspace({ schedules: [plan('a', due)] }),
      routes: stored,
    });
    routes['POST /schedules/a/queue'] = () => {
      state.workspace = planningWorkspace({ schedules: [plan('a', due, { status: 'cancelled' })] });
      return problem(409, reason, { reason: 'plan_cancelled' });
    };
    await press(review);
    await authorize();

    expect(dialog()!.textContent).toContain('The post was not queued');
    expect(dialog()!.textContent).toContain(reason);
    expect(desk.error.value).toBeNull();
    expect(desk.workspace.value!.schedules[0]!.status).toBe('cancelled');
  });

  it('keeps the calendar dialog open when the plan moved to another week, and says so there', async () => {
    const seen = '2099-10-01T07:00:00.000Z';
    const later = '2099-10-15T07:00:00.000Z';
    let at = seen;
    const { desk, sent } = await openPlanningPage(CalendarPage, {
      path: '/page?plan=a',
      routes: {
        ...stored,
        'GET /workspace': () => planningWorkspace({ schedules: [plan('a', at)] }),
        'POST /schedules/a/queue': (body) => {
          if (body.expectedScheduledAt === later) return operation('a', later, { id: body.operationId });
          at = later;
          return problem(409, 'The plan was moved meanwhile.', { reason: 'schedule_changed', scheduledAt: later });
        },
      },
    });
    await press('Review delivery');
    await authorize();

    expect(dialog()?.textContent).toContain('Someone else moved this plan');
    expect(dialog()!.textContent).toContain('It stands at 15 Oct, 12:00 now.');
    expect(desk.error.value).toBeNull();
    await authorize();
    expect(sent.map(({ body }) => body.expectedScheduledAt)).toEqual([seen, later]);
    expect(dialog()).toBeNull();
    expect(text()).toContain('No plans in this week');
  });

  it('is still told when the review was closed before the answer', async () => {
    let answer: (response: Response) => void = () => {};
    const { desk } = await openPlanningPage(TodayPage, {
      workspace: planningWorkspace({ schedules: [plan('a', due)] }),
      routes: { ...stored, 'POST /schedules/a/queue': () => new Promise<Response>((resolve) => (answer = resolve)) },
    });
    await press('Review delivery of Post a');
    await authorize();

    closePlanningPages();
    answer(problem(409, reason));
    await settle();

    expect(desk.error.value).toBe(reason);
  });
});

describe('what stops a delivery', () => {
  it('is the switched-off publishing alone, whatever else is missing', () => {
    const workspace = planningWorkspace({
      connections: [],
      deliverySettings: { ...DeliverySettings, publishingEnabled: false },
    }) as unknown as WorkspaceModel;
    const planned = plan('a', due, { channel: 'instagram' }) as unknown as ScheduleModel;

    expect(DeliveryExtensions.blockers(workspace, planned, workspace.drafts[0])).toEqual([
      'Automatic publishing is off. The plan stays for manual posting.',
    ]);
  });
});
