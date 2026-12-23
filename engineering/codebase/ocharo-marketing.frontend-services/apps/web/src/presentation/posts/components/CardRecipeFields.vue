<script setup lang="ts">
import { computed } from 'vue';

import { Button } from '@wod-sdk-beta/fe/presentation/actions';
import {
  NumberInput,
  SelectPicker,
  SelectPickerContent,
  SelectPickerItem,
  SelectPickerValue,
} from '@wod-sdk-beta/fe/presentation/forms';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { useMarketingWorkspace } from '../../../application/common';
import type { PostEditor } from '../../../application/posts';
import { MarketingExtensions } from '../../../domain/marketing';
import SelectPickerTrigger from '../../common/PickerTrigger.vue';

/** Defines props for the recipe of a post's card. */
interface CardRecipeFieldsProps {
  readonly editor: PostEditor;
}

/** Renders the template, the matching fabric and the placement of a card. */
defineOptions({ name: 'CardRecipeFields' });
const props = defineProps<CardRecipeFieldsProps>();
const { t } = useUiLocale();
const desk = useMarketingWorkspace();
const { form } = props.editor;
const presets = computed(() => desk.workspace.value?.presets ?? []);
const preset = computed(() => presets.value.find((item) => item.id === form.presetId));
/** The open fabric photos, and the chosen one when it was archived since. */
const fabrics = computed(
  () =>
    desk.workspace.value?.assets.filter(
      (item) => item.role === 'fabric' && (!item.archivedAt || item.id === form.fabricAssetId),
    ) ?? [],
);

/** Centres the product again. */
function resetPlacement(): void {
  form.scale = 1;
  form.offsetX = 0;
  form.offsetY = 0;
}
</script>

<template>
  <div class="border-t border-border pt-5">
    <h2 class="mb-3 text-sm font-semibold">{{ t('2. Template') }}</h2>
    <SelectPicker
      v-model="form.presetId"
      :options="
        presets.map((item) => ({
          itemKey: item.id,
          value: item.id,
          label: t(MarketingExtensions.presetName(item.id, item.name)),
        }))
      "
      ><SelectPickerTrigger :aria-label="t('Select template')"
        ><SelectPickerValue :placeholder="t('Choose a template')" /></SelectPickerTrigger
      ><SelectPickerContent
        ><SelectPickerItem
          v-for="item in presets"
          :key="item.id"
          :item-key="item.id"
          :label="t(MarketingExtensions.presetName(item.id, item.name))" /></SelectPickerContent
    ></SelectPicker>
    <p class="mt-3 text-xs leading-5 text-muted-foreground">
      {{ preset ? t(MarketingExtensions.presetDescription(preset.id, preset.description)) : '' }}
    </p>
    <button
      type="button"
      class="mt-1 min-h-11 text-xs font-semibold text-primary lg:min-h-0"
      @click="desk.navigate('/atlas')"
    >
      {{ t('Compare in Atlas →') }}
    </button>
  </div>
  <div v-if="preset?.requiresFabric" class="border-t border-border pt-4">
    <p class="mb-2 text-xs font-semibold">{{ t('Fabric photo') }}</p>
    <SelectPicker
      v-model="form.fabricAssetId"
      :options="fabrics.map((asset) => ({ itemKey: asset.id, value: asset.id, label: asset.fileName }))"
      ><SelectPickerTrigger :aria-label="t('Matching fabric photo')"
        ><SelectPickerValue :placeholder="t('Choose fabric')" /></SelectPickerTrigger
      ><SelectPickerContent
        ><SelectPickerItem
          v-for="asset in fabrics"
          :key="asset.id"
          :item-key="asset.id"
          :label="asset.fileName" /></SelectPickerContent
    ></SelectPicker>
    <p v-if="!fabrics.length" class="mt-2 text-xs leading-5 text-warning">
      {{ t('Upload a matching fabric photo in Products.') }}
    </p>
  </div>
  <details class="border-t border-border pt-2">
    <summary class="cursor-pointer py-3.5 text-xs font-semibold lg:py-2">{{ t('Image placement') }}</summary>
    <p class="mt-1 text-xs leading-5 text-muted-foreground">
      {{ t('Scale: 75–105%. Offset: ±12% of card width or ±6% of height; 0.01 = 1%.') }}
    </p>
    <div class="mt-4 space-y-3">
      <label class="block text-xs"
        >{{ t('Scale')
        }}<NumberInput
          v-model="form.scale"
          :min="0.75"
          :max="1.05"
          :step="0.01"
          :aria-label="t('Scale')"
          class="mt-2" /></label
      ><label class="block text-xs"
        >{{ t('Horizontal offset')
        }}<NumberInput
          v-model="form.offsetX"
          :min="-0.12"
          :max="0.12"
          :step="0.01"
          :aria-label="t('Horizontal offset')"
          class="mt-2" /></label
      ><label class="block text-xs"
        >{{ t('Vertical offset')
        }}<NumberInput
          v-model="form.offsetY"
          :min="-0.06"
          :max="0.06"
          :step="0.01"
          :aria-label="t('Vertical offset')"
          class="mt-2" /></label
      ><Button variant="ghost" size="sm" class="min-h-11 lg:min-h-0" @click="resetPlacement">{{
        t('Reset placement')
      }}</Button>
    </div>
  </details>
</template>
