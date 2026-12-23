<script setup lang="ts" generic="T extends ChannelType">
import { useId } from 'vue';
import { toggleItem } from '@wod-sdk-beta/fe/foundation/collections';
import { CheckboxInput } from '@wod-sdk-beta/fe/presentation/forms';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { ChannelTypeLabels, type ChannelType } from '../../../domain/marketing';

/** Defines props for the channels a new draft targets. */
interface ChannelChecksProps<TChannel> {
  readonly channels: readonly TChannel[];
}

/** Renders one checkbox per channel. */
defineOptions({ name: 'ChannelChecks' });
const props = defineProps<ChannelChecksProps<T>>();
const selected = defineModel<ChannelType[]>({ required: true });
const { t } = useUiLocale();
const id = useId();
</script>

<template>
  <fieldset class="text-sm">
    <legend class="text-xs font-semibold">{{ t('Channels') }}</legend>
    <div class="mt-1 flex flex-wrap gap-x-5">
      <div v-for="channel in props.channels" :key="channel" class="flex min-h-11 items-center gap-2 lg:min-h-9">
        <CheckboxInput
          :id="`${id}-${channel}`"
          :model-value="selected.includes(channel)"
          @update:model-value="selected = toggleItem(selected, channel)"
        />
        <label :for="`${id}-${channel}`" class="py-3 lg:py-2">{{ ChannelTypeLabels[channel] }}</label>
      </div>
    </div>
  </fieldset>
</template>
