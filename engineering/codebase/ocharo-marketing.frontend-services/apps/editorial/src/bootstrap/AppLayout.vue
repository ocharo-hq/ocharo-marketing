<script setup lang="ts">
import { computed, ref, watch } from 'vue';
import { CirclePlus } from 'lucide-vue-next';
import { RouterLink, useRoute } from 'vue-router';

import { Icon } from '@wod-sdk-beta/fe/foundation/icons';
import { Button } from '@wod-sdk-beta/fe/presentation/actions';
import { AppFrame } from '@wod-sdk-beta/fe/presentation/layout';

import { integrationAccess } from '@ocharomarketing/connect';
import { useErrorChannel } from '@ocharomarketing/connect/Feedback';
import NoticeBanner from '@ocharomarketing/connect/NoticeBanner.vue';
import OcharoBrand from '@ocharomarketing/connect/OcharoBrand.vue';
import PhoneNav from '@ocharomarketing/connect/PhoneNav.vue';
import PlaceOutlet from '@ocharomarketing/connect/PlaceOutlet.vue';
import SessionConnection from '@ocharomarketing/connect/SessionConnection.vue';
import { useOcharoFrame } from '@ocharomarketing/connect/UseOcharoFrame';
import { useRights } from '@ocharomarketing/connect/UseRights';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { useBlogStore } from '../application/blog';
import { editorialSection, readEditorialSection } from '../domain/shared/EditorialSections';
import EditorialNav from '../presentation/frame/EditorialNav.vue';
import { PhoneBarSections, PhoneMoreSections } from '../presentation/frame/PhoneSections';

/** Renders Editorial's places inside the frame every Ocharo app shares. */
defineOptions({ name: 'AppLayout' });
/** @internal The app's name in the frame, keyed as Desk keys it. */
const AppLabel = 'Apps menu: Editorial';
const { t } = useUiLocale();
const route = useRoute();
const store = useBlogStore();
const { editRefusal } = useRights();
useErrorChannel(store.error);
const section = computed(() => readEditorialSection(route.meta));
const { frameProps, accountOpen } = useOcharoFrame({
  app: 'editorial',
  label: AppLabel,
  trail: () => {
    const entry = editorialSection(section.value);
    return entry ? [entry.label] : [];
  },
});

/** The places mount at the first current sign-in and stay through that person's later expiries. */
const opened = ref(false);
watch(
  integrationAccess,
  (active) => {
    if (active && !opened.value) {
      opened.value = true;
      void store.loadTopics();
    }
  },
  { immediate: true },
);
</script>

<template>
  <AppFrame v-bind="frameProps" v-model:account-open="accountOpen">
    <template #brand="{ isRail }"><OcharoBrand :label="AppLabel" :is-rail="isRail" /></template>
    <template #nav="{ isRail }"><EditorialNav :current="section" :collapsed="isRail" /></template>
    <template #bar-end>
      <Button v-if="editRefusal" size="sm" is-unavailable :unavailable-label="t(editRefusal)"
        ><template #leading><Icon :icon="CirclePlus" :size="16" /></template
        ><span class="max-sm:sr-only">{{ t('New story') }}</span></Button
      >
      <RouterLink v-else-if="integrationAccess" to="/stories/new" class="btn-primary"
        ><Icon :icon="CirclePlus" :size="16" /><span class="max-sm:sr-only">{{ t('New story') }}</span></RouterLink
      >
    </template>
    <template #phone-nav>
      <PhoneNav
        :current="section"
        label="Editorial sections"
        more-label="More in Editorial"
        :bar="PhoneBarSections"
        :more="PhoneMoreSections"
      />
    </template>
    <template #notice>
      <SessionConnection />
      <NoticeBanner :message="store.notice.value" @dismiss="store.notice.value = null" />
    </template>
    <PlaceOutlet v-if="opened">
      <template #fallback="{ reset }">
        <section class="panel p-10 text-center">
          <h1 class="font-editorial text-2xl">{{ t('Unable to open this section.') }}</h1>
          <button class="btn-primary mt-5" @click="reset">{{ t('Retry') }}</button>
        </section>
      </template>
    </PlaceOutlet>
  </AppFrame>
</template>
