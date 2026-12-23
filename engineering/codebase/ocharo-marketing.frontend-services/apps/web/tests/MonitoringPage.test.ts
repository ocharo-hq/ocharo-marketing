import { afterEach, describe, expect, it } from 'vitest';

import MonitoringPage from '../src/presentation/delivery/pages/MonitoringPage.vue';
import { overview } from './helpers/Overview';
import {
  closePlanningPages,
  fromNow,
  openPlanningPage,
  operation,
  plan,
  planningWorkspace,
  press,
  text,
} from './helpers/PlanningDesk';

afterEach(closePlanningPages);

const due = fromNow(-1);
const unknown = { status: 'unknown', phase: 'unknown', message: 'The outcome is uncertain.', canConfirm: true };

describe('monitoring', () => {
  it('shows every reason the API sends', async () => {
    await openPlanningPage(MonitoringPage, {
      routes: {
        'GET /operations': () =>
          overview({
            workers: [{ worker: 'publication', status: 'failed', lastError: 'The queue stopped.', pollSeconds: 5 }],
            automation: { lastFillPlanned: 0, lastError: 'The catalogue did not answer.', lastErrorAt: due },
            attentionDeliveries: [operation('gone', due, { status: 'failed', phase: 'failed', message: 'Bad photo.' })],
          }),
      },
    });
    expect(text()).toContain('The queue stopped.');
    expect(text()).toContain('The catalogue did not answer.');
    expect(text()).toContain('Bad photo.');
    expect(text()).toContain('Signal: Not observed');
    expect(text()).not.toContain('Needs attention');
  });

  it('settles an unknown delivery and shows its new state at once', async () => {
    const settled = operation('a', due, { status: 'held', phase: 'confirmed_not_sent', canQueueAgain: true });
    const { state } = await openPlanningPage(MonitoringPage, {
      workspace: planningWorkspace({
        schedules: [plan('a', due, { status: 'unknown' })],
        publicationOperations: [operation('a', due, unknown)],
      }),
      routes: {
        'GET /operations': () => overview({ unknown: 1, attentionDeliveries: [operation('a', due, unknown)] }),
        'POST /schedules/a/reconcile/confirm': () => {
          state.workspace = planningWorkspace({ schedules: [plan('a', due)], publicationOperations: [settled] });
          return settled;
        },
      },
    });
    expect(text()).toContain('Did the post go out?');
    await press('It is not there');
    await press('Confirm it was not sent');
    expect(text()).toContain('Confirmed not sent');
    expect(text()).not.toContain('Did the post go out?');
  });

  it('opens the week of an overdue plan in the calendar', async () => {
    const { router } = await openPlanningPage(MonitoringPage, {
      routes: { 'GET /operations': () => overview({ attentionPlans: [plan('old', '2026-06-01T07:00:00Z')] }) },
    });
    await press('View plan');
    expect(router.currentRoute.value.fullPath).toBe('/calendar?plan=old');
  });
});
