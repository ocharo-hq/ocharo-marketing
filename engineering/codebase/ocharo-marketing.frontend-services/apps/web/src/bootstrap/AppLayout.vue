<script setup lang="ts">
import { computed, onMounted, watch } from 'vue';
import { CirclePlus, RefreshCw } from 'lucide-vue-next';
import { useRoute } from 'vue-router';

import { Icon } from '@wod-sdk-beta/fe/foundation/icons';
import { usePolling } from '@wod-sdk-beta/fe/foundation/net';
import { Button } from '@wod-sdk-beta/fe/presentation/actions';
import { AppFrame } from '@wod-sdk-beta/fe/presentation/layout';

import { integrationAccess, integrationIdentityChanged } from '@ocharomarketing/connect';
import { useErrorChannel } from '@ocharomarketing/connect/Feedback';
import NoticeBanner from '@ocharomarketing/connect/NoticeBanner.vue';
import OcharoBrand from '@ocharomarketing/connect/OcharoBrand.vue';
import PhoneNav from '@ocharomarketing/connect/PhoneNav.vue';
import PlaceOutlet from '@ocharomarketing/connect/PlaceOutlet.vue';
import RightsButton from '@ocharomarketing/connect/RightsButton.vue';
import SessionConnection from '@ocharomarketing/connect/SessionConnection.vue';
import { useOcharoFrame } from '@ocharomarketing/connect/UseOcharoFrame';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { useMarketingWorkspace } from '../application/common';
import { useNewInquiryCount } from '../application/inquiries';
import { MarketingGroupLabels, marketingSection, readMarketingSection } from '../domain/shared/MarketingSections';
import MarketingNav from '../presentation/frame/MarketingNav.vue';
import { PhoneBarSections, PhoneMoreSections } from '../presentation/frame/PhoneSections';
import WorkspaceSkeleton from '../presentation/common/WorkspaceSkeleton.vue';

/** Renders Marketing's places inside the frame every Ocharo app shares. */
defineOptions({ name: 'AppLayout' });
/** @internal The app's name in the frame. */
const AppLabel = 'Marketing';
/** @internal How often the unfinished jobs are read again (ms). */
const JobReadMs = 1_600;
const { t } = useUiLocale();
const route = useRoute();
const desk = useMarketingWorkspace();
useErrorChannel(desk.error);
const workspace = desk.workspace;
const section = computed(() => readMarketingSection(route.meta));
/** The nav's draft badge; another person must not read the earlier one's count. */
const draftCount = computed(() => {
  if (integrationIdentityChanged.value || !workspace.value) return 0;
  return workspace.value.totals?.drafts ?? workspace.value.drafts.length;
});
/** The enquiries nobody answered. */
const newInquiryCount = useNewInquiryCount(() => integrationAccess.value && !integrationIdentityChanged.value);
/** The sections behind the phone's More, Enquiries with how many nobody answered. */
const phoneMore = computed(() =>
  PhoneMoreSections.map((entry) =>
    entry.id === 'inquiries' ? { ...entry, newCount: newInquiryCount.value ?? 0 } : entry,
  ),
);
const { frameProps, accountOpen } = useOcharoFrame({
  app: 'marketing',
  label: AppLabel,
  trail: () => {
    const entry = marketingSection(section.value);
    return entry ? [MarketingGroupLabels[entry.group], entry.label] : [];
  },
  isBusy: () => desk.busy.value !== null,
});

const polling = usePolling((signal) => desk.pollJobs(signal), { intervalMs: JobReadMs, refreshOnResume: false });
/** Reads only unfinished jobs, so nothing on a page is read again under its unsaved edits. */
watch(
  () => integrationAccess.value && Boolean(desk.pendingJobs.value),
  (isDue) => (isDue ? polling.resume() : polling.pause()),
  { immediate: true },
);
onMounted(() => {
  watch(integrationAccess, (active) => void (active && !workspace.value && desk.refresh()), { immediate: true });
});
</script>

<template>
  <AppFrame v-bind="frameProps" v-model:account-open="accountOpen">
    <template #brand="{ isRail }"><OcharoBrand :label="AppLabel" :is-rail="isRail" /></template>
    <template #nav="{ isRail }">
      <MarketingNav
        :current="section"
        :collapsed="isRail"
        :draft-count="draftCount"
        :new-inquiry-count="newInquiryCount ?? 0"
      />
    </template>
    <template #bar-end>
      <Button
        variant="ghost"
        size="sm"
        class="min-h-11 min-w-11 lg:min-h-0 lg:min-w-0"
        :aria-label="t('Refresh status')"
        :is-disabled="!integrationAccess || desk.busy.value !== null || desk.loading.value"
        :is-loading="desk.loading.value"
        @click="desk.refresh()"
        ><Icon :icon="RefreshCw" :size="16" /><span class="max-lg:sr-only">{{ t('Refresh') }}</span></Button
      >
      <RightsButton
        needs="edit"
        size="sm"
        class="min-h-11 min-w-11 lg:min-h-0 lg:min-w-0"
        :is-disabled="!integrationAccess"
        @click="desk.navigate('/posts/new')"
        ><Icon :icon="CirclePlus" :size="16" /><span class="max-sm:sr-only">{{ t('New post') }}</span></RightsButton
      >
    </template>
    <template #phone-nav>
      <PhoneNav
        :current="section"
        label="Marketing sections"
        more-label="More in Marketing"
        :bar="PhoneBarSections"
        :more="phoneMore"
      />
    </template>
    <template #notice>
      <SessionConnection />
      <NoticeBanner :message="desk.notice.value" @dismiss="desk.notice.value = null" />
    </template>
    <WorkspaceSkeleton v-if="desk.loading.value && !workspace" :path="route.path" />
    <p v-if="integrationAccess && !workspace && !desk.loading.value" class="query-label" role="status">
      {{ t(desk.refusal.value ?? 'Unable to connect to the workspace.') }}
    </p>
    <PlaceOutlet v-if="workspace">
      <template #fallback="{ reset }">
        <section class="rounded-2xl border border-border bg-card p-10 text-center">
          <h1 class="font-editorial text-2xl">{{ t('Unable to open this section.') }}</h1>
          <p class="mt-4 text-sm text-muted-foreground">{{ t('Your data is preserved. Try again.') }}</p>
          <Button class="mt-5" @click="reset">{{ t('Retry') }}</Button>
        </section>
      </template>
    </PlaceOutlet>
  </AppFrame>
</template>
