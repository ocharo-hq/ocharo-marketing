import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

const signedIn = {
  isAuthenticated: true,
  person: { sub: 'operator-1', name: null, picture: null, email: null, phoneNumber: null },
  organization: { id: 'org-1' },
  permissions: ['marketing:edit'],
  csrfToken: 'token',
  expiresAt: '2026-11-04T08:00:00Z',
};
const answers = (data: unknown) => Response.json({ data });
const PollMs = 30_000;
let fetcher: ReturnType<typeof vi.fn<typeof fetch>>;
let wrapper: VueWrapper | undefined;

beforeEach(() => {
  vi.resetModules();
  vi.useFakeTimers();
  fetcher = vi.fn<typeof fetch>();
  vi.stubGlobal('fetch', fetcher);
});
afterEach(() => {
  wrapper?.unmount();
  vi.useRealTimers();
  vi.unstubAllGlobals();
});

/** Mounts the panel after the first session read, as startup does. */
async function render() {
  const session = await import('../src/session');
  const { default: SessionConnection } = await import('../src/SessionConnection.vue');
  session.configureIntegration({ permissionNamespace: 'marketing' });
  await session.refreshIntegration();
  wrapper = mount(SessionConnection);
  return session;
}
async function poll() {
  await vi.advanceTimersByTimeAsync(PollMs);
  await flushPromises();
}

describe('session connection', () => {
  it('keeps a signed-in session through one unavailable read, says so, and recovers by itself', async () => {
    fetcher.mockResolvedValueOnce(answers(signedIn));
    const session = await render();
    const expired = vi.fn();
    session.subscribeIntegrationExpired(expired);
    expect(wrapper!.find('section').exists()).toBe(false);

    fetcher.mockRejectedValueOnce(new TypeError('Failed to fetch'));
    await poll();
    expect(session.integrationAccess.value).toBe(true);
    expect(session.integrationSession.value?.canEdit).toBe(true);
    expect(wrapper!.get('[role="alert"]').text()).toContain('Connection status is unavailable');

    fetcher.mockResolvedValueOnce(new Response(null, { status: 204 }));
    await session.integrationFetch('/api/drafts', { method: 'POST' });
    expect(new Headers(fetcher.mock.lastCall![1]?.headers).get('X-Csrf-Token')).toBe('token');

    fetcher.mockResolvedValueOnce(answers(signedIn));
    await poll();
    expect(session.integrationAccess.value).toBe(true);
    expect(wrapper!.find('section').exists()).toBe(false);
    expect(expired).not.toHaveBeenCalled();
  });

  it.each([
    ['a signed-out answer', () => answers({ isAuthenticated: false })],
    ['a 401', () => new Response(null, { status: 401 })],
  ])('ends the session on %s and stops polling', async (_case, respond) => {
    fetcher.mockResolvedValueOnce(answers(signedIn));
    const session = await render();
    fetcher.mockResolvedValueOnce(respond());
    await poll();
    expect(session.integrationAccess.value).toBe(false);
    expect(wrapper!.text()).toContain('Reconnect to Ocharo');
    const reads = fetcher.mock.calls.length;
    await poll();
    expect(fetcher).toHaveBeenCalledTimes(reads);
  });

  it('keeps asking after a first read that did not answer', async () => {
    fetcher.mockRejectedValueOnce(new TypeError('Failed to fetch'));
    const session = await render();
    expect(session.integrationSession.value).toBeNull();
    fetcher.mockResolvedValueOnce(answers(signedIn));
    await poll();
    expect(session.integrationAccess.value).toBe(true);
  });
});
