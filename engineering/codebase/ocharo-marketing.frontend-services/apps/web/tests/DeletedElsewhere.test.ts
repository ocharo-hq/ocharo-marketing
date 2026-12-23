import { afterEach, describe, expect, it } from 'vitest';

import { press, problem, settle, text } from './helpers/PlanningDesk';
import { choose, closePosts, image, openPosts, pageOf, post } from './helpers/PostsDesk';

afterEach(closePosts);

/** Opens a list of two posts, the first of which a colleague deletes before the act reaches it. */
const listedAt = (address: string, overrides = {}) => {
  let isGone = false;
  const gone = () => {
    isGone = true;
    return problem(404, 'Draft not found.');
  };
  return openPosts(address, {
    routes: {
      'GET /drafts': (_, query) =>
        pageOf([...(isGone ? [] : [post('gone', overrides)]), post('kept', overrides)], query),
      'DELETE /drafts/gone': gone,
      'POST /drafts/gone/archive': gone,
      'POST /drafts/gone/restore': gone,
      'POST /drafts/gone/duplicate': gone,
    },
  });
};

describe('a post somebody else deleted', () => {
  it.each([
    ['/posts', 'Archive', {}],
    ['/posts?status=archived', 'Restore', { archivedAt: '2026-10-01T00:00:00Z' }],
    ['/posts', 'Make a copy', {}],
  ])('leaves the list %s once "%s" finds it gone', async (address, act, overrides) => {
    const { desk } = await listedAt(address, overrides);

    await choose('Actions for Post gone', act);

    expect(desk.error.value).toBe('Draft not found.');
    expect(text()).not.toContain('Post gone');
    expect(text()).toContain('Post kept');
    expect(desk.notice.value).toBeNull();
  });

  it('leaves the list once a delete finds it gone', async () => {
    const { desk } = await listedAt('/posts');

    await choose('Actions for Post gone', 'Delete…');
    await press('Delete post');

    expect(desk.error.value).toBe('Draft not found.');
    expect(text()).not.toContain('Post gone');
    expect(text()).toContain('Post kept');
    expect(desk.notice.value).toBeNull();
  });

  it('stays in the list when a copy is refused for another reason', async () => {
    const { desk } = await openPosts('/posts', {
      routes: {
        'GET /drafts': (_, query) => pageOf([post('one')], query),
        'POST /drafts/one/duplicate': () => problem(409, 'The product was withdrawn.'),
      },
    });

    await choose('Actions for Post one', 'Make a copy');

    expect(desk.error.value).toBe('The product was withdrawn.');
    expect(text()).toContain('Post one');
  });
});

describe('an image somebody else deleted', () => {
  it.each(['Archive', 'Delete…'])('leaves the library once "%s" finds it gone', async (act) => {
    const missing = () => problem(404, 'Asset not found.');
    const { desk } = await openPosts('/posts/one', {
      routes: {
        'GET /drafts/one': () => post('one', { mediaIds: [] }),
        'GET /assets': (_, query) => pageOf([image('gone'), image('kept')], query),
        'POST /assets/gone/archive': missing,
        'DELETE /assets/gone': missing,
      },
    });
    const picker = [...document.querySelectorAll('details')].find((item) =>
      item.textContent!.includes('Choose images'),
    )!;
    picker.open = true;
    picker.dispatchEvent(new Event('toggle'));
    await settle();
    await press('All images');
    expect(document.querySelector('button[aria-label="Actions for gone.png"]')).not.toBeNull();

    await choose('Actions for gone.png', act);
    if (act === 'Delete…') await press('Delete image');

    expect(desk.error.value).toBe('Asset not found.');
    expect(document.querySelector('button[aria-label="Actions for gone.png"]')).toBeNull();
    expect(document.querySelector('button[aria-label="Actions for kept.png"]')).not.toBeNull();
  });
});
