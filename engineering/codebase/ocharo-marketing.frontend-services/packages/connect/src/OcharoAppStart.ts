import type { App } from 'vue';
import type { Router } from 'vue-router';

import { feedbackSessionExpiry } from '@wod-sdk-beta/fe/feedback';
import type { ConfigSource } from '@wod-sdk-beta/fe/foundation/config';

import { feedbackBus } from './Feedback';
import { loadOcharoApps, ocharoAppsPlugin, reportOcharoAppsStartup } from './OcharoAppsConfig';
import { configureIntegration, initializeIntegration, subscribeIntegrationExpired } from './session';

/** Defines what an app decides about its own start. */
export interface OcharoAppStart {
  /** The name Identity grants the app's permissions under, as in `marketing:edit`. */
  readonly permissionNamespace: string;
  readonly router: Router;
  /** The addresses the build knows; only the app's own module can read its `import.meta.env`. */
  readonly buildTime: ConfigSource;
}

/** Starts a signed-in app: reads the session and the app links, then mounts, or leaves for the first sign-in. */
export async function startOcharoApp(app: App, { permissionNamespace, router, buildTime }: OcharoAppStart) {
  configureIntegration({ permissionNamespace });
  // An expired sign-in shows one neutral notice; the page and its edits stay for the same person's next sign-in.
  subscribeIntegrationExpired(feedbackSessionExpiry(feedbackBus));
  app.use(router);
  const [links, isStaying] = await Promise.all([
    loadOcharoApps(buildTime),
    router.isReady().then(() => initializeIntegration()),
  ]);
  if (!isStaying) return;
  app.use(ocharoAppsPlugin(links));
  app.mount('#root');
  // The feedback host subscribes as the app mounts, so startup problems are reported once it is up.
  reportOcharoAppsStartup(links);
}
