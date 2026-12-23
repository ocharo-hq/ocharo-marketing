import { afterEach, describe, expect, it } from 'vitest';

import AutomationPage from '../src/presentation/automation/AutomationPage.vue';
import ChannelsPage from '../src/presentation/channels/ChannelsPage.vue';
import { overview } from './helpers/Overview';
import {
  closePlanningPages,
  findButton,
  lost,
  openPlanningPage,
  press,
  problem,
  settle,
  text,
  type,
} from './helpers/PlanningDesk';
import { closePosts, field, later, listed, openPosts, post, postsWorkspace } from './helpers/PostsDesk';

type Json = Record<string, unknown>;

afterEach(() => {
  closePosts();
  closePlanningPages();
});

/** Opens the stored post `one`; `state.current` is what the API holds, and `state.isLost` loses a save's answer. */
async function openStored(first?: () => unknown) {
  const state = { current: post('one'), isLost: false };
  const opened = await openPosts('/posts/one', {
    workspace: postsWorkspace({ drafts: [listed(state.current)] }),
    routes: {
      'GET /drafts/one': first ?? (() => state.current),
      'PUT /drafts/one': ({ expectedRevision, ...body }) => {
        if (expectedRevision !== state.current.revision) return problem(409, 'The draft changed.');
        state.current = post('one', { ...body, revision: Number(expectedRevision) + 1 });
        return state.isLost ? lost() : state.current;
      },
      'POST /drafts/one/approve': () => {
        state.current = { ...state.current, approvedRevision: state.current.revision, status: 'approved' };
        return state.current;
      },
    },
  });
  return { ...opened, stored: state };
}

describe('a read of a post that answers late', () => {
  it('does not undo the save that ended before it', async () => {
    const { pending, resolve } = later<Json>();
    const { routes, stored, sent } = await openStored(() => pending);
    routes['GET /drafts/one'] = () => stored.current;
    await type(field('Post caption'), 'My caption');
    await press('Save');
    resolve(post('one'));
    await settle();
    expect(sent('GET /drafts/one').length).toBeGreaterThan(0);
    expect(field('Post caption').value).toBe('My caption');
    expect(text()).not.toContain('Someone else saved this post');
    expect(text()).not.toContain('Unsaved');
  });

  it('does not take the review back', async () => {
    const { pending, resolve } = later<Json>();
    const { routes, stored } = await openStored(() => pending);
    routes['GET /drafts/one'] = () => stored.current;
    await press('Mark as reviewed');
    resolve(post('one'));
    await settle();
    expect(findButton('Mark as reviewed')).toBeUndefined();
  });
});

describe('a save of a stored post whose answer was lost', () => {
  it('is taken over by the next one, with what was typed since', async () => {
    const { stored, sent } = await openStored();
    await type(field('Post caption'), 'My caption');
    stored.isLost = true;
    await press('Save');
    expect(text()).toContain('Unsaved');
    stored.isLost = false;
    await type(field('Post caption'), 'My caption, and more');
    await press('Save');
    expect(text()).not.toContain('Someone else saved this post');
    expect(text()).not.toContain('Unsaved');
    expect(stored.current).toMatchObject({ caption: 'My caption, and more', revision: 3 });
    expect(sent('PUT /drafts/one').at(-1)!.body).toMatchObject({ expectedRevision: 2 });
  });

  it('still asks when somebody else saved after it', async () => {
    const { stored } = await openStored();
    await type(field('Post caption'), 'My caption');
    stored.isLost = true;
    await press('Save');
    stored.isLost = false;
    stored.current = post('one', { caption: 'Their caption', revision: 3 });
    await type(field('Post caption'), 'My caption, and more');
    await press('Save');
    expect(text()).toContain('Someone else saved this post');
    expect(stored.current).toMatchObject({ caption: 'Their caption', revision: 3 });
    expect(field('Post caption').value).toBe('My caption, and more');
  });
});

