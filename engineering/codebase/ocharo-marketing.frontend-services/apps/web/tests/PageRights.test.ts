import { afterEach, describe, expect, it, vi } from 'vitest';
import type { Component } from 'vue';

import AutomationPage from '../src/presentation/automation/AutomationPage.vue';
import ChannelsPage from '../src/presentation/channels/ChannelsPage.vue';
import TodayPage from '../src/presentation/common/pages/TodayPage.vue';
import ConnectionsPage from '../src/presentation/connections/ConnectionsPage.vue';
import CalendarPage from '../src/presentation/delivery/pages/CalendarPage.vue';
import MonitoringPage from '../src/presentation/delivery/pages/MonitoringPage.vue';
import InquiriesPage from '../src/presentation/inquiries/InquiriesPage.vue';
import AtlasPage from '../src/presentation/posts/pages/AtlasPage.vue';
import CreativeImportsPage from '../src/presentation/posts/pages/CreativeImportsPage.vue';
import PostsPage from '../src/presentation/posts/pages/PostsPage.vue';
import ProductsPage from '../src/presentation/products/ProductsPage.vue';
import ResultsPage from '../src/presentation/results/ResultsPage.vue';
import { inquiry, ObservedAt } from './helpers/InquiryDesk';
import type { Rights } from './helpers/MarketingApp';
import { overview } from './helpers/Overview';
import {
  closePlanningPages,
  draft,
  findUnavailable,
  fromNow,
  openPlanningPage,
  operation,
  plan,
  planningWorkspace,
  settle,
} from './helpers/PlanningDesk';
import { closePosts, image, listed, openPosts, pageOf, post, postsWorkspace } from './helpers/PostsDesk';

type Json = Record<string, unknown>;

afterEach(() => {
  closePosts();
  closePlanningPages();
});

const EditorsOnly = 'Only people with editing access can do this.';
const ApproversOnly = 'Only people with approval access';
const viewer: Rights = { canEdit: false };
const editor: Rights = { canEdit: true, canApprove: false };
/** The requests that read, whatever their method says. */
const Reads: readonly string[] = ['POST /inquiries/search'];

const due = fromNow(5);
const missed = fromNow(-1);
const unknown = { status: 'unknown', phase: 'unknown', message: 'The outcome is uncertain.', canConfirm: true };
const strategy = {
  channel: 'telegram',
  revision: 2,
  active: true,
  audience: '',
  purpose: 'Stored purpose',
  formats: '',
  pillars: '',
  owner: '',
  profileUrl: '',
  weeklyTarget: 3,
  reviewEveryDays: 7,
};
const channel = {
  strategy,
  weeklySlots: 0,
  upcomingPlans: 0,
  confirmedReceiptsThisWeek: 0,
  manualPostsThisWeek: 0,
  duePlans: 0,
  warnings: [],
};
const automation = {
  slots: [{ id: 'tg', channel: 'telegram', days: [1], time: '19:00', enabled: true }],
  draftNewCatalogueProducts: false,
  defaultPresetId: 't02-bone',
  defaultChannels: ['telegram'],
  defaultLocale: 'uz',
  captionTemplates: { uz: 'UZ {name}' },
  autoSyncHours: 0,
  autoFillDays: 0,
  revision: 4,
};

const workspace = () =>
  planningWorkspace({
    drafts: [draft, listed(post('two'))],
    schedules: [plan('a', due), plan('b', missed, { status: 'unknown' })],
    publicationOperations: [operation('b', missed, unknown)],
  });
const routes = {
  'GET /drafts/draft': () => ({ ...draft, limitBreaches: [] }),
  'GET /drafts': (_: Json, query: URLSearchParams) => pageOf([listed(post('two'))], query),
  'GET /assets': (_: Json, query: URLSearchParams) => pageOf([image('front')], query),
  'GET /cards/renderer': () => ({ isAvailable: true, message: null }),
  'GET /automation': () => automation,
  'GET /automation/status': () => ({ lastFillPlanned: 0 }),
  'GET /blog/stories': () => [{ title: 'Ikat', link: 'https://blog.example.test/ikat/', excerpt: 'A story' }],
  'GET /source-analyses': () => [],
  'GET /operations': () =>
    overview({ unknown: 1, channels: [channel], attentionDeliveries: [operation('b', missed, unknown)] }),
  'POST /inquiries/search': () => ({ items: [inquiry(1)], total: 1, offset: 0, limit: 50, observedAt: ObservedAt }),
};

