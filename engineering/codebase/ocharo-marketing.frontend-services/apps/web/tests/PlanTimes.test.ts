import { afterEach, describe, expect, it } from 'vitest';

import CalendarPage from '../src/presentation/delivery/pages/CalendarPage.vue';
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

afterEach(closePlanningPages);

const seen = '2099-10-01T07:00:00.000Z';
const elsewhere = '2099-10-03T07:00:00.000Z';
const mine = '2099-10-05T10:30:00.000Z';
const typed = '2099-10-05 15:30';
const timeField = () => dialog()!.querySelector<HTMLInputElement>('input[type="text"]')!;

/** Opens the calendar on plan `a` and asks for another time; `answer` stands for the API. */
async function move(answer: Parameters<typeof openPlanningPage>[1]) {
  const opened = await openPlanningPage(CalendarPage, {
    path: '/page?plan=a',
    workspace: planningWorkspace({ schedules: [plan('a', seen)] }),
    ...answer,
  });
  await press('Move');
  await type(timeField(), typed);
  timeField().dispatchEvent(new Event('blur'));
  await settle();
  await press('Move plan');
  return opened;
}

describe('a plan someone else moved meanwhile', () => {
  /** The API as it checks the time a person saw. */
  function serve() {
    let standsAt = elsewhere;
    return {
      'GET /workspace': () => planningWorkspace({ schedules: [plan('a', standsAt)] }),
      'POST /schedules/a/move': (body: Record<string, unknown>) => {
        if (body.expectedScheduledAt !== standsAt)
          return problem(409, 'The plan was moved meanwhile.', { reason: 'schedule_changed', scheduledAt: standsAt });
        standsAt = String(body.scheduledAt);
        return plan('a', standsAt);
      },
    };
  }

  it('is not moved again before the person saw where it stands', async () => {
    // The page read the plan at its first time.
    let isRead = false;
    const api = serve();
    const { sent, desk } = await move({
      routes: {
        ...api,
        'GET /workspace': () => {
          if (isRead) return api['GET /workspace']();
          isRead = true;
          return planningWorkspace({ schedules: [plan('a', seen)] });
        },
      },
    });
    expect(sent[0]!.body).toEqual({ scheduledAt: mine, expectedScheduledAt: seen });
    expect(desk.notice.value).toBeNull();
    expect(dialog()!.textContent).toContain('Someone else moved this plan');
    expect(dialog()!.textContent).toContain('It stands at 3 Oct 2099, 12:00 now.');
    expect(timeField().value).toBe(typed);

    await press('Move plan');
    expect(sent[1]!.body).toEqual({ scheduledAt: mine, expectedScheduledAt: elsewhere });
    expect(desk.notice.value).toBe('Plan moved.');
    expect(dialog()).toBeNull();
  });

  it('stays when it is cancelled at the time the person saw, and shows its new one', async () => {
    const { sent, state, routes, desk } = await openPlanningPage(CalendarPage, {
      path: '/page?plan=a',
      workspace: planningWorkspace({ schedules: [plan('a', seen)] }),
    });
    routes['POST /schedules/a/cancel'] = () => {
      state.workspace = planningWorkspace({ schedules: [plan('a', elsewhere)] });
      return problem(409, 'The plan was moved meanwhile.', { reason: 'schedule_changed', scheduledAt: elsewhere });
    };
    await press('Cancel', document.querySelector('#plan-a')!);
    await press('Cancel plan');
    expect(sent[0]!.body).toEqual({ expectedScheduledAt: seen });
    expect(desk.error.value).toBe('The plan was moved meanwhile.');
    expect(document.querySelector('#plan-a')!.textContent).toContain('3 Oct');
  });
});

