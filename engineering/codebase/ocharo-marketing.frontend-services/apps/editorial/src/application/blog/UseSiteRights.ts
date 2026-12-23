import { useRights } from '@ocharomarketing/connect/UseRights';

/** Provides access to what the signed-in person may not do to the stories and the site. */
export function useSiteRights() {
  return useRights('Only people with approval access can publish, or change what is on the site.');
}
