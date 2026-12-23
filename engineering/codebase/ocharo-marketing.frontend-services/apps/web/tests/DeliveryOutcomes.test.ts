import { afterEach, describe, expect, it, vi } from 'vitest';

import CalendarPage from '../src/presentation/delivery/pages/CalendarPage.vue';
import {
  closePlanningPages,
  dialog,
  DeliverySettings,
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
  type,
} from './helpers/PlanningDesk';

type Overrides = Record<string, unknown>;

afterEach(() => {
  closePlanningPages();
  vi.useRealTimers();
});

/** Opens the calendar on one plan with its delivery shown. */
function openPlan(
  scheduledAt: string,
  delivery: Overrides | null,
  options: {
    plan?: Overrides;
    routes?: NonNullable<Parameters<typeof openPlanningPage>[1]>['routes'];
    workspace?: Overrides;
    canApprove?: boolean;
  } = {},
) {
  return openPlanningPage(CalendarPage, {
    path: '/page?plan=a',
    canApprove: options.canApprove,
    workspace: planningWorkspace({
      schedules: [plan('a', scheduledAt, options.plan)],
      publicationOperations: delivery ? [operation('a', scheduledAt, delivery)] : [],
      ...options.workspace,
    }),
    routes: { 'GET /drafts/draft': () => ({ ...draft, limitBreaches: [] }), ...options.routes },
  });
}

const unknown = {
  status: 'unknown',
  phase: 'unknown',
  message: 'The final outcome is uncertain. Check the channel, then confirm whether the post went out.',
  dispatchStartedAt: '2026-09-01T00:00:00Z',
  canConfirm: true,
};
const notSent = {
  status: 'held',
  phase: 'confirmed_not_sent',
  message: 'An operator confirmed the post never went out. Queue it again when ready.',
  canQueueAgain: true,
  canCancel: true,
  receipt: {
    provider: 'telegram',
    stage: 'not_sent',
    externalId: '-100123',
    confirmation: { outcome: 'not-sent', confirmedBy: 'operator-1', confirmedAt: '2026-10-01T08:00:00Z' },
  },
};

const acknowledge = async () => {
  dialog()!.querySelector<HTMLInputElement>('input[type="checkbox"]')!.click();
  await settle();
};

describe('settling a delivery nobody can prove', () => {
  it('asks first, names the consequence of "not sent" and sends it once', async () => {
    const answer = vi.fn(() => operation('a', fromNow(-1), notSent));
    const { sent, desk } = await openPlan(
      fromNow(-1),
      { ...unknown, id: 'op-1' },
      { plan: { status: 'unknown' }, routes: { 'POST /schedules/a/reconcile/confirm': answer } },
    );
    await press('It is not there');
    expect(dialog()!.textContent).toContain('queueing it again publishes it twice');
    expect(sent).toEqual([]);
    await press('Confirm it was not sent');
    expect(sent).toEqual([
      { route: 'POST /schedules/a/reconcile/confirm', body: { operationId: 'op-1', outcome: 'not-sent' } },
    ]);
    expect(desk.notice.value).toContain('Nothing is sent until you queue it again');
  });

  it('needs the post of a sent delivery, shows why the API refused it and keeps what was typed', async () => {
    const reason = 'Give the address or id of the post in the verified channel.';
    const { sent } = await openPlan(fromNow(-1), unknown, {
      plan: { status: 'unknown' },
      routes: { 'POST /schedules/a/reconcile/confirm': () => problem(400, reason) },
    });
    await press('It is on the channel');
    await press('Confirm it was sent');
    expect(sent).toEqual([]);
    expect(dialog()!.textContent).toContain('Enter the address or id of the post.');
    await type(dialog()!.querySelector('input'), 'https://example.com/71');
    await press('Confirm it was sent');
    expect(sent[0]?.body).toEqual({ operationId: 'operation-a', outcome: 'sent', post: 'https://example.com/71' });
    expect(dialog()!.textContent).toContain(reason);
    expect(dialog()!.querySelector('input')!.value).toBe('https://example.com/71');
  });

  it('shows the delivery as it stands after someone else settled it', async () => {
    const reason = 'This delivery is already settled or was queued again. Reload the plan.';
    const { state } = await openPlan(fromNow(-1), unknown, {
      plan: { status: 'unknown' },
      routes: { 'POST /schedules/a/reconcile/confirm': () => problem(409, reason) },
    });
    await press('It is not there');
    state.workspace = {
      ...state.workspace,
      publicationOperations: [
        operation('a', fromNow(-1), {
          status: 'published',
          phase: 'confirmed_sent',
          receipt: {
            provider: 'telegram',
            stage: 'published',
            externalId: '71',
            confirmation: {
              outcome: 'sent',
              confirmedBy: 'operator-2',
              confirmedAt: '2026-10-01T08:00:00Z',
              postUrl: 'https://t.me/ocharo/71',
            },
          },
        }),
      ],
    };
    await press('Confirm it was not sent');
    expect(text()).toContain('Confirmed sent');
    expect(document.querySelector('a[href="https://t.me/ocharo/71"]')).not.toBeNull();
  });
});

