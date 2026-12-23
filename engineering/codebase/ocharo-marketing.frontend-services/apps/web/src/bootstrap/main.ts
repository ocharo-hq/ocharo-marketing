import './index.css';

import { createApp } from 'vue';
import { importMetaEnvSource } from '@wod-sdk-beta/fe/foundation/config';
import AppBoot from '@ocharomarketing/connect/AppBoot.vue';
import { startOcharoApp } from '@ocharomarketing/connect/OcharoAppStart';

import { createMarketingWorkspace, MarketingWorkspaceKey } from '../application/common';
import { createMarketingRouter } from './MarketingRouter';

const router = createMarketingRouter();
const app = createApp(AppBoot, { app: 'marketing', base: import.meta.env.BASE_URL });
app.provide(
  MarketingWorkspaceKey,
  createMarketingWorkspace((path) => void router.push(path)),
);
void startOcharoApp(app, {
  permissionNamespace: 'marketing',
  router,
  buildTime: importMetaEnvSource(import.meta.env),
});