/** Opens one page for a person with these rights, every part of it shown. */
async function open(page: Component, rights: Rights, path = '/page') {
  const opened = await openPlanningPage(page, { ...rights, path, workspace: workspace(), routes });
  document.querySelectorAll('details').forEach((item) => (item.open = true));
  await settle();
  return opened;
}

/** The reason a button gives for being unavailable. */
const reasonOf = (label: string) => findUnavailable(label)?.textContent;

type PageCase = [name: string, page: Component, labels: string[], path?: string];
const editing: PageCase[] = [
  ['Today', TodayPage, ['Create post']],
  ['Posts', PostsPage, ['New post']],
  ['Products', ProductsPage, ['Refresh from Ocharo Catalogue', 'Create post']],
  ['Atlas', AtlasPage, ['Prepare card', 'Atlas PDF']],
  ['Studio imports', CreativeImportsPage, ['Import']],
  ['Automation', AutomationPage, ['Refresh from catalogue', 'Post draft']],
  ['Channels', ChannelsPage, ['Edit plan']],
  ['Enquiries', InquiriesPage, ['Save update']],
  ['Results', ResultsPage, ['Add observation']],
];
const approving: PageCase[] = [
  ['Automation', AutomationPage, ['Fill available slots']],
  ['Calendar', CalendarPage, ['Review delivery', 'Move', 'Cancel'], '/page?plan=a'],
  ['Monitoring', MonitoringPage, ['It is on the channel', 'It is not there']],
];

describe('a person who may only read', () => {
  it.each(editing)('%s says who may edit', async (_, page, labels) => {
    await open(page, viewer);
    for (const label of labels) expect([label, reasonOf(label)]).toEqual([label, expect.stringContaining(EditorsOnly)]);
  });

  it.each(approving)('%s says who may approve', async (_, page, labels, path) => {
    await open(page, viewer, path);
    for (const label of labels)
      expect([label, reasonOf(label)]).toEqual([label, expect.stringContaining(ApproversOnly)]);
  });

  it.each<PageCase>([...editing, ...approving.slice(1), ['Connections', ConnectionsPage, []]])(
    '%s sends nothing, whatever is pressed',
    async (_, page, _labels, path) => {
      vi.spyOn(window, 'open').mockReturnValue(null);
      const { sent, router } = await open(page, viewer, path);
      const { fullPath } = router.currentRoute.value;
      const count = document.querySelectorAll('button').length;
      expect(count).toBeGreaterThan(0);
      for (let index = 0; index < count; index++) {
        document.querySelectorAll('button')[index]?.click();
        await settle();
        if (router.currentRoute.value.fullPath !== fullPath) await router.push(fullPath);
      }
      document
        .querySelectorAll('form')
        .forEach((form) => form.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true })));
      await settle();
      expect(sent.map((call) => call.route).filter((route) => !Reads.includes(route))).toEqual([]);
    },
  );
});

describe('an editor without approval access', () => {
  it.each(approving)('%s says who may approve', async (_, page, labels, path) => {
    await open(page, editor, path);
    for (const label of labels)
      expect([label, reasonOf(label)]).toEqual([label, expect.stringContaining(ApproversOnly)]);
  });

  it.each(editing)('%s keeps the acts of an editor', async (_, page, labels) => {
    await open(page, editor);
    for (const label of labels) expect(reasonOf(label) ?? '').not.toContain('Only people');
  });
});

describe('the editor of a post', () => {
  const stored = post('one', { revision: 2, approvedRevision: 2, status: 'approved' });
  const openPost = (rights: Rights) =>
    openPosts('/posts/one', {
      ...rights,
      workspace: postsWorkspace({ drafts: [listed(stored)] }),
      routes: { 'GET /drafts/one': () => stored },
    });

  it('says to a viewer who may save, and to an editor who may plan', async () => {
    await openPost(viewer);
    expect(reasonOf('Save')).toContain(EditorsOnly);
    expect(reasonOf('Prepare image')).toContain(EditorsOnly);
    expect(reasonOf('Text from facts')).toContain(EditorsOnly);
    expect(reasonOf('To plan')).toContain(ApproversOnly);
    closePosts();
    await openPost(editor);
    expect(reasonOf('Save') ?? '').not.toContain('Only people');
    expect(reasonOf('To plan')).toContain(ApproversOnly);
  });

  it('says to an editor who may review a version', async () => {
    const fresh = post('one');
    await openPosts('/posts/one', {
      ...editor,
      workspace: postsWorkspace({ drafts: [listed(fresh)] }),
      routes: { 'GET /drafts/one': () => fresh },
    });
    expect(reasonOf('Mark as reviewed')).toContain(ApproversOnly);
  });
});
