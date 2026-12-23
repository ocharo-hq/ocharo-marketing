<script setup lang="ts">
import { computed, onBeforeUnmount, onUnmounted, useTemplateRef } from 'vue';

import { Button } from '@wod-sdk-beta/fe/presentation/actions';
import { Alert } from '@wod-sdk-beta/fe/presentation/feedback';

import { FocusExtensions } from './FocusExtensions';
import { useUiLocale } from './UseUiLocale';

/** Defines props for the choice after someone else saved the same record. */
interface SaveConflictAlertProps {
  /** What was saved elsewhere. */
  readonly title: string;
  /** What each choice does to the two versions, when it differs from the usual. */
  readonly description?: string;
  /** What the other version changed, in words. */
  readonly changed?: readonly string[];
  /** What both people changed, in words; empty when the two versions fit together. */
  readonly overlaps?: readonly string[];
  /** Their new items that may be a rewrite of mine, in words; Keep mine then shows both and saves nothing. */
  readonly doubles?: readonly string[];
  /** Why my version cannot be saved, such as missing approval access. */
  readonly keepRefusal?: string | null;
  readonly isBusy?: boolean;
}

/** Renders the choice between the unsaved edits and the version saved elsewhere. */
defineOptions({ name: 'SaveConflictAlert' });
const props = withDefaults(defineProps<SaveConflictAlertProps>(), {
  description: 'Your edits are still here. Keep mine saves them. Take theirs drops them.',
  changed: undefined,
  overlaps: undefined,
  doubles: () => [],
  keepRefusal: null,
});
const emit = defineEmits<{ keep: []; take: [] }>();
defineSlots<{
  /** What else to know before the choice, such as a way to look at the other version. */
  default?(): unknown;
}>();
const { t } = useUiLocale();
const choice = useTemplateRef<HTMLElement>('choice');
/** @internal The English source of the choice when a person has to look at the result before it is saved. */
const LookFirst =
  'Your edits are still here. Keep mine puts them over that version for you to check. Take theirs drops them.';
/** @internal The English source of what Keep mine does where both changed the same thing. */
const BothChanged = 'You both changed: {fields}. Keep mine takes yours there, and their other changes.';
/** What Keep mine does with the changes of both. */
const outcome = computed(() => {
  if (props.overlaps?.length) return t(BothChanged, { fields: listed(props.overlaps) });
  return props.overlaps && !props.doubles.length ? t('You changed different things. Keep mine keeps both.') : '';
});

/** Moves a keyboard user on to the next control, as the buttons go with the choice. */
let returnFocus: (() => void) | null = null;
onBeforeUnmount(() => {
  const root = choice.value;
  returnFocus = root?.contains(document.activeElement) ? FocusExtensions.markPlace(root) : null;
});
onUnmounted(() => returnFocus?.());

function listed(names: readonly string[]): string {
  return names.map((name) => t(name)).join(', ');
}
</script>

<template>
  <div ref="choice">
    <Alert severity="warning" :title="t(props.title)">
      <!-- What the choice does is read before its buttons. -->
      <template #description>
        <p>{{ t(props.doubles.length ? LookFirst : props.description) }}</p>
        <p v-if="props.changed?.length" class="mt-1">
          {{ t('Changed there: {fields}.', { fields: listed(props.changed) }) }}
        </p>
        <p v-if="outcome" class="mt-1 font-semibold">{{ outcome }}</p>
        <p v-if="props.doubles.length" class="mt-1 font-semibold">
          {{
            t(
              'Theirs may be a rewrite of what you changed: {fields}. Keep mine shows both on the page and saves nothing yet. Remove what you do not need, then save.',
              { fields: listed(props.doubles) },
            )
          }}
        </p>
        <slot />
      </template>
      <template #actions>
        <Button
          size="sm"
          class="min-h-11 lg:min-h-0"
          :is-disabled="props.isBusy"
          :is-unavailable="Boolean(props.keepRefusal)"
          :unavailable-label="t(props.keepRefusal)"
          @click="emit('keep')"
          >{{ t('Keep mine') }}</Button
        >
        <Button
          size="sm"
          variant="outline"
          class="min-h-11 lg:min-h-0"
          :is-disabled="props.isBusy"
          @click="emit('take')"
          >{{ t('Take theirs') }}</Button
        >
      </template>
    </Alert>
  </div>
</template>
