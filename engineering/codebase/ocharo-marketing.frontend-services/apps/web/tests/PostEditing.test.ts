import { afterEach, describe, expect, it } from 'vitest';

import { dialog, findButton, plan, press, problem, settle, text, type } from './helpers/PlanningDesk';
import {
  choose,
  closePosts,
  field,
  image,
  later,
  listed,
  openPosts,
  pageOf,
  post,
  postsWorkspace,
} from './helpers/PostsDesk';
import { workspaceFixture } from './helpers/MarketingApp';

afterEach(closePosts);

const changed = 'The draft changed. Reload before saving.';
const products = [...workspaceFixture().products, { ...workspaceFixture().products[0]!, id: 'second', name: 'Chopon' }];

/** Opens the stored post `one` for editing. */
function openOne(overrides: Record<string, unknown> = {}, options: Parameters<typeof openPosts>[1] = {}) {
  const stored = post('one', overrides);
  return openPosts('/posts/one', {
    ...options,
    workspace: postsWorkspace({ drafts: [listed(stored)], ...options.workspace }),
    routes: { 'GET /drafts/one': () => stored, ...options.routes },
  });
}

describe('a post someone else saved meanwhile', () => {
  const theirs = post('one', { revision: 2, caption: 'Their caption', title: 'Their title' });

  /** Types a caption and saves it against a post that moved on. */
  async function meetConflict() {
    let current = post('one');
    const opened = await openOne(
      {},
      {
        routes: {
          'GET /drafts/one': () => current,
          'PUT /drafts/one': (body) => {
            if (body.expectedRevision !== current.revision) return problem(409, changed);
            current = post('one', { ...body, revision: 3 });
            return current;
          },
        },
      },
    );
    await type(field('Post caption'), 'My caption');
    current = theirs;
    await press('Save');
    return opened;
  }

  it('keeps the typed text and names what changed there', async () => {
    const { desk } = await meetConflict();
    expect(text()).toContain('Someone else saved this post');
    expect(text()).toContain('Changed there: Card, language and images, Post caption.');
    expect(text()).toContain('You both changed: Post caption.');
    expect(field('Post caption').value).toBe('My caption');
    expect(findButton('Save')!.disabled).toBe(true);
    expect(desk.error.value).toBeNull();
  });

  it('saves mine over the new version', async () => {
    const { sent, desk } = await meetConflict();
    await press('Keep mine');
    expect(sent('PUT /drafts/one').at(-1)!.body).toMatchObject({
      caption: 'My caption',
      title: 'Their title',
      expectedRevision: 2,
    });
    expect(text()).not.toContain('Someone else saved this post');
    expect(text()).not.toContain('Unsaved');
    expect(desk.notice.value).toBe('Post saved.');
  });

  it('takes theirs, and still gives my caption back', async () => {
    const { sent } = await meetConflict();
    await press('Take theirs');
    expect(field('Post caption').value).toBe('Their caption');
    expect(text()).not.toContain('Unsaved');
    expect(sent('PUT /drafts/one')).toHaveLength(1);
    await press('Restore previous text');
    expect(field('Post caption').value).toBe('My caption');
  });

  it('shows the new version when there was nothing to lose', async () => {
    let current = post('one');
    const { desk } = await openOne(
      {},
      {
        routes: {
          'GET /drafts/one': () => current,
          'POST /drafts/one/approve': () => problem(409, 'The draft changed. Review the current version.'),
        },
      },
    );
    current = theirs;
    await press('Mark as reviewed');
    expect(field('Post caption').value).toBe('Their caption');
    expect(desk.notice.value).toContain('Someone else saved this post.');
    expect(desk.error.value).toBeNull();
  });
});

