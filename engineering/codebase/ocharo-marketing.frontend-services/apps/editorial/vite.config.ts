import { ocharoViteConfig } from '../../tooling/OcharoViteConfig';

// The API host also renders the public site and the previews the Studio links to.
export default ocharoViteConfig({
  app: 'editorial',
  base: '/studio/',
  port: 8284,
  apiTarget: 'https://localhost:8280',
  proxyPaths: [
    '^/$',
    '/api',
    '/preview',
    '/media',
    '/journal',
    '/topics',
    '/site.css',
    '/feed.xml',
    '/atlas',
    '/wear',
    '/catalogue',
    '/uz',
    '/ru',
    '/sitemap.xml',
    '/robots.txt',
  ],
});
