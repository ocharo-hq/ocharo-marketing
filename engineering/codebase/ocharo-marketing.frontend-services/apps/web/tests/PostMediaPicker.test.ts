import { afterEach, describe, expect, it } from 'vitest';

import { workspaceFixture } from './helpers/MarketingApp';
import { dialog, findButton, press, problem, settle, text, type } from './helpers/PlanningDesk';
import { choose, closePosts, field, image, listed, openPosts, pageOf, post, postsWorkspace } from './helpers/PostsDesk';
import type { PostAnswer } from './helpers/PostsDesk';

afterEach(closePosts);

const own = [...workspaceFixture().assets, image('side'), image('back')];
const workspace = (mediaIds: string[] = []) =>
  postsWorkspace({
    products: [{ ...workspaceFixture().products[0], assetIds: ['front', 'side', 'back'] }],
    assets: own,
    drafts: [listed(post('one', { mediaIds }))],
  });

/** Opens the picker of the stored post `one`. */
async function openPicker(options: { mediaIds?: string[]; routes?: Record<string, PostAnswer> } = {}) {
  const opened = await openPosts('/posts/one', {
    workspace: workspace(options.mediaIds),
    routes: { 'GET /drafts/one': () => post('one', { mediaIds: options.mediaIds ?? [] }), ...options.routes },
  });
  const picker = [...document.querySelectorAll('details')].find((item) => item.textContent!.includes('Choose images'))!;
  picker.open = true;
  picker.dispatchEvent(new Event('toggle'));
  await settle();
  return opened;
}

const order = () =>
  [...document.querySelectorAll('section[aria-label="Images added to post"] ol img')].map((item) =>
    item.getAttribute('alt'),
  );

describe('choosing the images of a post', () => {
  it('keeps the order they were chosen in', async () => {
    await openPicker();
    await press('back.png');
    await press('front.png');
    expect(order()).toEqual(['Image 1: back.png', 'Image 2: front.png']);
    await press('back.png');
    expect(order()).toEqual(['Image 1: front.png']);
  });

  it('chooses from the whole library, searched and read page by page', async () => {
    const library = Array.from({ length: 70 }, (_, index) => image(`file-${index}`));
    const { sent } = await openPicker({
      routes: {
        'GET /assets': (_, query) =>
          pageOf(
            library.filter((item) => String(item.fileName).includes(query.get('searchText') ?? '')),
            query,
          ),
      },
    });
    expect(sent('GET /assets')).toHaveLength(0);
    await press('All images');
    expect(sent('GET /assets')[0]!.query).toMatchObject({ pageNumber: '1', isArchived: 'false' });
    await type(field('Find an image'), 'file-69');
    await new Promise((resolve) => setTimeout(resolve, 300));
    await settle();
    await press('file-69.png');
    expect(order()).toHaveLength(1);
    expect(text()).toContain('Choose images · 1 chosen');
  });

  it('says a failed read of the library failed', async () => {
    await openPicker({ routes: { 'GET /assets': () => problem(503) } });
    await press('All images');
    expect(text()).toContain('The images are not available right now');
    expect(findButton('Retry')).toBeDefined();
  });

  it('archives an image, and shows which record still needs a refused one', async () => {
    const reason = 'The product Nimcha uses this image. Remove it there first.';
    const { desk } = await openPicker({
      routes: {
        'GET /assets': (_, query) => pageOf([image('free'), image('used')], query),
        'POST /assets/used/archive': () => problem(409, reason),
        'POST /assets/free/archive': () => image('free', { archivedAt: '2026-10-01T00:00:00Z' }),
      },
    });
    await press('All images');
    await choose('Actions for used.png', 'Archive');
    expect(desk.error.value).toBe(reason);
    expect(findButton('used.png')).toBeDefined();
    await choose('Actions for free.png', 'Archive');
    expect(findButton('free.png')).toBeUndefined();
  });

  it('asks before it deletes an image, and never offers it for a chosen one', async () => {
    const { sent } = await openPicker({
      mediaIds: ['front'],
      routes: {
        'GET /assets': (_, query) => pageOf([own[0], image('spare')], query),
        'DELETE /assets/spare': () => new Response(null, { status: 204 }),
      },
    });
    await press('All images');
    await choose('Actions for front.png', 'Delete…');
    expect(dialog()).toBeNull();
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    await settle();
    await choose('Actions for spare.png', 'Delete…');
    expect(dialog()!.textContent).toContain('Delete this image?');
    expect(sent('DELETE /assets/spare')).toHaveLength(0);
    await press('Delete image');
    expect(sent('DELETE /assets/spare')).toHaveLength(1);
    expect(findButton('spare.png')).toBeUndefined();
  });

  it('brings an archived image back from its own view', async () => {
    const { sent } = await openPicker({
      routes: {
        'GET /assets': (_, query) =>
          pageOf(
            query.get('isArchived') === 'true' ? [image('old', { archivedAt: '2026-10-01T00:00:00Z' })] : [],
            query,
          ),
        'POST /assets/old/restore': () => image('old'),
      },
    });
    await press('Archived');
    expect(findButton('old.png')!.disabled).toBe(true);
    await choose('Actions for old.png', 'Restore');
    expect(sent('POST /assets/old/restore')).toHaveLength(1);
    expect(text()).toContain('No archived images.');
  });
});
