<script setup lang="ts">
import { onMounted, onScopeDispose, ref } from 'vue';
import { SplashScreen } from '@wod-sdk-beta/fe/presentation/feedback';
import { useUiLocale } from './UseUiLocale';

/** Takes over the static splash in `index.html` as the app mounts, fills its bar, then lifts. */
defineOptions({ name: 'BootSplash' });
const props = withDefaults(
  defineProps<{
    /** The app's base path, which serves the wordmark files from its `public/`. */
    base?: string;
  }>(),
  { base: '/' },
);
/** The boot stages the bar reports: the static twin holds at `Scripts`; a mounted app is `Ready`. */
const BootProgress = { Scripts: 35, Ready: 100 } as const;
/** Lets the bar's width transition finish before the splash fades. */
const SettleMs = 300;
const { t } = useUiLocale();
const progress = ref<number>(BootProgress.Scripts);
const isOpen = ref(true);
let frame: number | undefined;
let timer: ReturnType<typeof setTimeout> | undefined;
onMounted(() => {
  // One frame at the twin's stage first, so the bar grows from where the static page left it.
  frame = requestAnimationFrame(() => {
    progress.value = BootProgress.Ready;
    timer = setTimeout(() => {
      isOpen.value = false;
    }, SettleMs);
  });
});
onScopeDispose(() => {
  if (frame !== undefined) cancelAnimationFrame(frame);
  clearTimeout(timer);
});
</script>

<template>
  <SplashScreen :is-open="isOpen" :value="progress" is-overlay :label="t('Loading…')">
    <template #logo>
      <img
        class="boot-splash-wordmark boot-splash-wordmark-ink"
        :src="`${props.base}ocharo-wordmark-ink.svg`"
        alt="Ocharo"
        width="106"
        height="40"
      />
      <img
        class="boot-splash-wordmark boot-splash-wordmark-reverse"
        :src="`${props.base}ocharo-wordmark-reverse.svg`"
        alt="Ocharo"
        width="106"
        height="40"
      />
    </template>
  </SplashScreen>
</template>
