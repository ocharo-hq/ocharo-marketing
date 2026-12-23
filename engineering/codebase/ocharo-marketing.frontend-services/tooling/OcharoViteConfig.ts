import { readFileSync } from 'node:fs';
import { Agent } from 'node:https';
import { fileURLToPath } from 'node:url';
import tailwindcss from '@tailwindcss/vite';
import vue from '@vitejs/plugin-vue';
import { defineConfig, type Plugin, type ProxyOptions } from 'vite';
import mkcert from 'vite-plugin-mkcert';

import { colorModeScript } from '@wod-sdk-beta/fe/foundation/primitives';

import type { OcharoAppKey } from '../packages/connect/src/OcharoApps';
import { themeStorageKey } from '../packages/connect/src/ThemeStorageKey';
import { proxyUnavailable } from './ProxyProblem';

/** @internal The icons, wordmarks and first-paint stylesheet every Ocharo app serves from its base. */
const PublicDirectory = fileURLToPath(new URL('../packages/connect/public/', import.meta.url));

/** @internal The page every Ocharo app starts from, with the splash it shows before any script runs. */
const PageShellPath = fileURLToPath(new URL('../packages/connect/AppShell.html', import.meta.url));

/** Defines what one Ocharo app's Vite configuration decides for itself. */
export interface OcharoViteOptions {
  /** The key among the Ocharo apps; it names the stored colour mode. */
  readonly app: OcharoAppKey;
  /** The path the app is served under, with both slashes. */
  readonly base: string;
  /** The development server's HTTPS port. */
  readonly port: number;
  /** The local API host; `VITE_API_TARGET` overrides it. */
  readonly apiTarget: string;
  /** The paths the development server hands to the API host. */
  readonly proxyPaths: readonly string[];
}

/** @internal Serves and emits `theme.js`, the SDK's pre-paint colour script, at the app's base. */
function themeScript(app: OcharoAppKey, base: string): Plugin {
  const source = colorModeScript({ storageKey: themeStorageKey(app) });
  return {
    name: 'ocharo-theme-script',
    configureServer(server) {
      server.middlewares.use(`${base}theme.js`, (_request, response) => {
        response.setHeader('Content-Type', 'text/javascript');
        response.end(source);
      });
    },
    generateBundle() {
      this.emitFile({ type: 'asset', fileName: 'theme.js', source });
    },
  };
}

/** @internal Matches the title of a page. */
const TitleRegex = /<title>.*<\/title>/;

/** @internal Puts the app's title into the page shell the Ocharo apps share. */
function pageShell(): Plugin {
  return {
    name: 'ocharo-page-shell',
    transformIndexHtml: {
      order: 'pre',
      handler(page) {
        const title = TitleRegex.exec(page)?.[0];
        if (!title) throw new Error('The app names no title in its index.html.');
        return readFileSync(PageShellPath, 'utf8').replace(TitleRegex, () => title);
      },
    },
  };
}

/** @internal Reads the operator's own certificate pair, or nothing when neither path is set. */
function ownCertificate(): { cert: Buffer; key: Buffer } | undefined {
  const { OCHARO_TLS_CERT: cert, OCHARO_TLS_KEY: key } = process.env;
  if (Boolean(cert) !== Boolean(key)) throw new Error('Provide both OCHARO_TLS_CERT and OCHARO_TLS_KEY.');
  return cert && key ? { cert: readFileSync(cert), key: readFileSync(key) } : undefined;
}

/** @internal Proxies one path to a verified HTTPS API host, keeping this origin for the session cookie. */
function apiProxy(target: string, authority: string | undefined): ProxyOptions {
  if (new URL(target).protocol !== 'https:') throw new Error('The development API target must use HTTPS.');
  return {
    target,
    changeOrigin: false,
    secure: true,
    configure: (proxy) => {
      proxy.on('error', proxyUnavailable);
    },
    ...(authority ? { agent: new Agent({ ca: readFileSync(authority) }) } : {}),
  };
}

/** Builds one Ocharo app's Vite configuration. */
export function ocharoViteConfig(options: OcharoViteOptions) {
  return defineConfig(({ command }) => {
    const isServing = command === 'serve';
    const tls = isServing ? ownCertificate() : undefined;
    const version = process.env.APP_VERSION;
    const proxy = apiProxy(
      process.env.VITE_API_TARGET ?? options.apiTarget,
      isServing ? process.env.VITE_API_CA_PATH : undefined,
    );

    return {
      define: { __APP_VERSION__: JSON.stringify(version && version !== '0.0.0' ? version : 'dev') },
      base: options.base,
      publicDir: PublicDirectory,
      plugins: [
        vue(),
        tailwindcss(),
        pageShell(),
        themeScript(options.app, options.base),
        ...(isServing && !tls ? [mkcert()] : []),
      ],
      build: { outDir: 'dist', emptyOutDir: true, target: 'es2022' },
      server: {
        host: 'localhost',
        port: options.port,
        strictPort: true,
        https: tls ?? {},
        proxy: Object.fromEntries(options.proxyPaths.map((path) => [path, { ...proxy }])),
      },
    };
  });
}
