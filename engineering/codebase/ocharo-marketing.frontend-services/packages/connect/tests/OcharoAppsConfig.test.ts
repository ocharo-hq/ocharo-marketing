import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { mount } from '@vue/test-utils';
import { defineComponent, h } from 'vue';
import { ConfigError, importMetaEnvSource, staticSource } from '@wod-sdk-beta/fe/foundation/config';
import { feedbackBus } from '../src/Feedback';
import { ocharoApps } from '../src/OcharoApps';
import {
  LocalAddresses,
  OcharoAppsProblem,
  loadOcharoApps,
  ocharoAppsPlugin,
  reportOcharoAppsStartup,
  resolveOcharoAppsConfig,
  runtimeConfigSource,
  useOcharoAppSwitcherItems,
  useOcharoApps,
} from '../src/OcharoAppsConfig';

/** The app side of the seam: only an app module can hand its `import.meta.env` over. */
const buildTime = () => importMetaEnvSource(import.meta.env);

/** Answers `/api/runtime-config` with `body`, and records every request. */
function serveRuntimeConfig(body: unknown | (() => Promise<Response>)) {
  const fetch = vi
    .fn()
    .mockImplementation(() =>
      typeof body === 'function' ? (body as () => Promise<Response>)() : Promise.resolve(Response.json(body)),
    );
  vi.stubGlobal('fetch', fetch);
  return fetch;
}

/** Reads the seam's composables inside a component, with or without the startup plugin. */
function withLinks(plugin?: ReturnType<typeof ocharoAppsPlugin>) {
  let result:
    | {
        apps: ReturnType<typeof useOcharoApps>;
        tiles: ReturnType<typeof useOcharoAppSwitcherItems>['value'];
      }
    | undefined;
  const probe = defineComponent({
    setup() {
      result = { apps: useOcharoApps(), tiles: useOcharoAppSwitcherItems().value };
      return () => h('div');
    },
  });
  mount(probe, { global: { plugins: plugin ? [plugin] : [] } }).unmount();
  return result!;
}

afterEach(() => {
  vi.unstubAllGlobals();
  vi.unstubAllEnvs();
});

