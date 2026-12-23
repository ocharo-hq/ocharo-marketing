<script setup lang="ts">
import { computed, onMounted, ref, useTemplateRef } from 'vue';
import { Download, ExternalLink, Plus, Trash2 } from 'lucide-vue-next';

import { Icon } from '@wod-sdk-beta/fe/foundation/icons';
import { Button } from '@wod-sdk-beta/fe/presentation/actions';
import { useRefresh } from '@wod-sdk-beta/fe/query';
import ConfirmModal from '@ocharomarketing/connect/ConfirmModal.vue';
import MarketingSelect from '@ocharomarketing/connect/MarketingSelect.vue';
import SaveConflictAlert from '@ocharomarketing/connect/SaveConflictAlert.vue';
import UnsavedChangesGuard from '@ocharomarketing/connect/UnsavedChangesGuard.vue';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { useSiteAdmin, useSiteExport } from '../../application/blog';
import EditorSkeleton from './components/EditorSkeleton.vue';
import ReadFailureNote from './components/ReadFailureNote.vue';
import SettingsImageField from './components/SettingsImageField.vue';

/** Site identity, launch switch (noindex), footer links, home imagery and static export. */
defineOptions({ name: 'SettingsPage' });
const { t: ui } = useUiLocale();
const admin = useSiteAdmin();
const { isExporting, exportFailure, exportSite } = useSiteExport();
const { settings, brand, conflict, overlaps, doubles, approvalRefusal, busy, loading, dirty, refusals } = admin;
const question = useTemplateRef<InstanceType<typeof ConfirmModal>>('question');
const { refresh, refreshing } = useRefresh(() => admin.load());
/** How many images are on their way to the library. */
const uploads = ref(0);
const isHeld = computed(() => busy.value || loading.value || refreshing.value);
/** Whether the fields only show what is stored: a save of the settings needs approval access. */
const isLocked = computed(() => isHeld.value || approvalRefusal.value !== null);
/** The stories the home page can feature, with the chosen one when it shows another instead. */
const featuredOptions = computed(() => {
  const chosen = settings.value?.featuredSlug;
  const isHidden = chosen && !admin.stories.value.some((story) => story.slug === chosen);
  return [
    { value: '', label: ui('Latest') },
    ...admin.stories.value.map((story) => ({ value: story.slug, label: story.title })),
    ...(isHidden ? [{ value: chosen, label: ui('{title} (not shown on the site)', { title: chosen }) }] : []),
  ];
});
/** Why Save does nothing now; `null` when it saves. */
const saveRefusal = computed(() => {
  if (approvalRefusal.value) return approvalRefusal.value;
  if (conflict.value) return 'Choose which version to keep.';
  if (uploads.value) return 'Wait for the upload to finish.';
  return refusals.value[0] ?? (dirty.value ? null : 'All changes saved');
});
onMounted(() => admin.load());

async function save(write = admin.save) {
  const isSure =
    !admin.isLaunching.value ||
    (await question.value?.confirm({
      title: 'Let search engines index the site?',
      description: 'Saving turns noindex off: robots.txt and every page allow indexing at once.',
      action: 'Save and allow indexing',
    }));
  if (isSure) await write();
}
async function takeTheirs() {
  const isSure =
    !dirty.value ||
    (await question.value?.confirm({
      title: 'Drop your edits of the site settings?',
      description: 'What you typed is lost.',
      action: 'Take theirs',
    }));
  if (isSure) admin.takeTheirs();
}
</script>

