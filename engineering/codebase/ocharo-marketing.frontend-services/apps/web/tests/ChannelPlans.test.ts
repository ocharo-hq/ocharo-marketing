import { afterEach, describe, expect, it } from 'vitest';

import ChannelsPage from '../src/presentation/channels/ChannelsPage.vue';
import { overview } from './helpers/Overview';
import { closePlanningPages, openPlanningPage, press, problem, text, type } from './helpers/PlanningDesk';

type Json = Record<string, unknown>;

afterEach(closePlanningPages);

const stored = {
  channel: 'telegram',
  revision: 2,
  active: true,
  audience: 'Stored audience',
  purpose: 'Stored purpose',
  formats: '',
  pillars: '',
  owner: 'Aziza',
  profileUrl: '',
  weeklyTarget: 3,
  reviewEveryDays: 7,
};
const channel = (strategy: Json) => ({
  strategy,
  weeklySlots: 0,
  upcomingPlans: 0,
  confirmedReceiptsThisWeek: 0,
  manualPostsThisWeek: 0,
  duePlans: 0,
  warnings: [],
});
const purpose = () => document.querySelector<HTMLTextAreaElement>('form textarea')!;

/** Opens the page on one channel whose stored plan a test can replace. */
async function open() {
  let current: Json = stored;
  const page = await openPlanningPage(ChannelsPage, {
    routes: {
      'GET /operations': () => overview({ channels: [channel(current)] }),
      'PUT /operations/channels/telegram': (body) => {
        if (body.revision !== current.revision) return problem(409, 'This channel changed.');
        current = { ...body, revision: Number(body.revision) + 1 };
        return current;
      },
    },
  });
  return { ...page, replace: (next: Json) => (current = next) };
}

describe('channel plans', () => {
  it('says a failed read failed, and reads again', async () => {
    let isUp = false;
    await openPlanningPage(ChannelsPage, {
      routes: { 'GET /operations': () => (isUp ? overview({ channels: [channel(stored)] }) : problem(503)) },
    });
    expect(text()).toContain('Channel plans are unavailable right now.');
    isUp = true;
    await press('Retry');
    expect(text()).toContain('Stored purpose');
  });

  it('keeps mine on the fresh revision after someone else saved the plan', async () => {
    const { sent, replace, desk } = await open();
    await press('Edit plan');
    await type(purpose(), 'My purpose');
    replace({ ...stored, audience: 'Their audience', revision: 5 });
    await press('Save plan');
    expect(text()).toContain('Someone else saved this channel’s plan');
    expect(text()).toContain('Changed there: audience.');
    expect(desk.error.value).toBeNull();
    expect(purpose().value).toBe('My purpose');
    await press('Keep mine');
    expect(sent.at(-1)!.body).toMatchObject({ purpose: 'My purpose', audience: 'Their audience', revision: 5 });
    expect(text()).not.toContain('Someone else saved');
    expect(text()).not.toContain('Unsaved changes');
  });

  it('takes theirs when the operator chooses it', async () => {
    const { sent, replace } = await open();
    await press('Edit plan');
    await type(purpose(), 'My purpose');
    replace({ ...stored, purpose: 'Their purpose', revision: 5 });
    await press('Save plan');
    await press('Take theirs');
    expect(purpose().value).toBe('Their purpose');
    expect(sent).toHaveLength(1);
  });
});
