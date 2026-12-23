<script setup lang="ts">
import { computed, ref, useId } from 'vue';
import { RefreshCw } from 'lucide-vue-next';
import { Icon } from '@wod-sdk-beta/fe/foundation/icons';
import { CheckboxInput } from '@wod-sdk-beta/fe/presentation/forms';
import RightsButton from '@ocharomarketing/connect/RightsButton.vue';
import { useRights } from '@ocharomarketing/connect/UseRights';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { useMarketingWorkspace } from '../../../application/common';
import type { AutomationSettingsModel, CatalogueSyncReportModel } from '../../../domain/marketing';
import { SettingsApproversOnly } from '../SettingsApproversOnly';

/** Renders the catalogue refresh and what happens to a product it brings. */
defineOptions({ name: 'CataloguePanel' });
/** The settings being edited, `null` until they were read. */
const form = defineModel<AutomationSettingsModel | null>('form', { required: true });
const emit = defineEmits<{ synced: [] }>();
const { t } = useUiLocale();
const { approvalRefusal } = useRights(SettingsApproversOnly);
const desk = useMarketingWorkspace();
const checkId = useId();
const report = ref<CatalogueSyncReportModel | null>(null);
const productCount = computed(() => desk.workspace.value?.products.length ?? 0);

async function sync() {
  const result = await desk.syncCatalogue();
  if (!result.ok) return;
  report.value = result.value;
  desk.notice.value = t('Catalogue refreshed: {received} received, {created} new, {updated} updated.', {
    received: result.value.received,
    created: result.value.created,
    updated: result.value.updated,
  });
  emit('synced');
}
</script>

<template>
  <section class="rounded-2xl border border-border bg-card p-6" aria-labelledby="catalogue-heading">
    <div class="flex flex-wrap items-center justify-between gap-4">
      <div class="min-w-0 flex-1 basis-60">
        <h2 id="catalogue-heading" class="flex items-center gap-2 font-editorial text-2xl">
          <Icon :icon="RefreshCw" :size="18" />{{ t('Ocharo Catalogue') }}
        </h2>
        <p class="mt-1 text-sm text-muted-foreground">
          {{
            t(
              'Products in the workspace: {count}. Active catalogue products, prices and text in three languages appear here.',
              { count: productCount },
            )
          }}
        </p>
      </div>
      <RightsButton
        needs="edit"
        class="min-h-11"
        :is-disabled="desk.busy.value !== null"
        :is-loading="desk.busy.value === 'catalogue'"
        @click="sync"
        ><Icon :icon="RefreshCw" :size="15" class="mr-2" />{{ t('Refresh from catalogue') }}</RightsButton
      >
    </div>
    <div v-if="form" class="mt-3 flex min-h-11 items-center gap-2 text-sm">
      <CheckboxInput :id="checkId" v-model="form.draftNewCatalogueProducts" :is-disabled="approvalRefusal !== null" />
      <label :for="checkId" class="py-3">{{
        t('Automatically create a post draft when a new product appears in the catalogue')
      }}</label>
    </div>
    <div v-if="report" class="mt-4 rounded-xl bg-muted p-4 text-sm">
      <p>
        {{
          t('{received} received · {created} new · {updated} updated · {images} images saved', {
            received: report.received,
            created: report.created,
            updated: report.updated,
            images: report.imagesStored,
          })
        }}
        <template v-if="report.draftIds.length">{{
          t('· {count} drafts created', { count: report.draftIds.length })
        }}</template>
        <template v-if="report.withdrawnProductIds?.length">{{
          t('· {count} no longer listed', { count: report.withdrawnProductIds.length })
        }}</template>
      </p>
      <ul v-if="report.warnings.length" class="mt-2 list-disc pl-5 text-xs text-muted-foreground">
        <li v-for="warning in report.warnings" :key="warning">{{ t(warning) }}</li>
      </ul>
    </div>
  </section>
</template>