describe('Ocharo app addresses', () => {
  it('has no address of its own for an app nobody configured', () => {
    expect(Object.values(resolveOcharoAppsConfig([])).filter(Boolean)).toEqual([]);
  });

  it('lets a runtime value override the build-time value of the same key', () => {
    const config = resolveOcharoAppsConfig([
      runtimeConfigSource({ OCHARO_DESK_URL: 'https://desk.example.test/' }),
      staticSource({
        VITE_OCHARO_DESK_URL: 'https://build.example.test/',
        VITE_OCHARO_BLOG_URL: 'https://blog.example.test/',
      }),
    ]);

    expect(config.OCHARO_DESK_URL).toBe('https://desk.example.test/');
    expect(config.OCHARO_BLOG_URL).toBe('https://blog.example.test/');
    expect(config.OCHARO_CATALOGUE_URL).toBeUndefined();
  });

  it('reads the VITE_OCHARO_* build variables the app hands over', () => {
    vi.stubEnv('VITE_OCHARO_WEAR_URL', 'https://wear.example.test/');

    const config = resolveOcharoAppsConfig([buildTime()]);

    expect(config.OCHARO_WEAR_URL).toBe('https://wear.example.test/');
  });

  it('rejects a malformed runtime value instead of falling back to the build-time one', () => {
    const resolve = () =>
      resolveOcharoAppsConfig([
        runtimeConfigSource({ OCHARO_DESK_URL: 'not a link' }),
        staticSource({ VITE_OCHARO_DESK_URL: 'https://build.example.test/' }),
      ]);

    expect(resolve).toThrow(ConfigError);
    try {
      resolve();
    } catch (error) {
      expect((error as ConfigError).issues).toEqual([
        expect.objectContaining({ key: 'OCHARO_DESK_URL', lookupKey: 'VITE_OCHARO_DESK_URL', reason: 'invalid' }),
      ]);
    }
  });

  it('keeps the menu to plain HTTPS links even when a configured value is a well-formed URL', () => {
    const config = resolveOcharoAppsConfig([
      runtimeConfigSource({
        OCHARO_DESK_URL: 'https://desk.example.test/',
        OCHARO_STUDIO_URL: 'http://studio.example.test/',
        OCHARO_BRAND_URL: 'https://brand.example.test/?token=x',
      }),
    ]);
    const keys = ocharoApps({
      studio: config.OCHARO_STUDIO_URL,
      brand: config.OCHARO_BRAND_URL,
      desk: config.OCHARO_DESK_URL,
    }).map((app) => app.key);

    expect(keys).toEqual(['desk']);
  });

  it('lists the same apps, label keys and summaries as Desk, in Desk’s order', () => {
    const apps = ocharoApps(
      Object.fromEntries(
        ['desk', 'catalogue', 'studio', 'marketing', 'editorial', 'brand', 'events', 'atlas', 'wear', 'blog'].map(
          (key) => [key, `https://${key}.example.test/`],
        ),
      ),
    );

    expect(apps.map(({ key, label, summary, kind }) => [key, label, summary, kind])).toEqual([
      ['desk', 'Desk', 'Events, sourcing and products', 'workspace'],
      ['catalogue', 'Catalogue', 'Products, prices and editions', 'workspace'],
      ['studio', 'Studio', 'Garments and fabric', 'workspace'],
      ['marketing', 'Marketing', 'Posts and leads', 'workspace'],
      ['editorial', 'Apps menu: Editorial', 'Apps menu: Blog stories', 'workspace'],
      ['brand', 'Brand', 'Logo and brand guide', 'workspace'],
      ['events', 'Events', 'Trade events and deadlines', 'workspace'],
      ['atlas', 'Atlas', 'Public site', 'public-site'],
      ['wear', 'Wear', 'Public site', 'public-site'],
      ['blog', 'Blog', 'Public site', 'public-site'],
    ]);
  });
});

describe('app menu wording', () => {
  it('names Editorial and its stories in plain words', () => {
    const tile = withLinks().tiles.find((item) => item.key === 'editorial');
    expect(tile).toMatchObject({ label: 'Editorial', description: 'Blog stories' });
  });
});

describe('a production build', () => {
  beforeEach(() => vi.stubEnv('DEV', false));

  it('links to no localhost address when the host serves none, not even on this machine', async () => {
    serveRuntimeConfig({});

    const startup = await loadOcharoApps(buildTime());

    expect(window.location.hostname).toBe('localhost');
    expect(startup).toEqual({ addresses: {}, problems: [] });
    expect(withLinks(ocharoAppsPlugin(startup))).toEqual({ apps: [], tiles: [] });
    expect(withLinks()).toEqual({ apps: [], tiles: [] });
  });

  it('leaves every app without an address out of the menu', async () => {
    serveRuntimeConfig({ OCHARO_DESK_URL: 'https://desk.example.test/', OCHARO_ATLAS_URL: '' });

    const startup = await loadOcharoApps(buildTime());

    expect(startup.addresses).toEqual({ desk: 'https://desk.example.test/' });
    expect(withLinks(ocharoAppsPlugin(startup)).apps.map((app) => app.key)).toEqual(['desk']);
  });

  it('leaves the menu empty when the settings cannot be read', async () => {
    serveRuntimeConfig(() => Promise.reject(new TypeError('offline')));

    const startup = await loadOcharoApps(buildTime());

    expect(startup.addresses).toEqual({});
    expect(startup.problems.map((problem) => problem.message)).toEqual([OcharoAppsProblem.Unavailable]);
    expect(withLinks().apps).toEqual([]);
  });
});

