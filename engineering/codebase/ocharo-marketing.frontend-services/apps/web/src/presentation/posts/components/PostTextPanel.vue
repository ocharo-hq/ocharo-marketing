<script setup lang="ts">
import { computed } from 'vue';
import { RotateCcw } from 'lucide-vue-next';

import { Icon } from '@wod-sdk-beta/fe/foundation/icons';
import { Button } from '@wod-sdk-beta/fe/presentation/actions';
import { TextAreaInput, TextInput } from '@wod-sdk-beta/fe/presentation/forms';
import RightsButton from '@ocharomarketing/connect/RightsButton.vue';
import { useRights } from '@ocharomarketing/connect/UseRights';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { useMarketingWorkspace } from '../../../application/common';
import { LimitsState, useCaptionHelp, type PostEditor } from '../../../application/posts';
import { ChannelTypeLabels, LocaleTypeLabels, PostExtensions, PostingChannels } from '../../../domain/marketing';
import BreachList from './BreachList.vue';

/** Defines props for the text of a post. */
interface PostTextPanelProps {
  readonly editor: PostEditor;
}

/** Renders the language, the texts and the channels of a post, with the limits its caption breaks. */
defineOptions({ name: 'PostTextPanel' });
const props = defineProps<PostTextPanelProps>();
const { t } = useUiLocale();
const { editRefusal } = useRights();
const isLocked = computed(() => editRefusal.value !== null);
const desk = useMarketingWorkspace();
const { form, breaches, limitsState, earlierCaptions, isDirty, check, toggleChannel, undoCaption } = props.editor;
const { suggestion, useFacts, suggest, applySuggestion } = useCaptionHelp(props.editor);
const isBusy = computed(() => desk.busy.value !== null);
const textBreaches = computed(() => PostExtensions.textBreaches(breaches.value));
</script>

<template>
  <fieldset :disabled="isLocked">
    <legend class="text-xs font-semibold">{{ t('Post language') }}</legend>
    <div class="mt-2 flex gap-2">
      <button
        v-for="(label, locale) in LocaleTypeLabels"
        :key="locale"
        type="button"
        :class="[
          'min-h-11 min-w-11 rounded-md border px-3 text-xs lg:min-h-9',
          form.locale === locale ? 'border-primary bg-primary-soft text-primary' : 'border-border',
        ]"
        :aria-pressed="form.locale === locale"
        :aria-label="t(label)"
        @click="form.locale = locale"
      >
        {{ locale.toUpperCase() }}
      </button>
    </div>
  </fieldset>
  <fieldset :disabled="isLocked" class="space-y-5">
    <label class="block text-xs font-semibold"
      >{{ t('Title')
      }}<TextInput v-model="form.title" class="mt-2" :maxlength="80" :aria-label="t('Post title')" /></label
    ><label class="block text-xs font-semibold"
      >{{ t('Additional line')
      }}<TextInput
        v-model="form.subtitle"
        class="mt-2"
        :maxlength="90"
        :placeholder="t('Optional')"
        :aria-label="t('Additional line')"
    /></label>
    <div class="space-y-2">
      <label class="block text-xs font-semibold"
        >{{ t('Post caption')
        }}<TextAreaInput
          v-model="form.caption"
          class="mt-2"
          :rows="7"
          :aria-label="t('Post caption')"
          :aria-describedby="textBreaches.length ? 'caption-limits' : undefined"
          :placeholder="t('Write a concise, accurate product caption…')"
      /></label>
      <BreachList v-if="textBreaches.length" id="caption-limits" :breaches="textBreaches" />
    </div>
  </fieldset>
  <div class="flex flex-wrap gap-2">
    <RightsButton
      needs="edit"
      variant="outline"
      size="sm"
      class="min-h-11 lg:min-h-0"
      :is-loading="desk.busy.value === 'caption'"
      :is-disabled="isBusy"
      @click="useFacts"
      >{{ t('Text from facts') }}</RightsButton
    ><RightsButton
      needs="edit"
      variant="ghost"
      size="sm"
      class="min-h-11 lg:min-h-0"
      :is-loading="desk.busy.value === 'assist'"
      :is-disabled="isBusy"
      @click="suggest"
      >{{ t('AI suggestion') }}</RightsButton
    ><Button v-if="earlierCaptions.length" variant="ghost" size="sm" class="min-h-11 lg:min-h-0" @click="undoCaption"
      ><Icon :icon="RotateCcw" :size="15" class="mr-1" />{{ t('Restore previous text') }}</Button
    >
  </div>
  <div v-if="suggestion !== null" class="rounded-xl border border-primary bg-primary-soft p-4">
    <p class="mb-2 text-xs font-semibold">{{ t('Text suggestion') }}</p>
    <p class="whitespace-pre-wrap break-words text-xs leading-6">{{ suggestion }}</p>
    <div class="mt-3 flex gap-2">
      <Button size="sm" class="min-h-11 lg:min-h-0" @click="applySuggestion">{{ t('Apply') }}</Button
      ><Button size="sm" variant="ghost" class="min-h-11 lg:min-h-0" @click="suggestion = null">{{
        t('Cancel')
      }}</Button>
    </div>
  </div>
  <fieldset>
    <legend class="mb-2 text-xs font-semibold">{{ t('Channels') }}</legend>
    <div class="flex flex-wrap gap-2">
      <button
        v-for="channel in PostingChannels"
        :key="channel"
        type="button"
        :class="[
          'min-h-11 rounded-full border px-3 text-xs lg:min-h-8',
          form.channels.includes(channel)
            ? 'border-primary bg-primary-soft text-primary'
            : 'border-border text-muted-foreground',
        ]"
        :aria-pressed="form.channels.includes(channel)"
        :disabled="isLocked"
        @click="toggleChannel(channel)"
      >
        {{ ChannelTypeLabels[channel] }}
      </button>
    </div>
    <p v-if="!form.channels.length" class="mt-2 text-xs leading-5 text-warning">
      {{ t('Choose at least one channel to save the post.') }}
    </p>
    <p v-else class="mt-2 text-xs leading-5 text-muted-foreground">
      {{ t('Selecting a channel does not connect it.') }}
    </p>
    <p v-if="breaches.length && isDirty" class="mt-1 text-xs leading-5 text-muted-foreground">
      {{ t('The channel limits shown are those of the last save.') }}
    </p>
    <p
      v-if="limitsState === LimitsState.Unavailable"
      role="status"
      class="mt-1 flex flex-wrap items-center gap-2 text-xs leading-5 text-warning"
    >
      {{ t('The channel limits could not be checked.') }}
      <Button size="sm" variant="outline" class="min-h-11 lg:min-h-0" @click="check">{{ t('Retry') }}</Button>
    </p>
  </fieldset>
</template>
