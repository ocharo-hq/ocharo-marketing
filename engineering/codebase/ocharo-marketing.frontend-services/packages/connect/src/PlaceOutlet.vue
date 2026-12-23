<script setup lang="ts">
import { computed } from 'vue';
import { RouterView, useRoute } from 'vue-router';

import { AppErrorBoundary } from '@wod-sdk-beta/fe/router';

import { RouteExtensions } from './RouteExtensions';
import { integrationAccess, integrationIdentityChanged } from './session';

/** Renders the open place: read-only without a session, and unmounted once another person signs in. */
defineOptions({ name: 'PlaceOutlet' });
defineSlots<{ fallback(props: { reset: () => void }): unknown }>();
const route = useRoute();
const pageKey = computed(() => RouteExtensions.pageKey(route));
</script>

<template>
  <fieldset v-if="!integrationIdentityChanged" :disabled="!integrationAccess" class="m-0 min-w-0 border-0 p-0">
    <AppErrorBoundary>
      <RouterView v-slot="{ Component }"><component :is="Component" :key="pageKey" /></RouterView>
      <template #fallback="{ reset }"><slot name="fallback" :reset="reset" /></template>
    </AppErrorBoundary>
  </fieldset>
</template>