<template>
  <UnsavedChangesGuard :is-dirty="dirty || busy || uploads > 0" />
  <ConfirmModal ref="question" />
  <div class="mb-6 flex flex-wrap items-end justify-between gap-4">
    <h1 class="font-editorial text-4xl tracking-tight">{{ ui('Site') }}</h1>
    <div class="flex flex-wrap gap-2">
      <Button variant="outline" :is-disabled="isHeld || dirty" :is-loading="refreshing" @click="refresh()">{{
        ui('Refresh')
      }}</Button
      ><a href="/" target="_blank" rel="noopener" class="btn-outline"
        ><Icon :icon="ExternalLink" :size="15" />{{ ui('Open site') }}</a
      ><Button variant="outline" tone="neutral" :is-loading="isExporting" @click="exportSite()">
        <template #leading><Icon :icon="Download" :size="15" /></template>
        {{ ui('Static site (ZIP)') }}
      </Button>
    </div>
  </div>
  <ReadFailureNote v-if="exportFailure" class="mb-6 justify-end" :message="exportFailure" @retry="exportSite()" />
  <p v-if="approvalRefusal" class="mb-6 text-sm text-warning">{{ ui(approvalRefusal) }}</p>
  <EditorSkeleton v-if="loading && !settings" kind="settings" />
  <section v-if="settings" :aria-busy="loading || refreshing" class="space-y-6">
    <fieldset :disabled="isLocked" class="space-y-6 min-w-0 border-0 p-0">
      <section class="panel" aria-labelledby="launch">
        <h2 id="launch" class="font-editorial text-2xl">{{ ui('Launch') }}</h2>
        <label class="mt-4 flex items-start gap-3 text-sm">
          <input v-model="settings.noIndex" type="checkbox" class="mt-1" />
          <span
            ><strong>{{ ui('Hide from search engines (noindex)') }}</strong
            ><br /><span class="text-muted-foreground">{{
              ui('Keep enabled until the official launch. Turning it off allows indexing in robots.txt and pages.')
            }}</span></span
          >
        </label>
        <div class="mt-4 grid gap-4 md:grid-cols-2">
          <div>
            <label class="label" for="base">{{ ui('Base URL (for RSS and sitemap)') }}</label
            ><input id="base" v-model="settings.baseUrl" class="field" placeholder="https://blog.ocharo.uz" />
          </div>
          <div>
            <label class="label" for="featured">{{ ui('Featured homepage story') }}</label>
            <MarketingSelect
              id="featured"
              :model-value="settings.featuredSlug ?? ''"
              :label="ui('Featured homepage story')"
              :options="featuredOptions"
              :disabled="isLocked"
              @update:model-value="settings.featuredSlug = $event || null"
            />
            <p class="mt-1 text-xs text-muted-foreground">
              {{ ui('Published English Blog stories. Other languages feature their latest story.') }}
            </p>
            <ReadFailureNote
              v-if="admin.failed.stories"
              class="mt-1"
              message="The stories could not load."
              @retry="admin.loadStories()"
            />
          </div>
        </div>
      </section>

      <section class="panel" aria-labelledby="identity">
        <h2 id="identity" class="font-editorial text-2xl">{{ ui('Texts') }}</h2>
        <div class="mt-4 grid gap-4 md:grid-cols-2">
          <div>
            <label class="label" for="t">{{ ui('Site name') }}</label
            ><input id="t" v-model="settings.title" class="field" />
          </div>
          <div>
            <label class="label" for="e">{{ ui('Top line') }}</label
            ><input id="e" v-model="settings.eyebrow" class="field" />
          </div>
          <div class="md:col-span-2">
            <label class="label" for="m">{{ ui('Homepage description') }}</label
            ><input id="m" v-model="settings.mastheadDescription" class="field" />
          </div>
          <div>
            <label class="label" for="ht">{{ ui('Homepage title') }}</label
            ><input id="ht" v-model="settings.homeTitle" class="field" />
          </div>
          <div>
            <label class="label" for="hd">{{ ui('Meta description') }}</label
            ><input id="hd" v-model="settings.homeDescription" class="field" />
          </div>
          <div>
            <label class="label" for="ft">{{ ui('Bottom line') }}</label
            ><input id="ft" v-model="settings.footerTagline" class="field" />
          </div>
          <div>
            <label class="label" for="en">{{ ui('Publication note') }}</label
            ><input id="en" v-model="settings.editionNote" class="field" />
          </div>
        </div>
        <h3 class="mt-6 text-sm font-semibold">{{ ui('Footer links') }}</h3>
        <p v-if="brand?.connected" class="mt-1 text-xs text-muted-foreground" role="note">
          {{ ui('Brand hub connected (revision') }} {{ brand.release
          }}{{
            ui('): the site uses its logo and links. These values are used only when the Brand hub is unavailable.')
          }}
        </p>
        <ul class="mt-2 space-y-2">
          <li v-for="(link, index) in settings.links" :key="index" class="grid gap-2 sm:grid-cols-[200px_1fr_auto]">
            <input v-model="link.label" class="field" :aria-label="ui('Link label')" />
            <input v-model="link.url" class="field font-mono text-xs" :aria-label="ui('Link URL')" />
            <Button
              size="sm"
              variant="ghost"
              tone="danger"
              shape="square"
              class="pointer-coarse:size-11"
              :aria-label="ui('Delete')"
              @click="settings.links.splice(index, 1)"
              ><Icon :icon="Trash2" :size="14"
            /></Button>
          </li>
        </ul>
        <button type="button" class="btn-outline mt-2" @click="settings.links.push({ label: '', url: 'https://' })">
          <Icon :icon="Plus" :size="14" />{{ ui('Link') }}
        </button>
      </section>

      <section class="panel" aria-labelledby="images">
        <h2 id="images" class="font-editorial text-2xl">{{ ui('Images') }}</h2>
        <ReadFailureNote
          v-if="admin.failed.media"
          class="mt-2"
          message="The image library could not load."
          @retry="admin.loadMedia()"
        />
        <div class="mt-4 grid gap-4 md:grid-cols-2 xl:grid-cols-3">
          <SettingsImageField
            id="logo"
            v-model="settings.logoSha256"
            label="Logo"
            :media="admin.media.value"
            :is-disabled="isLocked"
            :upload="admin.upload"
            @busy="uploads += $event ? 1 : -1"
          />
          <SettingsImageField
            id="hero"
            v-model="settings.heroSha256"
            v-model:alt="settings.heroAlt"
            label="Hero image"
            :media="admin.media.value"
            :is-disabled="isLocked"
            :upload="admin.upload"
            @busy="uploads += $event ? 1 : -1"
          />
          <SettingsImageField
            id="band"
            v-model="settings.bandSha256"
            v-model:alt="settings.bandAlt"
            label="Wide band"
            :media="admin.media.value"
            :is-disabled="isLocked"
            :upload="admin.upload"
            @busy="uploads += $event ? 1 : -1"
          />
        </div>
      </section>
    </fieldset>
    <SaveConflictAlert
      v-if="conflict"
      title="Someone else saved the site settings after you opened them."
      :overlaps="overlaps"
      :doubles="doubles"
      :keep-refusal="approvalRefusal"
      :is-busy="busy"
      @keep="save(admin.keepMine)"
      @take="takeTheirs"
    />
    <div class="flex flex-wrap items-center justify-end gap-3">
      <ul v-if="refusals.length" class="mr-auto text-sm text-warning">
        <li v-for="refusal in refusals" :key="refusal">{{ ui(refusal) }}</li>
      </ul>
      <Button
        :is-loading="busy"
        :is-unavailable="saveRefusal !== null"
        :unavailable-label="ui(saveRefusal)"
        @click="save()"
        >{{ ui('Save') }}</Button
      >
    </div>
  </section>
  <p v-else-if="!loading" class="query-label" role="status">
    {{ ui('Content unavailable. Try refreshing.') }}
  </p>
</template>
