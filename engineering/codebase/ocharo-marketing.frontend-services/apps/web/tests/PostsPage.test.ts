import { afterEach, describe, expect, it } from 'vitest';

import { dialog, findButton, press, problem, settle, text, type } from './helpers/PlanningDesk';
import { choose, closePosts, field, openPosts, pageOf, post, type PostAnswer } from './helpers/PostsDesk';

afterEach(closePosts);

const many = Array.from({ length: 70 }, (_, index) => post(`p${index}`));
const listing: PostAnswer = (_, query) => pageOf(many, query);
const titles = () => [...document.querySelectorAll('li')].map((item) => item.textContent ?? '');

describe('saved posts', () => {
  it('reaches posts older than the ones the workspace holds', async () => {
    const { sent } = await openPosts('/posts', { routes: { 'GET /drafts': listing } });
    expect(sent('GET /drafts')[0]!.query).toMatchObject({ pageNumber: '1', isArchived: 'false' });
    const first = titles().length;
    expect(first).toBeGreaterThan(0);
    expect(first).toBeLessThan(many.length);
    await press('Show more');
    expect(titles().length).toBeGreaterThan(first);
    expect(sent('GET /drafts')[1]!.query.pageNumber).toBe('2');
    expect(new Set(titles()).size).toBe(titles().length);
  });

  it('searches every post through the API and says when nothing matches', async () => {
    const { sent } = await openPosts('/posts', {
      routes: { 'GET /drafts': (_, query) => pageOf(query.get('searchText') ? [] : many, query) },
    });
    await type(field('Find a post'), 'wedding');
    await new Promise((resolve) => setTimeout(resolve, 300));
    await settle();
    expect(sent('GET /drafts').at(-1)!.query.searchText).toBe('wedding');
    expect(text()).toContain('No post title here matches “wedding”.');
  });

  it('names each filter, its state and what an empty one means', async () => {
    const { sent } = await openPosts('/posts?status=approved', {
      routes: { 'GET /drafts': (_, query) => pageOf([], query) },
    });
    expect(findButton('Reviewed')!.getAttribute('aria-pressed')).toBe('true');
    expect(findButton('All')!.getAttribute('aria-pressed')).toBe('false');
    expect(sent('GET /drafts')[0]!.query.status).toBe('approved');
    expect(text()).toContain('No reviewed posts yet.');
    expect(text()).not.toContain('save your first post');
    await press('Archived');
    expect(sent('GET /drafts').at(-1)!.query).toEqual(expect.objectContaining({ isArchived: 'true' }));
    expect(sent('GET /drafts').at(-1)!.query.status).toBeUndefined();
    expect(text()).toContain('No archived posts.');
  });

  it('says a failed read failed, and reads again on Retry', async () => {
    const { routes } = await openPosts('/posts', { routes: { 'GET /drafts': () => problem(503) } });
    expect(text()).toContain('The posts are not available right now');
    expect(text()).not.toContain('No posts yet');
    routes['GET /drafts'] = listing;
    await press('Retry');
    expect(text()).toContain('Post p0');
  });

  it('archives a post, and shows what still needs a refused one', async () => {
    const reason = 'A telegram plan for 01.10.2026 15:30 uses this post. Cancel that plan first.';
    const { desk } = await openPosts('/posts', {
      routes: {
        'GET /drafts': (_, query) => pageOf([post('free'), post('planned')], query),
        'POST /drafts/free/archive': () => post('free', { archivedAt: '2026-10-01T00:00:00Z' }),
        'POST /drafts/planned/archive': () => problem(409, reason),
      },
    });
    await choose('Actions for Post planned', 'Archive');
    expect(desk.error.value).toBe(reason);
    expect(text()).toContain('Post planned');
    await choose('Actions for Post free', 'Archive');
    expect(text()).not.toContain('Post free');
    expect(desk.notice.value).toBe('Post archived. Find it under Archived.');
  });

  it('asks before it deletes a post', async () => {
    const { sent } = await openPosts('/posts', {
      routes: {
        'GET /drafts': (_, query) => pageOf([post('one'), post('two')], query),
        'DELETE /drafts/one': () => new Response(null, { status: 204 }),
      },
    });
    await choose('Actions for Post one', 'Delete…');
    expect(dialog()!.textContent).toContain('Delete this post?');
    expect(dialog()!.textContent).toContain('Post one');
    await press('Go back');
    expect(sent('DELETE /drafts/one')).toHaveLength(0);
    await choose('Actions for Post one', 'Delete…');
    await press('Delete post');
    expect(sent('DELETE /drafts/one')).toHaveLength(1);
    expect(text()).not.toContain('Post one');
    expect(text()).toContain('Post two');
  });

  it('copies a post and opens the copy', async () => {
    const { router } = await openPosts('/posts', {
      routes: {
        'GET /drafts': (_, query) => pageOf([post('one')], query),
        'POST /drafts/one/duplicate': () => post('copy'),
        'GET /drafts/copy': () => post('copy'),
      },
    });
    await choose('Actions for Post one', 'Make a copy');
    expect(router.currentRoute.value.path).toBe('/posts/copy');
    expect(field('Post caption').value).toBe('Caption copy');
  });

  it('brings an archived post back', async () => {
    const { sent } = await openPosts('/posts?status=archived', {
      routes: {
        'GET /drafts': (_, query) => pageOf([post('old', { archivedAt: '2026-10-01T00:00:00Z' })], query),
        'POST /drafts/old/restore': () => post('old'),
      },
    });
    const offered = await choose('Actions for Post old', 'Restore');
    expect(offered).toEqual(['Make a copy', 'Restore', 'Delete…']);
    expect(sent('POST /drafts/old/restore')).toHaveLength(1);
    expect(text()).toContain('No archived posts.');
  });

  it('shows the light copy of an image, one the workspace does not list included', async () => {
    await openPosts('/posts', {
      routes: { 'GET /drafts': (_, query) => pageOf([post('one', { mediaIds: ['older'] })], query) },
    });
    const picture = document.querySelector('li img')!;
    expect(picture.getAttribute('src')).toBe('/api/marketing/assets/older/preview');
    expect(picture.getAttribute('loading')).toBe('lazy');
  });
});
