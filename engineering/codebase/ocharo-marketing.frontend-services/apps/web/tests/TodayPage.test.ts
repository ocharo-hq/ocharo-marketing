import { afterEach, describe, expect, it } from 'vitest';

import { dialog, findButton, fromNow, plan, press, problem, settle, text, type } from './helpers/PlanningDesk';
import { workspaceFixture } from './helpers/MarketingApp';
import { closePosts, listed, openPosts, pageOf, post, postsWorkspace } from './helpers/PostsDesk';

afterEach(closePosts);

const planned = (id: string, hours: number, overrides = {}) =>
  plan(id, fromNow(hours), { draftTitle: `Plan ${id}`, ...overrides });

describe('today', () => {
  it('shows the nearest plans still to go out, never a past, sent or cancelled one', async () => {
    await openPosts('/', {
      workspace: postsWorkspace({
        schedules: [
          planned('past', -48),
          planned('sent', -24, { status: 'published' }),
          planned('later', 72),
          planned('called-off', 2, { status: 'cancelled' }),
          planned('soon', 3, { status: 'queued' }),
        ],
      }),
    });
    const shown = [...document.querySelectorAll('article, p')]
      .map((item) => item.textContent!.trim())
      .filter((item) => item.startsWith('Plan '));
    expect(shown).toEqual(['Plan soon', 'Plan later']);
  });

  it('says nothing is planned ahead when every plan is over', async () => {
    await openPosts('/', { workspace: postsWorkspace({ schedules: [planned('past', -48)] }) });
    expect(text()).toContain('Nothing is planned ahead');
  });

  it('moves a plan to another Tashkent time', async () => {
    const { sent, desk } = await openPosts('/', {
      workspace: postsWorkspace({ schedules: [planned('one', 30)] }),
      routes: { 'POST /schedules/one/move': (body) => planned('one', 0, body) },
    });
    await press('Move the plan of Plan one');
    expect(dialog()!.textContent).toContain('Plan one is planned for');
    expect(findButton('Move plan')!.disabled).toBe(true);
    const time = dialog()!.querySelector<HTMLInputElement>('input[type="text"]')!;
    await type(time, '2027-10-01 15:30');
    time.dispatchEvent(new Event('blur'));
    await settle();
    await press('Move plan');
    const { scheduledAt } = sent('POST /schedules/one/move')[0]!.body;
    expect(Date.parse(String(scheduledAt))).toBe(Date.UTC(2027, 9, 1, 10, 30));
    expect(dialog()).toBeNull();
    expect(desk.notice.value).toBe('Plan moved.');
  });

  it('keeps the chosen time when the move is refused', async () => {
    const reason = 'Another plan of this post is close to that time.';
    const { desk } = await openPosts('/', {
      workspace: postsWorkspace({ schedules: [planned('one', 30)] }),
      routes: { 'POST /schedules/one/move': () => problem(409, reason) },
    });
    await press('Move the plan of Plan one');
    const time = dialog()!.querySelector<HTMLInputElement>('input[type="text"]')!;
    await type(time, '2027-10-01 15:30');
    time.dispatchEvent(new Event('blur'));
    await settle();
    await press('Move plan');
    expect(desk.error.value).toBe(reason);
    expect(dialog()!.querySelector<HTMLInputElement>('input[type="text"]')!.value).toBe('2027-10-01 15:30');
  });

  it('tells a person who cannot approve why they cannot move a plan', async () => {
    await openPosts('/', {
      canApprove: false,
      workspace: postsWorkspace({ schedules: [planned('one', 30)] }),
    });
    const move = findButton('Move the plan of Plan one')!;
    expect(move.getAttribute('aria-disabled')).toBe('true');
    expect(move.textContent).toContain('Only people with approval access can move a plan.');
    move.click();
    await settle();
    expect(dialog()).toBeNull();
  });

  it('shows the nearest plans although the desk lists only later ones', async () => {
    const nearest = Array.from({ length: 130 }, (_, index) => planned(`near-${index}`, 1 + index));
    const pages: string[] = [];
    await openPosts('/', {
      workspace: postsWorkspace({ schedules: [planned('march', 2000)], coverage: { schedulesAfter: fromNow(1999) } }),
      routes: {
        'GET /schedules': (_, query) => {
          pages.push(query.get('pageNumber')!);
          return pageOf([...nearest].reverse(), query);
        },
      },
    });
    const shown = [...document.querySelectorAll('p')].map((item) => item.textContent!.trim());
    expect(shown.filter((item) => item.startsWith('Plan '))).toEqual(['Plan near-0', 'Plan near-1', 'Plan near-2']);
    expect(pages).toEqual(['1', '2']);
  });

  it('says a failed read of the next plans instead of “nothing planned”', async () => {
    const { routes } = await openPosts('/', {
      workspace: postsWorkspace({ schedules: [], coverage: { schedulesAfter: fromNow(1999) } }),
      routes: { 'GET /schedules': () => problem(503) },
    });
    expect(text()).toContain('Some of the next plans could not be read');
    expect(text()).not.toContain('Nothing is planned ahead');
    routes['GET /schedules'] = (_, query) => pageOf([planned('near', 3)], query);
    await press('Retry');
    expect(text()).toContain('Plan near');
  });

  it('counts past the listed posts and opens the filter it names', async () => {
    const { router } = await openPosts('/', {
      workspace: postsWorkspace({
        drafts: [listed(post('a')), listed(post('b', { status: 'approved', approvedRevision: 1 }))],
        totals: { products: 1, assets: 1, drafts: 900, schedules: 0, generationJobs: 0, publicationOperations: 0 },
      }),
      routes: { 'GET /drafts': (_, query) => pageOf([], query) },
    });
    const reviewed = [...document.querySelectorAll('button')].find((item) => item.textContent!.includes('Reviewed'))!;
    expect(reviewed.textContent).toContain('1+');
    reviewed.click();
    await settle();
    expect(router.currentRoute.value.fullPath).toBe('/posts?status=approved');
  });

  it('speaks English and names the language the post is written in', async () => {
    await openPosts('/', { workspace: postsWorkspace({ drafts: [listed(post('a', { locale: 'ru' }))] }) });
    expect(text()).toContain('Russian');
    for (const source of ['O‘zbekcha', 'Qoralama', 'Tekshirilgan', 'Rejada', 'Saqlangan postning'])
      expect(document.body.innerHTML).not.toContain(source);
  });

  it('starts no new post from a withdrawn product', async () => {
    const [product] = workspaceFixture().products;
    await openPosts('/', {
      workspace: postsWorkspace({
        products: [{ ...product, id: 'gone', name: 'Old coat', withdrawnAt: '2026-10-01T00:00:00Z' }, product],
      }),
    });
    expect(text()).not.toContain('Old coat');
    expect(text()).toContain('Nimcha');
  });
});

describe('the atlas', () => {
  it('speaks English and says why no booklet can be made', async () => {
    const message = 'The server has no browser to draw cards with.';
    await openPosts('/atlas', { routes: { 'GET /cards/renderer': () => ({ isAvailable: false, message }) } });
    expect(text()).toContain(message);
    const download = [...document.querySelectorAll('button')].find((item) => item.textContent!.includes('Atlas PDF'))!;
    expect(download.disabled).toBe(true);
    for (const source of ['Kiyilgan ko‘rinish', 'Mahsulot faktlari', 'Detallar', 'A yoki B'])
      expect(text()).not.toContain(source);
  });
});
