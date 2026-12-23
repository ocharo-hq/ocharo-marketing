import type { RouteLocationNormalized } from 'vue-router';

/** Extends a route location with the page it shows. */
export const RouteExtensions = {
  /** Resolves what names the open page: its path and query, as a hash only moves within the page. */
  pageKey(route: Pick<RouteLocationNormalized, 'fullPath'>): string {
    const hash = route.fullPath.indexOf('#');
    return hash < 0 ? route.fullPath : route.fullPath.slice(0, hash);
  },
} as const;