describe('a delivery authorized for a time that changed meanwhile', () => {
  /** Opens the review of plan `a`; `reread` answers the desk after the first read. */
  async function review(reread: () => unknown) {
    let isRead = false;
    const opened = await openPlanningPage(CalendarPage, {
      path: '/page?plan=a',
      routes: {
        'GET /drafts/draft': () => ({ ...draft, limitBreaches: [] }),
        'GET /workspace': () => {
          if (isRead) return reread();
          isRead = true;
          return planningWorkspace({ schedules: [plan('a', seen)] });
        },
        'POST /schedules/a/queue': (body) =>
          Date.parse(String(body.expectedScheduledAt)) === Date.parse(elsewhere)
            ? operation('a', elsewhere, { id: body.operationId })
            : problem(409, 'The plan was moved meanwhile.', { reason: 'schedule_changed', scheduledAt: elsewhere }),
      },
    });
    await press('Review delivery');
    return opened;
  }
  const authorize = async () => {
    dialog()!.querySelector<HTMLInputElement>('input[type="checkbox"]')!.click();
    await settle();
    await press('Add to delivery queue');
  };

  it.each([
    ['the desk knows the new time', () => planningWorkspace({ schedules: [plan('a', elsewhere)] })],
    ['the desk cannot be read', () => problem(503)],
  ])('queues nothing and asks again for the new one: %s', async (_, reread) => {
    const { sent, desk } = await review(reread);
    expect(dialog()!.textContent).toContain('1 Oct');
    await authorize();
    expect(sent.map(({ body }) => body.expectedScheduledAt)).toEqual([seen]);
    expect(desk.notice.value).toBeNull();
    expect(dialog()!.textContent).toContain('Someone else moved this plan');
    expect(dialog()!.textContent).toContain('It stands at 3 Oct');
    expect(dialog()!.textContent).not.toContain('1 Oct');
    expect(dialog()!.textContent).not.toContain('The post was not queued');
    expect(findButton('Add to delivery queue')!.disabled).toBe(true);

    await authorize();
    expect(sent.map(({ body }) => body.expectedScheduledAt)).toEqual([seen, elsewhere]);
    expect(sent[1]!.body.operationId).not.toBe(sent[0]!.body.operationId);
    expect(dialog()).toBeNull();
    expect(desk.notice.value).toContain('The reviewed post is queued.');
  });
});

describe('a plan that can no longer move', () => {
  it.each(['plan_cancelled', 'delivery_started'])('closes the question and shows its state (%s)', async (reason) => {
    let isCancelled = false;
    const { desk } = await move({
      routes: {
        'GET /workspace': () =>
          planningWorkspace({ schedules: [plan('a', seen, isCancelled ? { status: 'cancelled' } : {})] }),
        'POST /schedules/a/move': () => {
          isCancelled = true;
          return problem(409, 'The plan was cancelled.', { reason });
        },
      },
    });
    expect(dialog()).toBeNull();
    expect(desk.error.value).toBe('The plan was cancelled.');
    const row = document.querySelector('#plan-a')!;
    expect(row.textContent).toContain('Cancelled');
    expect([...row.querySelectorAll('button')].map((item) => item.textContent!.trim())).not.toContain('Move');
  });
});

describe('a move whose answer was lost', () => {
  it('is told as done when the plan stands at the asked time', async () => {
    let standsAt = seen;
    const { desk } = await move({
      routes: {
        'GET /workspace': () => planningWorkspace({ schedules: [plan('a', standsAt)] }),
        'POST /schedules/a/move': () => {
          standsAt = mine;
          return lost();
        },
      },
    });
    expect(dialog()).toBeNull();
    expect(desk.notice.value).toBe('Plan moved.');
    expect(desk.error.value).toBeNull();
  });

  it('keeps the chosen time to try again otherwise', async () => {
    const { desk } = await move({ routes: { 'POST /schedules/a/move': () => lost() } });
    expect(timeField().value).toBe(typed);
    expect(desk.error.value).toContain('No answer came back');
  });
});

describe('a plan the desk does not list', () => {
  const edge = fromNow(-24);
  const old = plan('old', '2026-03-04T07:00:00.000Z', { draftId: 'unlisted', status: 'published' });
  const cut = { coverage: { schedulesAfter: edge } };

  it('opens from its link with its week', async () => {
    await openPlanningPage(CalendarPage, {
      path: '/page?plan=old',
      workspace: planningWorkspace({ schedules: [plan('a', fromNow(5))], ...cut }),
      routes: {
        'GET /schedules/old': () => old,
        'GET /schedules': (_, query) => ({
          items: Date.parse(query.get('from')!) < Date.parse(String(old.scheduledAt)) ? [old] : [],
          pageNumber: 1,
          pageSize: 100,
          totalCount: 1,
        }),
        'GET /drafts/unlisted': () => problem(404),
      },
    });
    expect(document.querySelector('#plan-old')).not.toBeNull();
    expect(text()).toContain('2 Mar — 8 Mar');
  });

  it.each([
    [404, 'Plan not found'],
    [503, 'The linked plan could not be read'],
  ])('says so when its link leads nowhere (%i)', async (status, message) => {
    const { routes } = await openPlanningPage(CalendarPage, {
      path: '/page?plan=old',
      workspace: planningWorkspace({ schedules: [plan('a', fromNow(5))], ...cut }),
      routes: { 'GET /schedules/old': () => problem(status), 'GET /schedules': () => problem(503) },
    });
    expect(text()).toContain(message);
    if (status === 404) return;
    routes['GET /schedules/old'] = () => old;
    routes['GET /schedules'] = () => ({ items: [old], pageNumber: 1, pageSize: 100, totalCount: 1 });
    await press('Retry');
    expect(document.querySelector('#plan-old')).not.toBeNull();
  });
});
