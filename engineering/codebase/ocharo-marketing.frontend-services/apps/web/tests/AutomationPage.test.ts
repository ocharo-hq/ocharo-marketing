import { afterEach, describe, expect, it } from 'vitest';

import AutomationPage from '../src/presentation/automation/AutomationPage.vue';
import {
  closePlanningPages,
  dialog,
  findButton,
  openPlanningPage,
  press,
  problem,
  settle,
  text,
  type,
} from './helpers/PlanningDesk';

type Json = Record<string, unknown>;

afterEach(closePlanningPages);

const stored = {
  slots: [{ id: 'tg', channel: 'telegram', days: [1, 3], time: '19:00', enabled: true }],
  draftNewCatalogueProducts: false,
  defaultPresetId: 't02-bone',
  defaultChannels: ['telegram'],
  defaultLocale: 'uz',
  captionTemplates: { uz: 'UZ {name}', ru: 'RU {name}' },
  autoSyncHours: 0,
  autoFillDays: 0,
  revision: 4,
};
const status = { lastFillPlanned: 0 };
const story = { title: 'Ikat', link: 'https://blog.example.test/ikat/', excerpt: 'A story' };

/** Opens the page on settings that a good save moves one revision on. */
function open(routes: NonNullable<Parameters<typeof openPlanningPage>[1]>['routes'] = {}) {
  return openPlanningPage(AutomationPage, {
    routes: {
      'GET /automation': () => stored,
      'GET /automation/status': () => status,
      'GET /blog/stories': () => [story],
      'PUT /automation': (body: Json) => ({ ...body, revision: Number(body.revision) + 1 }),
      ...routes,
    },
  });
}

const time = () => document.querySelector<HTMLInputElement>('input[type="time"]');
const caption = () => document.querySelector<HTMLTextAreaElement>('[aria-labelledby="bulk-heading"] textarea')!;
const template = () => document.querySelector<HTMLTextAreaElement>('[aria-labelledby="templates-heading"] textarea')!;
const newDraftBox = () =>
  document.querySelector<HTMLInputElement>('[aria-labelledby="catalogue-heading"] input[type="checkbox"]')!;

/** Picks a language in the picker of one section. */
async function pickLanguage(section: string, label: string) {
  const trigger = document.querySelector<HTMLElement>(`[aria-labelledby="${section}"] [role="combobox"]`)!;
  trigger.click();
  await settle();
  const option = [...document.querySelectorAll<HTMLElement>('[role="option"]')].find(
    (item) => item.textContent?.trim() === label,
  );
  if (!option) throw new Error(`No option ${label}`);
  option.click();
  await settle();
}

