import type { OcharoAppKey } from './OcharoApps';

/** Names the `localStorage` key an app's colour mode lives under. */
export function themeStorageKey(app: OcharoAppKey): string {
  return `ocharo.${app}.theme`;
}
