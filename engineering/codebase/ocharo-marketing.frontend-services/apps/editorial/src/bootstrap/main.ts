import './index.css';

import { createApp } from 'vue';
import { importMetaEnvSource } from '@wod-sdk-beta/fe/foundation/config';
import AppBoot from '@ocharomarketing/connect/AppBoot.vue';
import { startOcharoApp } from '@ocharomarketing/connect/OcharoAppStart';

import { createBlogRouter } from './BlogRouter';

const app = createApp(AppBoot, { app: 'editorial', base: import.meta.env.BASE_URL });
void startOcharoApp(app, {
  permissionNamespace: 'editorial',
  router: createBlogRouter(),
  buildTime: importMetaEnvSource(import.meta.env),
});