describe('automation settings', () => {
  it('sends nothing when the new-product box is ticked beside a half-edited slot', async () => {
    const { sent } = await open();
    await type(time(), '07:15');
    newDraftBox().click();
    await settle();
    expect(sent).toEqual([]);
    await press('Save changes');
    expect(sent).toHaveLength(1);
    expect(sent[0]!.body).toMatchObject({ draftNewCatalogueProducts: true, revision: 4, slots: [{ time: '07:15' }] });
    expect(findButton('Save changes')).toBeUndefined();
  });

  it('asks before unsaved slots or a typed caption are lost', async () => {
    const { router } = await open();
    await type(time(), '07:15');
    await router.push('/elsewhere');
    await settle();
    expect(router.currentRoute.value.path).toBe('/page');
    expect(dialog()!.textContent).toContain('Unsaved changes');
    await press('Continue editing');
    await press('Discard changes');
    await type(caption(), 'Only for this batch');
    await router.push('/elsewhere');
    await settle();
    expect(router.currentRoute.value.path).toBe('/page');
  });

  it('keeps the edits and says they are unsaved after a failed save', async () => {
    const { desk } = await open({ 'PUT /automation': () => problem(503) });
    await type(time(), '07:15');
    await press('Save changes');
    expect(time()!.value).toBe('07:15');
    expect(text()).toContain('Unsaved changes in the settings');
    expect(desk.notice.value).toBeNull();
  });

  it('keeps mine on the fresh revision, with what the other save changed elsewhere', async () => {
    const theirs = { ...stored, autoFillDays: 21, revision: 9 };
    let current: Json = stored;
    const { sent, desk } = await open({
      'GET /automation': () => current,
      'PUT /automation': (body) =>
        body.revision === current.revision ? { ...body, revision: 10 } : problem(409, 'The settings changed.'),
    });
    await type(time(), '07:15');
    current = theirs;
    await press('Save changes');
    expect(text()).toContain('Someone else saved these settings');
    expect(text()).toContain('Changed there: days to schedule ahead.');
    expect(desk.error.value).toBeNull();
    expect(time()!.value).toBe('07:15');
    await press('Keep mine');
    expect(sent.at(-1)!.body).toMatchObject({ revision: 9, autoFillDays: 21, slots: [{ time: '07:15' }] });
    expect(text()).not.toContain('Someone else saved');
  });

  it('says why a save was refused when no newer version explains it', async () => {
    const { desk } = await open({ 'PUT /automation': () => problem(409, 'A fill is running. Save again shortly.') });
    await type(time(), '07:15');
    await press('Save changes');
    expect(desk.error.value).toBe('A fill is running. Save again shortly.');
    expect(time()!.value).toBe('07:15');
  });

  it('takes theirs and drops the edits', async () => {
    let current: Json = stored;
    await open({ 'GET /automation': () => current, 'PUT /automation': () => problem(409) });
    await type(time(), '07:15');
    current = { ...stored, slots: [{ ...stored.slots[0], time: '21:00' }], revision: 9 };
    await press('Save changes');
    await press('Take theirs');
    expect(time()!.value).toBe('21:00');
    expect(findButton('Save changes')).toBeUndefined();
  });

  it('edits the saved caption template of a language, and an empty one returns to the standard text', async () => {
    const { sent } = await open();
    await type(template(), 'Yangi {name}');
    await pickLanguage('templates-heading', 'Русский');
    expect(template().value).toBe('RU {name}');
    await type(template(), '  ');
    await press('Save changes');
    expect(sent[0]!.body.captionTemplates).toEqual({ uz: 'Yangi {name}' });
  });

  it('fills only saved slots', async () => {
    await open();
    expect(findButton('Fill available slots')!.disabled).toBe(false);
    await type(time(), '07:15');
    expect(findButton('Fill available slots')!.disabled).toBe(true);
    expect(text()).toContain('Save your changes first');
  });

  it('names the days in English', async () => {
    await open();
    expect(findButton('Monday')!.getAttribute('aria-pressed')).toBe('true');
    expect(findButton('Tuesday')!.getAttribute('aria-pressed')).toBe('false');
  });
});

describe('the caption of a batch', () => {
  it('survives a language change and a settings save', async () => {
    await open();
    await type(caption(), 'Typed for this batch');
    await pickLanguage('bulk-heading', 'Русский');
    expect(caption().value).toBe('RU {name}');
    await pickLanguage('bulk-heading', 'O‘zbekcha');
    expect(caption().value).toBe('Typed for this batch');
    await type(time(), '07:15');
    await press('Save changes');
    expect(caption().value).toBe('Typed for this batch');
  });
});

describe('failed and empty reads', () => {
  it('says the settings are unavailable and reads them again', async () => {
    let isUp = false;
    await open({ 'GET /automation': () => (isUp ? stored : problem(503)) });
    expect(text()).toContain('Automation settings are unavailable right now.');
    isUp = true;
    await press('Retry');
    expect(time()!.value).toBe('19:00');
  });

  it('tells failed Blog stories from none', async () => {
    let answer: () => unknown = () => problem(502);
    await open({ 'GET /blog/stories': () => answer() });
    expect(text()).toContain('Blog stories are unavailable right now.');
    expect(text()).not.toContain('No published Blog stories yet.');
    answer = () => [];
    await press('Retry');
    expect(text()).toContain('No published Blog stories yet.');
  });

  it('shows why the last unattended pass failed', async () => {
    await open({
      'GET /automation/status': () => ({
        ...status,
        lastError: 'The catalogue did not answer.',
        lastErrorAt: '2026-10-01T07:00:00Z',
      }),
    });
    expect(text()).toContain('The catalogue did not answer.');
    expect(text()).not.toContain('Needs attention');
  });
});