describe('queueing a post again', () => {
  it('sends a post confirmed unsent within the allowed lateness, and says it goes out right away', async () => {
    const due = fromNow(-2);
    const { sent } = await openPlan(due, notSent, {
      routes: { 'POST /schedules/a/queue': () => operation('a', due, { id: 'op-2' }) },
    });
    await press('Review and queue again');
    expect(dialog()!.textContent).toContain('goes out as soon as you queue it');
    expect(findButton('Queue and send now')!.disabled).toBe(true);
    await acknowledge();
    await press('Queue and send now');
    expect(sent).toHaveLength(1);
    expect(sent[0]!.route).toBe('POST /schedules/a/queue');
    expect(sent[0]!.body.operationId).not.toBe('operation-a');
  });

  it.each([
    ['held, its time ahead', fromNow(5), { ...notSent, phase: 'held', receipt: undefined }, true],
    ['held, its time past', fromNow(-1), { ...notSent, phase: 'held', receipt: undefined }, false],
    ['confirmed unsent, over 6 hours late', fromNow(-7), notSent, false],
    ['failed', fromNow(5), { status: 'failed', phase: 'failed', message: 'Refused.' }, undefined],
  ])('follows the API for a plan %s', async (_, due, delivery, isOpen) => {
    await openPlan(due, delivery);
    const action = findButton('Review and queue again');
    expect(action && !action.disabled).toBe(isOpen);
  });
});

describe('how late a post may still go out', () => {
  it.each([
    [150, '150 minutes'],
    [60, '1 hour'],
  ])('follows the %i minutes the server allows', async (maximumLatenessMinutes, limit) => {
    const workspace = { deliverySettings: { ...DeliverySettings, maximumLatenessMinutes } };
    const hours = maximumLatenessMinutes / 60;
    await openPlan(fromNow(0.1 - hours), notSent, { workspace });
    expect(findButton('Review and queue again')!.disabled).toBe(false);
    closePlanningPages();
    await openPlan(fromNow(-0.1 - hours), notSent, { workspace });
    expect(findButton('Review and queue again')!.disabled).toBe(true);
    expect(text()).toContain(`The plan is more than ${limit} late.`);
  });
});

describe('a person without approval access', () => {
  it('reads why a delivery cannot be settled, and settles nothing', async () => {
    const { sent } = await openPlan(fromNow(-1), unknown, { plan: { status: 'unknown' }, canApprove: false });
    expect(text()).toContain('Only people with approval access can queue, cancel or settle a delivery.');
    findUnavailable('It is not there')!.click();
    await settle();
    expect(dialog()).toBeNull();
    expect(sent).toEqual([]);
  });
});

