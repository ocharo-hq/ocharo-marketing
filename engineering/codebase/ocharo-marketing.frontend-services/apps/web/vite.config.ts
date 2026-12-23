import { ocharoViteConfig } from '../../tooling/OcharoViteConfig';

// `/api` carries the Identity session routes too, so the BFF builds its callback on this origin.
export default ocharoViteConfig({
  app: 'marketing',
  base: '/',
  port: 8358,
  apiTarget: 'https://localhost:8276',
  proxyPaths: ['/api'],
});
