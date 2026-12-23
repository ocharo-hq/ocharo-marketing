<script setup lang="ts">
import { nextTick, shallowRef, watch } from 'vue';

import { TemporalCodecs } from '@wod-sdk-beta/fe/foundation/datetime';
import { DateTimeInput, type DateTimeInputProps } from '@wod-sdk-beta/fe/presentation/forms';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

/** Renders the Tashkent date and time of a plan. */
defineOptions({ name: 'PlanTimeField' });
/** The wall time, `2026-10-01T15:30`; `''` while none is chosen. */
const model = defineModel<string>({ required: true });
const { t } = useUiLocale();
const time = shallowRef(toTime(model.value));
let isRedisplaying = false;

watch(
  time,
  (chosen) => {
    if (!isRedisplaying) model.value = chosen?.toString().slice(0, 16) ?? '';
  },
  { flush: 'sync' },
);

/** Reads a wall time into the input's value. */
function toTime(wallTime: string): DateTimeInputProps['modelValue'] {
  const [date, clock] = wallTime.split('T');
  const day = TemporalCodecs.plainDate.decode(date);
  const [hour, minute] = (clock ?? '').split(':').map(Number);
  return day.ok && Number.isInteger(hour) && Number.isInteger(minute)
    ? day.value.toPlainDateTime({ hour, minute })
    : null;
}

/** Shows the kept time again: the input holds on to refused text while its value stays the same. */
async function redisplay(): Promise<void> {
  const kept = time.value;
  isRedisplaying = true;
  time.value = kept ? null : toTime('2000-01-01T00:00');
  await nextTick();
  time.value = kept;
  isRedisplaying = false;
}
</script>

<template>
  <DateTimeInput
    v-model="time"
    :placeholder="t('Choose a date and time')"
    :aria-label="t('Date and time in Tashkent')"
    @invalid="redisplay"
  />
</template>