describe('a refused save', () => {
  it.each([
    'Nimcha was withdrawn from the catalogue on 01.10.2026. Choose another product.',
    'This post is archived. Restore it first.',
    'A selected image is archived. Restore it or choose another one.',
  ])('says why: %s', async (reason) => {
    const { desk } = await openOne({}, { routes: { 'PUT /drafts/one': () => problem(409, reason) } });
    await type(field('Post caption'), 'My caption');
    await press('Save');
    expect(desk.error.value).toBe(reason);
    expect(field('Post caption').value).toBe('My caption');
    expect(text()).toContain('Unsaved');
    expect(text()).not.toContain('Someone else saved this post');
  });

  it('offers a new post when this one was deleted', async () => {
    const { routes, router } = await openOne();
    await type(field('Post caption'), 'My caption');
    delete routes['GET /drafts/one'];
    routes['POST /drafts'] = (body) => post('again', { ...body, revision: 1 });
    routes['GET /drafts/again'] = () => post('again', { caption: 'My caption' });
    await press('Save');
    expect(text()).toContain('This post was deleted');
    expect(field('Post caption').value).toBe('My caption');
    await press('Save as a new post');
    expect(router.currentRoute.value.path).toBe('/posts/again');
    expect(field('Post caption').value).toBe('My caption');
  });
});

describe('the address of a post', () => {
  it('moves to the stored post after the first save and keeps the page as it was', async () => {
    let saved = post('new-id');
    const { router, sent } = await openPosts('/posts/new', {
      routes: {
        'POST /drafts': (body) => (saved = post('new-id', { ...body, revision: 1 })),
        'GET /drafts/new-id': () => saved,
      },
    });
    await type(field('Post caption'), 'First text');
    findButton('Save')!.focus();
    await press('Save');
    expect(router.currentRoute.value.path).toBe('/posts/new-id');
    expect(field('Post caption').value).toBe('First text');
    expect(text()).toContain('Edit post');
    expect(document.activeElement?.textContent?.trim()).toBe('Save');
    expect(sent('POST /drafts')).toHaveLength(1);
  });

  it('waits with the move while text is typed during the first save', async () => {
    const answer = later<unknown>();
    const { router } = await openPosts('/posts/new', { routes: { 'POST /drafts': () => answer.pending } });
    await type(field('Post caption'), 'First text');
    findButton('Save')!.click();
    await settle();
    await type(field('Post caption'), 'First text and more');
    answer.resolve(post('new-id', { caption: 'First text', title: 'Nimcha', mediaIds: [], channels: ['instagram'] }));
    await settle();
    expect(router.currentRoute.value.path).toBe('/posts/new');
    expect(field('Post caption').value).toBe('First text and more');
    expect(text()).toContain('Unsaved');
  });

  it('offers no editor for a post that is not there', async () => {
    await openPosts('/posts/nothing');
    expect(text()).toContain('Post not found');
    expect(findButton('Save')).toBeUndefined();
  });

  it('opens a post older than the workspace, and tells a failed read from a missing post', async () => {
    const { routes } = await openPosts('/posts/older', { routes: { 'GET /drafts/older': () => problem(503) } });
    expect(text()).toContain('This post is not available right now');
    expect(text()).not.toContain('Post not found');
    routes['GET /drafts/older'] = () => post('older');
    await press('Retry');
    expect(field('Post caption').value).toBe('Caption older');
  });
});

describe('the product of a post', () => {
  it('keeps a typed title when the chosen product is pressed again', async () => {
    await openPosts('/posts/new', { workspace: postsWorkspace({ products }) });
    await type(field('Post title'), 'My own title');
    await press('NimchaNimcha');
    expect(field('Post title').value).toBe('My own title');
    await press('ChoponNimcha');
    expect(field('Post title').value).toBe('My own title');
  });

  it('proposes the next product’s name while nobody wrote a title', async () => {
    await openPosts('/posts/new', { workspace: postsWorkspace({ products }) });
    await press('ChoponNimcha');
    expect(field('Post title').value).toBe('Chopon');
  });
});

describe('prepared captions', () => {
  it('leaves out the text of a product that is no longer chosen', async () => {
    const answer = later<unknown>();
    const { desk } = await openOne(
      {},
      { workspace: { products }, routes: { 'POST /automation/caption': () => answer.pending } },
    );
    findButton('Text from facts')!.click();
    await settle();
    findButton('ChoponNimcha')!.click();
    await settle();
    answer.resolve({ caption: 'Facts of Nimcha', issues: [] });
    await settle();
    expect(field('Post caption').value).toBe('Caption one');
    expect(desk.notice.value).toContain('left out');
  });

  it('never writes Uzbek facts into an English post', async () => {
    const { desk } = await openOne({ locale: 'en' }, { routes: { 'POST /automation/caption': () => problem(503) } });
    await press('Text from facts');
    expect(field('Post caption').value).toBe('Caption one');
    expect(desk.error.value).toBeTruthy();
  });

  it('gives the replaced text back', async () => {
    await openOne({}, { routes: { 'POST /automation/caption': () => ({ caption: 'Prepared facts', issues: [] }) } });
    await type(field('Post caption'), 'Typed for an hour');
    await press('Text from facts');
    expect(field('Post caption').value).toBe('Prepared facts');
    await press('Restore previous text');
    expect(field('Post caption').value).toBe('Typed for an hour');
    expect(findButton('Restore previous text')).toBeUndefined();
  });
});