describe('reviewing a delivery', () => {
  it('leaves the length of a text to the API', async () => {
    const long = { ...draft, caption: 'x'.repeat(1500), mediaIds: ['front'] };
    await openPlan(fromNow(5), null, {
      workspace: { drafts: [long] },
      routes: { 'GET /drafts/draft': () => ({ ...long, limitBreaches: [] }) },
    });
    await press('Review delivery');
    await acknowledge();
    expect(findButton('Add to delivery queue')!.disabled).toBe(false);
  });

  it('shows the limits the API says the post breaks, and queues nothing', async () => {
    const breach = { channel: 'telegram', limit: 'text-length', maximum: 1024, actual: 1500 };
    const { sent } = await openPlan(fromNow(5), null, {
      routes: {
        'GET /drafts/draft': () => ({
          ...draft,
          limitBreaches: [
            { ...breach, message: 'Telegram takes 1024 characters beside an image; this text counts 1500.' },
            { ...breach, channel: 'x', message: 'X takes 280 characters; this text counts 1500.' },
          ],
        }),
      },
    });
    await press('Review delivery');
    expect(dialog()!.textContent).toContain('Telegram takes 1024 characters');
    expect(dialog()!.textContent).not.toContain('X takes 280');
    await acknowledge();
    expect(findButton('Add to delivery queue')!.disabled).toBe(true);
    expect(sent).toEqual([]);
  });

  it('queues nothing while the limits are unread, and reads them again on request', async () => {
    let isUp = false;
    await openPlan(fromNow(5), null, {
      routes: { 'GET /drafts/draft': () => (isUp ? { ...draft, limitBreaches: [] } : problem(503)) },
    });
    await press('Review delivery');
    expect(dialog()!.textContent).toContain('The channel limits could not be checked');
    expect(dialog()!.querySelector<HTMLInputElement>('input[type="checkbox"]')!.disabled).toBe(true);
    isUp = true;
    await press('Retry');
    await acknowledge();
    expect(findButton('Add to delivery queue')!.disabled).toBe(false);
  });

  it('shows why the API refused to queue the post', async () => {
    const reason = 'The verified connection changed before queue authorization.';
    await openPlan(fromNow(5), null, { routes: { 'POST /schedules/a/queue': () => problem(409, reason) } });
    await press('Review delivery');
    await acknowledge();
    await press('Add to delivery queue');
    expect(dialog()!.textContent).toContain(reason);
  });
});

describe('what happened to a plan', () => {
  it.each([
    [{ status: 'queued', phase: 'retry_scheduled', nextAttemptAt: '2026-10-01T09:05:00Z' }, 'Retrying', '14:05'],
    [{ status: 'failed', phase: 'failed' }, 'Failed', 'Telegram did not answer.'],
    [{ status: 'held', phase: 'authorization_revoked', canQueueAgain: true }, 'Held', 'Telegram did not answer.'],
  ])('names the state and the reason of %o', async (delivery, label, detail) => {
    await openPlan(fromNow(2), { ...delivery, message: 'Telegram did not answer.' });
    expect(text()).toContain(label);
    expect(text()).toContain(detail);
    expect(text()).toContain('Telegram did not answer.');
    expect(text()).not.toContain('Needs attention');
  });

  it('lists the earlier deliveries of a plan queued again', async () => {
    const prior = { ...notSent, operationId: 'op-1', authorizedAt: fromNow(-3), updatedAt: fromNow(-2) };
    await openPlan(fromNow(2), { priorAttempts: [prior] });
    expect(text()).toContain('Earlier attempts (1)');
    expect(text()).toContain('An operator confirmed the post never went out.');
  });

  it('asks before it cancels a queued delivery', async () => {
    const { sent } = await openPlan(fromNow(2), { canCancel: true }, { plan: { status: 'queued' } });
    await press('Cancel queue item');
    expect(sent).toEqual([]);
    expect(dialog()!.textContent).toContain('does not go out');
    await press('Go back');
    expect(sent).toEqual([]);
    await vi.waitFor(() => expect(dialog()).toBeNull());
    await press('Cancel queue item');
    await press('Cancel delivery');
    expect(sent.map((call) => call.route)).toEqual(['POST /schedules/a/cancel']);
  });
});
