<script setup lang="ts">
import { computed, onMounted, ref, useTemplateRef } from 'vue';
import { Button } from '@wod-sdk-beta/fe/presentation/actions';
import { DataRegion } from '@wod-sdk-beta/fe/presentation/feedback';
import RightsButton from '@ocharomarketing/connect/RightsButton.vue';
import SaveConflictAlert from '@ocharomarketing/connect/SaveConflictAlert.vue';
import UnsavedChangesGuard from '@ocharomarketing/connect/UnsavedChangesGuard.vue';
import { useRights } from '@ocharomarketing/connect/UseRights';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { useAutomationSettings } from '../../application/automation';
import { providePageEdits, useMarketingWorkspace } from '../../application/common';
import type { AutomationRunModel, AutomationSettingsModel } from '../../domain/marketing';
import AutomaticModePanel from './components/AutomaticModePanel.vue';
import BlogStoriesPanel from './components/BlogStoriesPanel.vue';
import BulkDraftsPanel from './components/BulkDraftsPanel.vue';
import CaptionTemplatesPanel from './components/CaptionTemplatesPanel.vue';
import CataloguePanel from './components/CataloguePanel.vue';
import PostingSlotsPanel from './components/PostingSlotsPanel.vue';
import { SettingsApproversOnly } from './SettingsApproversOnly';

/** @internal The name of each setting another save can change. */
const FieldLabels: Readonly<Partial<Record<string, string>>> = {
  slots: 'posting slots',
  draftNewCatalogueProducts: 'drafts for new products',
  defaultPresetId: 'default card',
  defaultChannels: 'default channels',
  defaultLocale: 'default language',
  captionTemplates: 'caption templates',
  autoSyncHours: 'catalogue refresh interval',
  autoFillDays: 'days to schedule ahead',
} satisfies Partial<Record<keyof AutomationSettingsModel, string>>;

/** Renders the catalogue refresh, bulk drafts, posting rhythm and Blog posts in one place. */
defineOptions({ name: 'AutomationPage' });
const { t } = useUiLocale();
const desk = useMarketingWorkspace();
const settings = useAutomationSettings();
const { form, saved, isDirty, isSaving, isLoading, failure, conflict, conflictFields, overlaps, doubles } = settings;
const { approvalRefusal } = useRights(SettingsApproversOnly);
const run = ref<AutomationRunModel | null>(null);
const hasRunFailed = ref(false);
const guard = useTemplateRef<InstanceType<typeof UnsavedChangesGuard>>('guard');
const hasPanelEdits = providePageEdits(() => guard.value?.confirmDiscard() ?? Promise.resolve(false));
/** The card a Blog story's draft starts from. */
const storyPresetId = computed(() => saved.value?.defaultPresetId ?? desk.workspace.value?.presets[0]?.id ?? '');
/** Names the settings an operator knows by a word. */
const named = (fields: readonly string[]) => fields.flatMap((field) => FieldLabels[field] ?? []);
onMounted(() => {
  void settings.load();
  void loadRun();
});

/** Reads how the last unattended passes went. */
async function loadRun() {
  const result = await desk.getAutomationStatus();
  hasRunFailed.value = !result.ok;
  if (result.ok) run.value = result.value;
}
</script>

<template>
  <div class="space-y-6">
    <div>
      <p class="text-xs uppercase tracking-widest text-primary">{{ t('Automation') }}</p>
      <h1 class="mt-2 font-editorial text-3xl">{{ t('Post flow') }}</h1>
      <p class="mt-3 max-w-3xl text-sm text-muted-foreground">
        {{
          t(
            'Import catalogue products, create post drafts in one click and place approved posts into weekly slots. Scheduling creates a plan only; delivery needs a verified account and separate queue authorization.',
          )
        }}
      </p>
    </div>
    <CataloguePanel v-model:form="form" @synced="loadRun" />
    <DataRegion
      :is-first-load="form === null && failure === null"
      :is-refreshing="isLoading && form !== null"
      :error="failure === null ? null : { message: failure }"
      :has-data="form !== null"
      :unavailable-title="t('Automation settings are unavailable right now.')"
      :loading-label="t('Loading automation settings…')"
      @retry="settings.load"
    >
      <template #retry="{ retry }">
        <Button variant="outline" class="min-h-11" @click="retry">{{ t('Retry') }}</Button>
      </template>
      <template #skeleton>
        <div class="space-y-6" aria-hidden="true">
          <div v-for="section in 3" :key="section" class="h-56 animate-pulse rounded-2xl bg-muted" />
        </div>
      </template>
      <div v-if="form && saved" class="space-y-6">
        <p v-if="approvalRefusal" class="text-xs text-warning">{{ t(approvalRefusal) }}</p>
        <AutomaticModePanel v-model:form="form" :run="run" :has-run-failed="hasRunFailed" @retry="loadRun" />
        <PostingSlotsPanel v-model:form="form" :is-dirty="isDirty" />
        <CaptionTemplatesPanel :templates="form.captionTemplates" @update="settings.setTemplate" />
        <BulkDraftsPanel :settings="saved" />
      </div>
    </DataRegion>
    <BlogStoriesPanel :preset-id="storyPresetId" />
    <SaveConflictAlert
      v-if="conflict"
      class="sticky bottom-3 z-10"
      title="Someone else saved these settings"
      :changed="named(conflictFields)"
      :overlaps="named(overlaps)"
      :doubles="named(doubles)"
      :keep-refusal="approvalRefusal"
      :is-busy="isSaving"
      @keep="settings.keepMine"
      @take="settings.takeTheirs"
    />
    <div
      v-else-if="isDirty"
      role="region"
      :aria-label="t('Unsaved changes')"
      class="sticky bottom-3 z-10 flex flex-wrap items-center justify-between gap-3 rounded-xl border border-border bg-card p-3 pl-5 shadow-paper"
    >
      <p class="text-sm text-warning">{{ t('Unsaved changes in the settings') }}</p>
      <div class="flex flex-wrap gap-2">
        <Button variant="ghost" class="min-h-11" :is-disabled="isSaving" @click="settings.discard">{{
          t('Discard changes')
        }}</Button>
        <RightsButton
          needs="approve"
          :approvers-only="SettingsApproversOnly"
          class="min-h-11"
          :is-disabled="isSaving || desk.busy.value !== null"
          :is-loading="isSaving"
          @click="settings.save"
          >{{ t('Save changes') }}</RightsButton
        >
      </div>
    </div>
    <UnsavedChangesGuard ref="guard" :is-dirty="isDirty || isSaving || hasPanelEdits" />
  </div>
</template>
