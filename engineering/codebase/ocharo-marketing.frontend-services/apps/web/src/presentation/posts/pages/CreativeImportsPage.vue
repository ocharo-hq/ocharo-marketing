<script setup lang="ts">
import { ref, useTemplateRef } from 'vue';
import { RouterLink } from 'vue-router';
import MarketingSelect from '@ocharomarketing/connect/MarketingSelect.vue';
import RightsButton from '@ocharomarketing/connect/RightsButton.vue';
import { useRights } from '@ocharomarketing/connect/UseRights';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { useMarketingWorkspace } from '../../../application/common';
import type { CreativeImportModel } from '../../../domain/marketing';

/** Renders the import of a Studio review export as a draft post. */
defineOptions({ name: 'CreativeImportsPage' });
const { t: ui } = useUiLocale();
const { editRefusal } = useRights();
const desk = useMarketingWorkspace();
const form = useTemplateRef<HTMLFormElement>('form');
const manifest = ref<File | null>(null);
const image = ref<File | null>(null);
const productId = ref<string | null>(null);
const busy = ref(false);
/** The draft the last import became. */
const imported = ref<CreativeImportModel | null>(null);

/** Reads the file an input holds. */
function chosenFile(event: Event): File | null {
  return (event.target as HTMLInputElement).files?.[0] ?? null;
}

/** Imports the export; the files stay chosen until it succeeds. */
async function submit() {
  if (busy.value || !manifest.value || !image.value || !productId.value) return;
  busy.value = true;
  imported.value = null;
  try {
    const result = await desk.importCreative(manifest.value, image.value, productId.value);
    if (!result.ok) return;
    imported.value = result.value;
    manifest.value = null;
    image.value = null;
    form.value?.reset();
  } finally {
    busy.value = false;
  }
}
</script>
<template>
  <section class="max-w-3xl">
    <p class="text-xs uppercase tracking-widest text-muted-foreground">Studio → Marketing</p>
    <h1 class="font-editorial text-4xl mt-3">{{ ui('Bring a concept into review') }}</h1>
    <p class="my-5 text-muted-foreground">
      {{
        ui(
          'Import the PNG and review manifest explicitly exported from Studio. The result is a draft labelled creative visualization. Product facts, rights and publication need their own review.',
        )
      }}
    </p>
    <form ref="form" class="grid gap-5 rounded-2xl border border-border bg-card p-5 sm:p-7" @submit.prevent="submit">
      <fieldset :disabled="editRefusal !== null" class="grid min-w-0 gap-5">
        <label class="block min-w-0 text-xs font-semibold"
          >{{ ui('Studio review JSON')
          }}<input
            class="mt-2 block min-h-11 w-full min-w-0 rounded-xl border border-border bg-background px-3 py-2.5 text-sm text-foreground outline-none focus:ring-2 focus:ring-ring file:mr-3 file:rounded-lg file:border-0 file:bg-muted file:px-3 file:py-2 file:text-xs file:font-semibold"
            type="file"
            accept=".json"
            required
            @change="manifest = chosenFile($event)" /></label
        ><label class="block min-w-0 text-xs font-semibold"
          >{{ ui('Matching PNG')
          }}<input
            class="mt-2 block min-h-11 w-full min-w-0 rounded-xl border border-border bg-background px-3 py-2.5 text-sm text-foreground outline-none focus:ring-2 focus:ring-ring file:mr-3 file:rounded-lg file:border-0 file:bg-muted file:px-3 file:py-2 file:text-xs file:font-semibold"
            type="file"
            accept="image/png"
            required
            @change="image = chosenFile($event)" /></label
        ><label class="block min-w-0 text-xs font-semibold"
          >{{ ui('Product context')
          }}<MarketingSelect
            v-model="productId"
            class="mt-2 min-h-11 w-full min-w-0"
            required
            :placeholder="ui('Choose an existing piece')"
            :label="ui('Product context')"
            :options="
              (desk.workspace.value?.products ?? []).map((product) => ({ value: product.id, label: product.name }))
            "
            :disabled="busy"
        /></label>
      </fieldset>
      <RightsButton needs="edit" type="submit" class="min-h-11" :is-loading="busy" :is-disabled="busy">{{
        busy ? ui('Checking package…') : ui('Import as a draft')
      }}</RightsButton>
      <div v-if="imported" role="status" class="rounded-xl bg-success-soft p-4 text-sm text-success-soft-foreground">
        <p v-if="!imported.draft">
          {{ ui('This export was imported before and its draft is gone. Export the look again from Studio.') }}
        </p>
        <p v-else-if="imported.reused">{{ ui('This export was imported before. Its first draft is kept.') }}</p>
        <p v-else>{{ ui('Imported as a draft for review.') }}</p>
        <RouterLink
          v-if="imported.draft"
          :to="`/posts/${imported.draft.id}`"
          class="inline-flex min-h-11 items-center font-semibold underline"
          >{{ ui('Open imported draft →') }}</RouterLink
        >
      </div>
    </form>
  </section>
</template>
