import { afterEach, describe, expect, it } from 'vitest';

import { press, type } from './helpers/PlanningDesk';
import { closePosts, field, openPosts, post } from './helpers/PostsDesk';

afterEach(closePosts);

/** A copy as an older row holds it: the card still carries the name of the post it was copied from. */
const copy = post('copy', {
  title: 'Copy of Summer linen',
  composition: {
    title: 'Summer linen',
    subtitle: 'Light weave',
    fabricAssetId: null,
    scale: 1,
    offsetX: 0,
    offsetY: 0,
  },
});

describe('the title of a copied post', () => {
  it('is the one the editor shows and saves, on the post and nowhere else', async () => {
    const { sent } = await openPosts('/posts/copy', {
      routes: { 'GET /drafts/copy': () => copy, 'PUT /drafts/copy': (body) => ({ ...copy, ...body, revision: 2 }) },
    });
    expect(field('Post title').value).toBe('Copy of Summer linen');

    await type(field('Post caption'), 'A new caption');
    await press('Save');

    const { body } = sent('PUT /drafts/copy')[0]!;
    expect(body.title).toBe('Copy of Summer linen');
    expect(body.composition).toMatchObject({ subtitle: 'Light weave' });
    expect(body.composition).not.toHaveProperty('title');
  });
});
