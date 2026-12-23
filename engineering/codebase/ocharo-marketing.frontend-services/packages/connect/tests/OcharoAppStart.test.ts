import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { createApp, h } from 'vue';
import { createMemoryHistory, createRouter } from 'vue-router';

import { staticSource } from '@wod-sdk-beta/fe/foundation/config';

import { startOcharoApp } from '../src/OcharoAppStart';
import { integrationSession } from '../src/session';

/** What the session route answers. */
let session: Record<string, unknown>;

beforeEach(() => {
  document.body.innerHTML = '<div id="root">Splash</div>';
  vi.stubGlobal('fetch', async (input: RequestInfo | URL) =>
    Response.json(String(input) === '/api/identity/session' ? { data: session } : {}),
  );
});

afterEach(() => {
  vi.unstubAllGlobals();
  document.body.innerHTML = '';
});

/** Starts an app of one page. */
async function start() {
  const page = () => h('p', 'Page');
  const router = createRouter({ history: createMemoryHistory(), routes: [{ path: '/', component: page }] });
  const app = createApp(page);
  await startOcharoApp(app, { permissionNamespace: 'marketing', router, buildTime: staticSource({}) });
  return app;
}

describe('the start of an app', () => {
  it('leaves for the first sign-in with the splash still up', async () => {
    const leave = vi.spyOn(window.location, 'assign').mockImplementation(() => {});
    session = { isAuthenticated: false };
    await start();
    expect(leave).toHaveBeenCalledExactlyOnceWith('/api/identity/sign-in?returnUrl=%2F');
    expect(document.querySelector('#root')?.textContent).toBe('Splash');
  });

  it('mounts for a signed-in person, whose rights it reads under the app’s own name', async () => {
    session = {
      isAuthenticated: true,
      person: { sub: 'operator-1' },
      permissions: ['marketing:edit', 'editorial:approve'],
      csrfToken: 'csrf-token',
    };
    const app = await start();
    expect(document.querySelector('#root')?.textContent).toBe('Page');
    expect(integrationSession.value).toMatchObject({ active: true, canEdit: true, canApprove: false });
    app.unmount();
  });
});