describe('channel limits', () => {
  const limitBreaches = [
    { channel: 'telegram', limit: 'text-length', maximum: 1024, actual: 1300, message: 'Telegram takes 1024 letters.' },
    { channel: 'instagram', limit: 'image-format', assetId: 'wide', message: 'Instagram takes JPEG images only.' },
    { channel: 'instagram', limit: 'image-count', maximum: 10, actual: 11, message: 'Instagram takes 10 images.' },
  ];

  it('stand beside the text and the image they concern', async () => {
    await openOne(
      { limitBreaches, mediaIds: ['front', 'wide'] },
      { workspace: { assets: [...workspaceFixture().assets, image('wide')] } },
    );
    const caption = field('Post caption');
    expect(document.getElementById(caption.getAttribute('aria-describedby')!)!.textContent).toContain(
      'Telegram takes 1024 letters.',
    );
    const [front, wide] = [...document.querySelectorAll('section[aria-label="Images added to post"] ol > li')];
    expect(front!.textContent).not.toContain('JPEG');
    expect(wide!.textContent).toContain('Instagram takes JPEG images only.');
    expect(text()).toContain('Instagram takes 10 images.');
  });

  it('are shown before edits are marked as reviewed', async () => {
    const { sent, desk } = await openOne(
      {},
      { routes: { 'PUT /drafts/one': (body) => post('one', { ...body, revision: 2, limitBreaches }) } },
    );
    await type(field('Post caption'), 'A long text');
    await press('Mark as reviewed');
    expect(sent('POST /drafts/one/approve')).toHaveLength(0);
    expect(desk.notice.value).toContain('Check the channel limits');
    expect(text()).toContain('Telegram takes 1024 letters.');
  });

  it('say when they could not be checked', async () => {
    const { routes } = await openOne({}, { routes: { 'GET /drafts/one': () => problem(503) } });
    expect(text()).toContain('The channel limits could not be checked.');
    routes['GET /drafts/one'] = () => post('one', { limitBreaches });
    await press('Retry');
    expect(text()).toContain('Telegram takes 1024 letters.');
    expect(text()).not.toContain('could not be checked');
  });

  it('keep the server’s word on the number of images', async () => {
    const mediaIds = Array.from({ length: 11 }, (_, index) => `image-${index}`);
    const { sent } = await openOne(
      { mediaIds },
      { routes: { 'PUT /drafts/one': (body) => post('one', { ...body, revision: 2, limitBreaches }) } },
    );
    await type(field('Post caption'), 'Eleven images');
    await press('Save');
    expect(sent('PUT /drafts/one')[0]!.body.mediaIds).toEqual(mediaIds);
    expect(text()).toContain('Instagram takes 10 images.');
  });
});

describe('planning a post', () => {
  it('offers only the channels the post is written for', async () => {
    const approved = { approvedRevision: 1, status: 'approved', channels: ['telegram'] };
    const { sent, desk } = await openOne(approved, {
      routes: {
        'POST /drafts/one/schedule': (body) =>
          plan('plan', String(body.scheduledAt), { draftId: 'one', channel: body.channel }),
      },
    });
    await press('To plan');
    const channels = [...dialog()!.querySelectorAll('fieldset button')];
    expect(channels.map((item) => item.textContent!.trim())).toEqual(['Telegram']);
    expect(channels[0]!.getAttribute('aria-pressed')).toBe('true');
    const time = dialog()!.querySelector<HTMLInputElement>('input[type="text"]')!;
    await type(time, '2027-10-01 15:30');
    time.dispatchEvent(new Event('blur'));
    await settle();
    await press('Add to plan');
    expect(sent('POST /drafts/one/schedule')[0]!.body).toMatchObject({ channel: 'telegram' });
    expect(Date.parse(String(sent('POST /drafts/one/schedule')[0]!.body.scheduledAt))).toBe(
      Date.UTC(2027, 9, 1, 10, 30),
    );
    expect(dialog()).toBeNull();
    expect(desk.notice.value).toBe('Post added to the plan.');
  });
});

