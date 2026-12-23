<script setup lang="ts">
import { computed, ref, useId } from 'vue';
import { Languages } from 'lucide-vue-next';
import { Icon } from '@wod-sdk-beta/fe/foundation/icons';
import { TextAreaInput } from '@wod-sdk-beta/fe/presentation/forms';
import MarketingSelect from '@ocharomarketing/connect/MarketingSelect.vue';
import { useRights } from '@ocharomarketing/connect/UseRights';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { LocaleOptions, TemplatePlaceholders } from '../LocaleOptions';
import { SettingsApproversOnly } from '../SettingsApproversOnly';

/** Defines props for the saved caption templates. */
interface CaptionTemplatesPanelProps {
  /** The template of each language; a missing one uses the standard text. */
  readonly templates: Readonly<Record<string, string>>;
}

/** Renders the caption template of each language, which new drafts start from. */
defineOptions({ name: 'CaptionTemplatesPanel' });
const props = defineProps<CaptionTemplatesPanelProps>();
const emit = defineEmits<{ update: [locale: string, text: string] }>();
const { t } = useUiLocale();
const { approvalRefusal } = useRights(SettingsApproversOnly);
const textId = useId();
const locale = ref<string>('uz');
const text = computed({
  get: () => props.templates[locale.value] ?? '',
  set: (value) => emit('update', locale.value, value),
});
</script>

<template>
  <section class="rounded-2xl border border-border bg-card p-6" aria-labelledby="templates-heading">
    <h2 id="templates-heading" class="flex items-center gap-2 font-editorial text-2xl">
      <Icon :icon="Languages" :size="18" />{{ t('Caption templates') }}
    </h2>
    <p class="mt-1 text-sm text-muted-foreground">
      {{ t('New drafts start from the template of their language. An empty one uses the standard text.') }}
    </p>
    <div class="mt-4 grid gap-4 lg:grid-cols-[14rem_1fr]">
      <label class="block text-xs font-semibold"
        >{{ t('Language') }}
        <MarketingSelect
          v-model="locale"
          class="mt-1 w-full"
          :label="t('Template language')"
          :options="LocaleOptions"
        />
      </label>
      <div>
        <label :for="textId" class="block text-xs font-semibold">{{ t('Template') }}</label>
        <TextAreaInput
          :id="textId"
          v-model="text"
          :rows="8"
          :maxlength="4000"
          :is-read-only="approvalRefusal !== null"
          class="mt-1 font-mono text-xs"
        />
        <p class="mt-1 break-words text-xs text-muted-foreground">
          {{ TemplatePlaceholders }} — {{ t('lines with empty values are omitted.') }}
        </p>
      </div>
    </div>
  </section>
</template>