describe('startup resolution', () => {
  it('reads the public settings once, anonymously, and applies them ahead of the build values and the local ones', async () => {
    const fetch = serveRuntimeConfig({ OCHARO_DESK_URL: 'https://desk.example.test/', UNRELATED: 'ignored' });
    vi.stubEnv('VITE_OCHARO_DESK_URL', 'https://build.example.test/');

    const startup = await loadOcharoApps(buildTime());

    expect(fetch).toHaveBeenCalledTimes(1);
    expect(fetch).toHaveBeenCalledWith(
      '/api/runtime-config',
      expect.objectContaining({ method: 'GET', credentials: 'omit' }),
    );
    expect(startup.problems).toEqual([]);
    expect(startup.addresses).toMatchObject({
      desk: 'https://desk.example.test/',
      catalogue: LocalAddresses.OCHARO_CATALOGUE_URL,
    });
    expect(ocharoApps(startup.addresses)).toHaveLength(10);
  });

  it.each([
    ['offline', () => Promise.reject(new TypeError('offline'))],
    ['server error', () => Promise.resolve(Response.json({ title: 'Unavailable' }, { status: 503 }))],
    ['sign-in required', () => Promise.resolve(Response.json({ title: 'Sign in' }, { status: 401 }))],
    [
      'HTML fallback',
      () => Promise.resolve(new Response('<html></html>', { headers: { 'Content-Type': 'text/html' } })),
    ],
    ['non-object body', () => Promise.resolve(Response.json(['https://desk.example.test/']))],
  ])('continues with the build-time values and reports an unreadable response (%s)', async (_label, respond) => {
    serveRuntimeConfig(respond);
    vi.stubEnv('VITE_OCHARO_DESK_URL', 'https://build.example.test/');

    const startup = await loadOcharoApps(buildTime());

    expect(startup.addresses.desk).toBe('https://build.example.test/');
    expect(startup.problems.map((problem) => problem.message)).toEqual([OcharoAppsProblem.Unavailable]);
  });

  it('leaves out an app whose served value is malformed and reports it, keeping every other address', async () => {
    serveRuntimeConfig({
      OCHARO_DESK_URL: 'not a link',
      OCHARO_ATLAS_URL: 42,
      OCHARO_BLOG_URL: 'https://blog.example.test/',
    });
    vi.stubEnv('VITE_OCHARO_DESK_URL', 'https://build.example.test/');

    const startup = await loadOcharoApps(buildTime());

    expect(startup.addresses.desk).toBeUndefined();
    expect(startup.addresses.atlas).toBeUndefined();
    expect(startup.addresses.blog).toBe('https://blog.example.test/');
    expect(startup.addresses.catalogue).toBe(LocalAddresses.OCHARO_CATALOGUE_URL);
    expect(startup.problems.map((problem) => problem.message)).toEqual([OcharoAppsProblem.Rejected]);
    expect(startup.problems[0]?.detail).toContain('VITE_OCHARO_DESK_URL');
  });

  it('reports each problem once through the app feedback, without blocking', () => {
    const notify = vi.spyOn(feedbackBus, 'notify');
    const warn = vi.spyOn(console, 'warn').mockImplementation(() => undefined);

    reportOcharoAppsStartup({
      addresses: {},
      problems: [{ message: OcharoAppsProblem.Unavailable, detail: 'GET /api/runtime-config failed: timeout.' }],
    });

    expect(notify).toHaveBeenCalledTimes(1);
    expect(notify).toHaveBeenCalledWith(
      expect.objectContaining({
        tone: 'danger',
        description: 'Ocharo app links could not be loaded, so some apps may be missing from the app menu.',
      }),
    );
    expect(warn).toHaveBeenCalledWith(expect.stringContaining('timeout'));
  });

  it('hands the startup links to every component, and development’s own where startup provided none', async () => {
    serveRuntimeConfig({ OCHARO_DESK_URL: 'https://desk.example.test/' });
    const provided = withLinks(ocharoAppsPlugin(await loadOcharoApps(buildTime())));
    const fallback = withLinks();

    expect(provided.apps.find((app) => app.key === 'desk')?.url).toBe('https://desk.example.test/');
    expect(fallback.apps.find((app) => app.key === 'desk')?.url).toBe(LocalAddresses.OCHARO_DESK_URL);
  });
});