describe('the card of a post', () => {
  const failed = {
    id: 'job',
    kind: 'card',
    provider: 'local',
    prompt: '',
    productId: 'product',
    status: 'failed',
    createdAt: '2026-09-27T00:00:00Z',
    outputAssetIds: [],
    message: 'The front photo of Nimcha could not be read.',
  };

  it('says why it failed', async () => {
    const { state, desk } = await openOne(
      {},
      {
        routes: {
          'POST /cards/render': () => {
            state.workspace = { ...state.workspace, generationJobs: [failed] };
            return failed;
          },
        },
      },
    );
    await press('Prepare image');
    expect(text()).toContain('The front photo of Nimcha could not be read.');
    expect(desk.notice.value).toBeNull();
  });

  it('cannot be asked for while the server has no renderer', async () => {
    const message = 'The server has no browser to draw cards with.';
    await openOne({}, { routes: { 'GET /cards/renderer': () => ({ isAvailable: false, message }) } });
    expect(findButton('Prepare image')!.disabled).toBe(true);
    expect(text()).toContain(message);
  });
});

describe('the acts on an open post', () => {
  it('archives it, keeps it readable and restores it', async () => {
    let current = post('one');
    await openOne(
      {},
      {
        routes: {
          'GET /drafts/one': () => current,
          'POST /drafts/one/archive': () => (current = post('one', { archivedAt: '2026-10-01T00:00:00Z' })),
          'POST /drafts/one/restore': () => (current = post('one')),
        },
      },
    );
    await choose('Actions for Post one', 'Archive');
    expect(text()).toContain('This post is archived');
    expect(field('Post caption').value).toBe('Caption one');
    expect(findButton('Save')!.disabled).toBe(true);
    await press('Restore');
    expect(text()).not.toContain('This post is archived');
    expect(findButton('Save')!.disabled).toBe(false);
  });

  it('keeps edits out of a copy until they are saved', async () => {
    await openOne();
    await type(field('Post caption'), 'Not saved yet');
    await expect(choose('Actions for Post one', 'Nothing')).rejects.toThrow('Make a copy');
    expect(text()).toContain('Save your edits to copy or archive the post.');
  });

  it('leaves for the list once it is deleted, without asking about lost edits', async () => {
    const { router } = await openOne(
      {},
      {
        routes: {
          'DELETE /drafts/one': () => new Response(null, { status: 204 }),
          'GET /drafts': (_, query) => pageOf([], query),
        },
      },
    );
    await type(field('Post caption'), 'Not saved yet');
    await choose('Actions for Post one', 'Delete…');
    await press('Delete post');
    expect(router.currentRoute.value.path).toBe('/posts');
    expect(dialog()).toBeNull();
  });

  it('says what still needs a post that cannot be deleted', async () => {
    const reason = 'A telegram plan names this post. Archive the post instead.';
    const { desk, router } = await openOne({}, { routes: { 'DELETE /drafts/one': () => problem(409, reason) } });
    await choose('Actions for Post one', 'Delete…');
    await press('Delete post');
    expect(desk.error.value).toBe(reason);
    expect(router.currentRoute.value.path).toBe('/posts/one');
  });
});

describe('the names of the controls', () => {
  it('leaves the language alone when its heading is pressed, and says which one is chosen', async () => {
    await openOne({ locale: 'en' });
    const heading = [...document.querySelectorAll('legend, label')].find((item) =>
      item.textContent!.includes('Post language'),
    ) as HTMLElement;
    heading.click();
    await settle();
    expect(findButton('English')!.getAttribute('aria-pressed')).toBe('true');
    expect(findButton('Uzbek')!.getAttribute('aria-pressed')).toBe('false');
    expect(text()).not.toContain('Unsaved');
  });

  it('describes the images in English', async () => {
    await openOne();
    expect(document.querySelector('img[alt="Image 1: front.png"]')).not.toBeNull();
    expect(document.body.innerHTML).not.toContain('Postga qo‘shilgan');
  });
});
