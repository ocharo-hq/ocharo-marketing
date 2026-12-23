<script setup lang="ts">
import { computed, reactive, ref } from 'vue';
import { Sparkles } from 'lucide-vue-next';
import { Icon } from '@wod-sdk-beta/fe/foundation/icons';
import { TextAreaInput } from '@wod-sdk-beta/fe/presentation/forms';
import MarketingSelect from '@ocharomarketing/connect/MarketingSelect.vue';
import RightsButton from '@ocharomarketing/connect/RightsButton.vue';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { useMarketingWorkspace, usePageEdits } from '../../../application/common';
import { AssetPictureExtensions } from '../../../application/products';
import { PostingChannels, type AutomationSettingsModel } from '../../../domain/marketing';
import { LocaleOptions, TemplatePlaceholders } from '../LocaleOptions';
import ChannelChecks from './ChannelChecks.vue';

/** Defines props for creating many drafts at once. */
interface BulkDraftsPanelProps {
  /** The saved settings the form starts from. */
  readonly settings: AutomationSettingsModel;
}

/** @internal The most products one request takes. */
const MaximumProducts = 60;

/** Renders the form that makes one draft per chosen product. */
defineOptions({ name: 'BulkDraftsPanel' });
const props = defineProps<BulkDraftsPanelProps>();
const { t, formatNumber } = useUiLocale();
const desk = useMarketingWorkspace();
const selected = ref(new Set<string>());
const locale = ref(props.settings.defaultLocale);
const presetId = ref(props.settings.defaultPresetId);
const channels = ref([...props.settings.defaultChannels]);
/** The text typed for this batch, by language; a language without one follows its saved template. */
const typed = reactive<Record<string, string>>({});
/** The typed text the last batch was made from, by language. */
const used = reactive<Record<string, string>>({});
const products = computed(() => desk.workspace.value?.products ?? []);
const presets = computed(() =>
  (desk.workspace.value?.presets ?? []).map((preset) => ({ value: preset.id, label: preset.name })),
);
const template = computed({
  get: () => typed[locale.value] ?? props.settings.captionTemplates[locale.value] ?? '',
  set: (text) => (typed[locale.value] = text),
});
usePageEdits(() =>
  Object.entries(typed).some(
    ([language, text]) =>
      text.trim() !== '' && text !== used[language] && text !== props.settings.captionTemplates[language],
  ),
);

function assetUrl(id: string): string {
  return `/api/marketing/assets/${encodeURIComponent(id)}`;
}

function toggle(id: string): void {
  const next = new Set(selected.value);
  if (!next.delete(id)) next.add(id);
  selected.value = next;
}

async function create() {
  const language = locale.value;
  const text = template.value;
  const result = await desk.createDrafts({
    productIds: [...selected.value],
    locale: language,
    presetId: presetId.value,
    channels: channels.value,
    template: text.trim() ? text : null,
  });
  if (!result.ok) return;
  used[language] = text;
  selected.value = new Set();
  desk.notice.value = t('Post drafts created: {count}. Review and approve them in Posts.', {
    count: result.value.length,
  });
}
</script>

<template>
  <section class="rounded-2xl border border-border bg-card p-6" aria-labelledby="bulk-heading">
    <h2 id="bulk-heading" class="flex items-center gap-2 font-editorial text-2xl">
      <Icon :icon="Sparkles" :size="18" />{{ t('Create posts') }}
    </h2>
    <p class="mt-1 text-sm text-muted-foreground">
      {{ t('Select products to create template-based drafts for each one. You approve them.') }}
    </p>
    <ul v-if="products.length" class="mt-4 grid grid-cols-[repeat(auto-fill,minmax(130px,1fr))] gap-3">
      <li v-for="product in products" :key="product.id">
        <button
          type="button"
          :class="[
            'w-full rounded-xl border p-2 text-left transition',
            selected.has(product.id) ? 'border-primary bg-primary-soft' : 'border-border hover:bg-muted',
          ]"
          :aria-pressed="selected.has(product.id)"
          @click="toggle(product.id)"
        >
          <img
            :src="AssetPictureExtensions.thumbnail(assetUrl(product.heroAssetId))"
            :alt="product.name"
            class="aspect-[3/4] w-full rounded-lg bg-background object-contain p-2"
            loading="lazy"
            @error="AssetPictureExtensions.showOriginal($event, assetUrl(product.heroAssetId))"
          />
          <p class="mt-2 truncate text-xs font-semibold">{{ product.name }}</p>
          <p class="truncate text-[10px] text-muted-foreground">
            {{ product.id }} · {{ product.price == null ? '—' : `${formatNumber(product.price)} ${product.currency}` }}
          </p>
        </button>
      </li>
    </ul>
    <p v-else class="mt-4 text-sm text-muted-foreground">
      {{ t('No products yet. Refresh from the catalogue first.') }}
    </p>
    <div class="mt-5 grid gap-4 lg:grid-cols-[1fr_1fr_1.4fr]">
      <div class="space-y-3">
        <label class="block text-xs font-semibold"
          >{{ t('Language') }}
          <MarketingSelect
            v-model="locale"
            class="mt-1 w-full"
            :label="t('Language')"
            :options="LocaleOptions"
            :disabled="desk.busy.value !== null"
          />
        </label>
        <label class="block text-xs font-semibold"
          >{{ t('Card') }}
          <MarketingSelect
            v-model="presetId"
            class="mt-1 w-full"
            :label="t('Card')"
            :options="presets"
            :disabled="desk.busy.value !== null"
          />
        </label>
      </div>
      <ChannelChecks v-model="channels" :channels="PostingChannels" />
      <label class="block text-xs font-semibold"
        >{{ t('Caption for these posts') }}
        <TextAreaInput v-model="template" :rows="7" :maxlength="4000" class="mt-1 font-mono text-xs font-normal" />
        <span class="mt-1 block break-words font-normal text-muted-foreground"
          >{{ TemplatePlaceholders }} — {{ t('lines with empty values are omitted.') }}</span
        >
      </label>
    </div>
    <div class="mt-4 flex flex-wrap items-center justify-end gap-3">
      <p v-if="selected.size > MaximumProducts" role="status" class="text-xs text-warning">
        {{ t('Choose at most {count} products at a time.', { count: MaximumProducts }) }}
      </p>
      <RightsButton
        needs="edit"
        class="min-h-11"
        :is-disabled="
          selected.size === 0 || selected.size > MaximumProducts || channels.length === 0 || desk.busy.value !== null
        "
        :is-loading="desk.busy.value === 'drafts'"
        @click="create"
      >
        {{ t('Create drafts: {count}', { count: selected.size }) }}
      </RightsButton>
    </div>
  </section>
</template>
