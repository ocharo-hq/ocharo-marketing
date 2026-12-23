<script setup lang="ts">
import AppRoot from './AppRoot.vue';
import BootSplash from './BootSplash.vue';
import type { OcharoAppKey } from './OcharoApps';

/** Defines props for an app's first mount. */
interface AppBootProps {
  /** The key among the Ocharo apps. */
  readonly app: OcharoAppKey;
  /** The path the app is served under, with both slashes. */
  readonly base: string;
}

/** Mounts the app beneath the first-load splash, which replaces the static twin in `index.html`, then lifts. */
defineOptions({ name: 'AppBoot' });
const props = defineProps<AppBootProps>();
</script>

<template>
  <AppRoot :app="props.app" />
  <BootSplash :base="props.base" />
</template>