const settings = {
  slots: [{ id: 'tg', channel: 'telegram', days: [1, 3], time: '19:00', enabled: true }],
  draftNewCatalogueProducts: false,
  defaultPresetId: 't02-bone',
  defaultChannels: ['telegram'],
  defaultLocale: 'uz',
  captionTemplates: { uz: 'UZ {name}' },
  autoSyncHours: 0,
  autoFillDays: 0,
  revision: 4,
};

/** Opens the automation page against settings that give a new slot its id, as the API does. */
async function openAutomation() {
  const state = { current: settings as Json, isLost: false };
  const opened = await openPlanningPage(AutomationPage, {
    routes: {
      'GET /automation': () => state.current,
      'GET /automation/status': () => ({ lastFillPlanned: 0 }),
      'GET /blog/stories': () => [],
      'PUT /automation': (body) => {
        if (body.revision !== state.current.revision) return problem(409, 'The settings changed.');
        const slots = (body.slots as Json[]).map((slot, index) => ({ ...slot, id: slot.id || `slot-${index}` }));
        state.current = { ...body, slots, revision: Number(body.revision) + 1 };
        return state.isLost ? lost() : state.current;
      },
    },
  });
  return { ...opened, stored: state };
}

const times = () => [...document.querySelectorAll<HTMLInputElement>('input[type="time"]')];

describe('automation settings whose answer was lost', () => {
  it('hold the new slot once after the next save', async () => {
    const { stored } = await openAutomation();
    await press('Add a slot');
    await type(times()[1]!, '08:30');
    stored.isLost = true;
    await press('Save changes');
    stored.isLost = false;
    await type(times()[0]!, '20:00');
    await press('Save changes');
    expect(text()).not.toContain('Someone else saved these settings');
    expect((stored.current.slots as Json[]).map((slot) => slot.time)).toEqual(['20:00', '08:30']);
    expect(times().map((item) => item.value)).toEqual(['20:00', '08:30']);
  });
});

const strategy = {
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
const channels = (current: Json) =>
  overview({
    channels: [
      {
        strategy: current,
        weeklySlots: 0,
        upcomingPlans: 0,
        confirmedReceiptsThisWeek: 0,
        manualPostsThisWeek: 0,
        duePlans: 0,
        warnings: [],
      },
    ],
  });

/** Opens the channel plans against one stored plan. */
async function openChannels() {
  const state = { current: strategy as Json, isLost: false };
  const opened = await openPlanningPage(ChannelsPage, {
    routes: {
      'GET /operations': () => channels(state.current),
      'PUT /operations/channels/telegram': (body) => {
        if (body.revision !== state.current.revision) return problem(409, 'This channel changed.');
        state.current = { ...body, revision: Number(body.revision) + 1 };
        return state.isLost ? lost() : state.current;
      },
    },
  });
  return { ...opened, stored: state };
}

const purpose = () => document.querySelector<HTMLTextAreaElement>('form textarea')!;

describe('a channel plan', () => {
  it('takes over its own save whose answer was lost', async () => {
    const { stored } = await openChannels();
    await press('Edit plan');
    await type(purpose(), 'My purpose');
    stored.isLost = true;
    await press('Save plan');
    stored.isLost = false;
    await type(purpose(), 'My purpose, and more');
    await press('Save plan');
    expect(text()).not.toContain('Someone else saved');
    expect(stored.current).toMatchObject({ purpose: 'My purpose, and more', revision: 4 });
  });

  it('is not put back by a read that answers after a newer one', async () => {
    const { routes } = await openChannels();
    const { pending, resolve } = later<Json>();
    const answer = routes['GET /operations']!;
    await press('Edit plan');
    await type(purpose(), 'First purpose');
    routes['GET /operations'] = () => pending;
    await press('Save plan');
    routes['GET /operations'] = answer;
    await type(purpose(), 'Second purpose');
    await press('Save plan');
    resolve(channels({ ...strategy, purpose: 'First purpose', revision: 3 }));
    await settle();
    const shown = [...document.querySelectorAll('article, section, li, td, p, dd')].map((item) => item.textContent);
    expect(shown.some((item) => item?.includes('Second purpose'))).toBe(true);
    expect(shown.some((item) => item?.includes('First purpose'))).toBe(false);
  });
});
