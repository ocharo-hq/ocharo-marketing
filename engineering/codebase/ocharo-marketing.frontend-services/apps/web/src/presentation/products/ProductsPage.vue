<script setup lang="ts">
import ConfirmModal from '@ocharomarketing/connect/ConfirmModal.vue';
import RightsButton from '@ocharomarketing/connect/RightsButton.vue';
import { useRights } from '@ocharomarketing/connect/UseRights';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';
import UnsavedChangesGuard from '@ocharomarketing/connect/UnsavedChangesGuard.vue';
import FilePicker from './MediaPicker.vue';
import SelectPickerTrigger from '../common/PickerTrigger.vue';
import { computed, reactive, ref, useTemplateRef, watch } from 'vue';
import { ArrowUpRight, FileSearch, ImagePlus, Search, Upload } from 'lucide-vue-next';

import { Icon } from '@wod-sdk-beta/fe/foundation/icons';
import { LoadMoreButton } from '@wod-sdk-beta/fe/presentation/actions';
import { DataRegion, SkeletonState } from '@wod-sdk-beta/fe/presentation/feedback';
import {
  SearchInput,
  SelectPicker,
  SelectPickerContent,
  SelectPickerItem,
  SelectPickerValue,
  TextAreaInput,
  TextInput,
} from '@wod-sdk-beta/fe/presentation/forms';

import { useAssetLibrary } from '../../application/assets';
import { providePageEdits, useMarketingWorkspace } from '../../application/common';
import { AssetPictureExtensions, useShownItems } from '../../application/products';
import { MarketingExtensions, type AssetModel, type ProductModel, type ScanModel } from '../../domain/marketing';
import AssetActionsMenu from '../common/AssetActionsMenu.vue';
import { createDeleteImageQuestion } from '../common/AssetQuestions';
import GenerationPanel from '../common/GenerationPanel.vue';
import SourceImageAnalysisPanel from './SourceImageAnalysisPanel.vue';
import StatusIndicator from '../common/StatusIndicator.vue';
const { t: ui } = useUiLocale();

/** Reuses actual product records and media with explicit scan and upload actions. */
defineOptions({ name: 'ProductsPage' });
/** @internal The page's views, in display order. */
const Tabs = [
  { id: 'products', label: 'Products' },
  { id: 'media', label: 'Images' },
  { id: 'scan', label: 'Review text' },
  { id: 'analysis', label: 'Analyse image' },
  { id: 'generate', label: 'AI image' },
];
/** @internal The image types an upload chooses from. */
const UploadRoles = ['reference', 'fabric', 'detail', 'front'].map((value) => ({
  value,
  label: MarketingExtensions.assetRoleLabel(value),
}));
/** @internal The parts of the image library, in display order. */
const LibraryViews = [
  { label: 'All images', isArchived: false },
  { label: 'Archived', isArchived: true },
] as const;
const desk = useMarketingWorkspace();
const workspace = desk.workspace;
const tab = ref('products');
/** Views already opened; their panels stay mounted, so typed text survives a tab switch. */
const opened = reactive(new Set<string>());
const search = ref('');
const scanText = ref('');
/** The text of the last review. */
const scannedText = ref('');
const scanResult = ref<ScanModel | null>(null);
const file = ref<File | null>(null);
const filePicture = ref<string | null>(null);
const provenance = ref('');
const role = ref('reference');
const guard = useTemplateRef<InstanceType<typeof UnsavedChangesGuard>>('guard');
const productList = useTemplateRef<HTMLElement>('productList');
const mediaList = useTemplateRef<HTMLElement>('mediaList');
const confirm = useTemplateRef<InstanceType<typeof ConfirmModal>>('confirm');
/** Whether the library shows the archived images instead of the open ones. */
const isArchived = ref(false);
const { editRefusal } = useRights();
const hasPanelEdits = providePageEdits(() => guard.value?.confirmDiscard() ?? Promise.resolve(false));
/** Whether the text to review or the image to add was entered and not yet sent. */
const hasEdits = computed(
  () =>
    hasPanelEdits.value ||
    (scanText.value.trim() !== '' && scanText.value !== scannedText.value) ||
    file.value !== null ||
    provenance.value.trim() !== '',
);
/** The imported product list respects the visible search. */
const products = computed(
  () =>
    workspace.value?.products.filter((item) =>
      `${item.name} ${item.category}`.toLocaleLowerCase().includes(search.value.toLocaleLowerCase()),
    ) ?? [],
);
const { loader: productLoader, shown: shownProducts } = useShownItems({
  items: () => products.value,
  key: (item) => item.id,
  list: productList,
  query: () => search.value,
});
const {
  search: mediaSearch,
  loader: mediaLoader,
  archive,
  restore,
  remove,
} = useAssetLibrary({ list: mediaList, isArchived, isEnabled: () => tab.value === 'media' });
/** Shows the chosen file before it is uploaded. */
watch(file, (chosen, _previous, onCleanup) => {
  const address = chosen ? URL.createObjectURL(chosen) : null;
  filePicture.value = address;
  if (address) onCleanup(() => URL.revokeObjectURL(address));
});

/** Opens one view. */
function openTab(id: string) {
  opened.add(id);
  tab.value = id;
}

/** Resolves a product's image address, `null` when its image is missing. */
function productImage(item: ProductModel): string | null {
  return MarketingExtensions.productAsset(workspace.value, item);
}

/** Retains the selected file until a successful upload. */
function chooseFile(files: FileList | null) {
  file.value = files?.item(0) ?? null;
}

/** Shows the whole open library read again, where the newest image leads. */
function showNewest(): void {
  const isShown = !mediaSearch.value && !isArchived.value;
  mediaSearch.value = '';
  isArchived.value = false;
  if (isShown) void mediaLoader.refresh();
}

/** Deletes an image once the operator agrees. */
async function askRemove(asset: AssetModel): Promise<void> {
  if (await confirm.value?.confirm(createDeleteImageQuestion(asset))) await remove(asset);
}

/** Uploads an original with its explicit role and source note. */
async function upload() {
  if (!file.value || !provenance.value.trim()) {
    desk.error.value = 'Select a file and enter a source note.';
    return;
  }
  const result = await desk.upload(file.value, provenance.value, role.value);
  if (result.ok) {
    file.value = null;
    provenance.value = '';
    showNewest();
    desk.notice.value = 'Image added to the library.';
  }
}

/** Scans pasted source wording without silently accepting suggested facts. */
async function scan() {
  const text = scanText.value;
  const result = await desk.scan(text);
  if (!result.ok) return;
  scannedText.value = text;
  scanResult.value = result.value;
}
</script>

<template>
  <div class="space-y-6">
    <div>
      <p class="text-xs uppercase tracking-widest text-primary">{{ ui('Sources') }}</p>
      <h1 class="mt-2 font-editorial text-3xl">{{ ui('Products and images') }}</h1>
      <p class="mt-3 text-sm text-muted-foreground">
        {{ ui('Start with an existing product. Prepare images and source text here.') }}
      </p>
      <RightsButton
        needs="edit"
        class="mt-4 min-h-11 lg:min-h-0"
        size="sm"
        :is-disabled="desk.busy.value !== null"
        @click="desk.syncCatalogue()"
        >{{ ui('Refresh from Ocharo Catalogue') }}</RightsButton
      >
    </div>
    <div class="flex flex-wrap gap-1 rounded-xl bg-muted p-1">
      <button
        v-for="item in Tabs"
        :key="item.id"
        type="button"
        :class="[
          'min-h-11 rounded-lg px-4 py-2.5 text-xs font-semibold',
          tab === item.id ? 'bg-card shadow-sm' : 'text-muted-foreground',
        ]"
        :aria-pressed="tab === item.id"
        @click="openTab(item.id)"
      >
        {{ ui(item.label) }}
      </button>
    </div>
    <section v-if="tab === 'products'" class="space-y-5">
      <div class="flex max-w-sm items-center gap-2">
        <Icon :icon="Search" :size="17" class="text-muted-foreground" /><TextInput
          v-model="search"
          :aria-label="ui('Find a product')"
          :placeholder="ui('Find a product…')"
        />
      </div>
      <div v-if="products.length" ref="productList" class="query-region grid gap-5 sm:grid-cols-2 xl:grid-cols-3">
        <article
          v-for="(item, index) in shownProducts"
          :key="item.id"
          v-bind="productLoader.itemAttrs(index)"
          class="overflow-hidden rounded-2xl border border-border bg-card"
        >
          <div class="flex aspect-[4/3] items-center justify-center bg-muted p-6">
            <img
              v-if="productImage(item)"
              :src="AssetPictureExtensions.thumbnail(productImage(item) ?? '')"
              :alt="item.name"
              loading="lazy"
              class="h-full w-full object-contain"
              @error="AssetPictureExtensions.showOriginal($event, productImage(item) ?? '')"
            />
            <p v-else class="text-xs text-muted-foreground">{{ ui('No image') }}</p>
          </div>
          <div class="p-5">
            <div class="flex items-center justify-between gap-3">
              <h2 class="font-editorial text-xl">{{ item.name }}</h2>
              <StatusIndicator :status="item.reviewStatus" />
            </div>
            <p class="mt-3 text-sm text-muted-foreground">{{ item.material }}</p>
            <p class="mt-2 text-xs text-muted-foreground">{{ item.sizes.join(' · ') }}</p>
            <p class="mt-4 text-sm font-semibold">
              {{ ui(MarketingExtensions.formatPrice(item.price, item.currency))
              }}<span v-if="item.price !== null" class="ml-2 text-xs font-normal text-muted-foreground">{{
                ui('Single item')
              }}</span>
            </p>
            <RightsButton
              needs="edit"
              variant="outline"
              class="mt-5 min-h-11 lg:min-h-0"
              :is-full-width="true"
              @click="desk.navigate(`/posts/new?product=${item.id}`)"
              >{{ ui('Create post') }} <Icon :icon="ArrowUpRight" :size="15" class="ml-2"
            /></RightsButton>
            <details v-if="item.issues.length" class="mt-1 text-xs">
              <summary class="cursor-pointer py-3.5 text-warning">
                {{ ui('Needs review ·') }} {{ item.issues.length }}
              </summary>
              <ul class="space-y-2 leading-5 text-muted-foreground">
                <li v-for="issue in item.issues" :key="issue">{{ ui(issue) }}</li>
              </ul>
            </details>
          </div>
        </article>
      </div>
      <p v-if="!products.length" class="query-label">
        {{
          workspace?.products.length
            ? ui('No matching product found.')
            : ui('No products yet. Refresh from Ocharo Catalogue.')
        }}
      </p>
      <LoadMoreButton :loader="productLoader" />
    </section>
    <section v-if="tab === 'media'" class="grid items-start gap-6 lg:grid-cols-[1fr_320px]">
      <div class="min-w-0 space-y-4">
        <div class="flex flex-wrap items-center gap-3">
          <SearchInput
            v-model="mediaSearch"
            class="max-w-sm flex-1"
            :placeholder="ui('Find a file…')"
            :aria-label="ui('Find an image')"
          />
          <div class="flex gap-1 rounded-lg bg-muted p-1" role="group" :aria-label="ui('Images to show')">
            <button
              v-for="view in LibraryViews"
              :key="view.label"
              type="button"
              :class="[
                'min-h-11 rounded-md px-3 text-xs font-semibold lg:min-h-9',
                isArchived === view.isArchived ? 'bg-card shadow-sm' : 'text-muted-foreground',
              ]"
              :aria-pressed="isArchived === view.isArchived"
              @click="isArchived = view.isArchived"
            >
              {{ ui(view.label) }}
            </button>
          </div>
        </div>
        <DataRegion
          v-bind="mediaLoader.region.value"
          :empty-title="
            mediaSearch.trim()
              ? ui('No image matches this search.')
              : isArchived
                ? ui('No archived images.')
                : ui('No images yet. Add the first one here.')
          "
          :unavailable-title="ui('The images are not available right now')"
          @retry="mediaLoader.refresh"
        >
          <template #skeleton>
            <div class="grid gap-4 sm:grid-cols-2 xl:grid-cols-3">
              <SkeletonState v-for="index in 6" :key="index" class="aspect-square w-full" />
            </div>
          </template>
          <div ref="mediaList" class="grid gap-4 sm:grid-cols-2 xl:grid-cols-3">
            <article
              v-for="(asset, index) in mediaLoader.items.value"
              :key="asset.id"
              v-bind="mediaLoader.itemAttrs(index)"
              class="overflow-hidden rounded-xl border border-border bg-card"
            >
              <a
                :href="asset.url"
                target="_blank"
                rel="noopener noreferrer"
                class="flex aspect-square items-center justify-center bg-muted p-4"
                ><img
                  :src="AssetPictureExtensions.thumbnail(asset.url)"
                  :alt="asset.fileName"
                  loading="lazy"
                  class="h-full w-full object-contain"
                  @error="AssetPictureExtensions.showOriginal($event, asset.url)"
              /></a>
              <div class="p-4">
                <div class="flex items-start justify-between gap-2">
                  <div class="min-w-0">
                    <p class="truncate text-xs font-semibold" :title="asset.fileName">{{ asset.fileName }}</p>
                    <p class="mt-2 text-xs text-muted-foreground">
                      {{ ui(MarketingExtensions.assetRoleLabel(asset.role)) }} ·
                      {{ Math.round(asset.byteLength / 1024) }} KB
                    </p>
                  </div>
                  <AssetActionsMenu
                    class="-mt-2 -mr-2 shrink-0"
                    :file-name="asset.fileName"
                    :is-archived="isArchived"
                    @archive="archive(asset)"
                    @restore="restore(asset)"
                    @remove="askRemove(asset)"
                  />
                </div>
                <details class="text-xs text-muted-foreground">
                  <summary class="cursor-pointer py-3.5">{{ ui('Source') }}</summary>
                  <p class="leading-5">{{ asset.provenance }}</p>
                </details>
              </div>
            </article>
          </div>
        </DataRegion>
        <LoadMoreButton :loader="mediaLoader" />
      </div>
      <aside class="space-y-4 rounded-2xl border border-border bg-card p-5">
        <Icon :icon="ImagePlus" :size="24" class="text-primary" />
        <h2 class="font-editorial text-xl">{{ ui('Add image') }}</h2>
        <p class="text-xs leading-6 text-muted-foreground">
          {{ ui('For original photos, matching fabric or craftsmanship details.') }}
        </p>
        <fieldset :disabled="editRefusal !== null" class="space-y-4">
          <FilePicker
            :label="ui('Choose a file')"
            :preview="file?.name ?? ''"
            accept="image/png,image/jpeg,image/webp"
            @files-change="chooseFile"
          /><img
            v-if="filePicture"
            :src="filePicture"
            :alt="file?.name"
            class="aspect-square w-full rounded-xl bg-muted object-contain"
          /><label class="block text-xs font-semibold"
            >{{ ui('Source note')
            }}<TextInput
              v-model="provenance"
              class="mt-2"
              :aria-label="ui('Image source')"
              :placeholder="ui('Where did the image come from?')" /></label
          ><SelectPicker
            v-model="role"
            :options="UploadRoles.map((item) => ({ itemKey: item.value, value: item.value, label: item.label }))"
            ><SelectPickerTrigger :aria-label="ui('Image type')"><SelectPickerValue /></SelectPickerTrigger
            ><SelectPickerContent
              ><SelectPickerItem
                v-for="item in UploadRoles"
                :key="item.value"
                :item-key="item.value"
                :label="ui(item.label)" /></SelectPickerContent
          ></SelectPicker>
        </fieldset>
        <RightsButton
          needs="edit"
          class="min-h-11 lg:min-h-0"
          :is-disabled="!file || !provenance.trim() || desk.busy.value !== null"
          :is-loading="desk.busy.value === 'upload'"
          @click="upload"
          ><Icon :icon="Upload" :size="16" class="mr-2" />{{ ui('Add to library') }}</RightsButton
        >
      </aside>
    </section>
    <section v-if="tab === 'scan'" class="grid gap-6 lg:grid-cols-2">
      <div class="space-y-5 rounded-2xl border border-border bg-card p-6">
        <Icon :icon="FileSearch" :size="26" class="text-primary" />
        <h2 class="font-editorial text-2xl">{{ ui('Review source text') }}</h2>
        <p class="text-sm leading-7 text-muted-foreground">
          {{ ui('Paste product source text. Review extracted facts and missing details.') }}
        </p>
        <TextAreaInput
          v-model="scanText"
          :rows="9"
          :aria-label="ui('Source text to review')"
          :placeholder="ui('Material: … Size: … Price: …')"
        /><RightsButton
          needs="edit"
          :is-disabled="!scanText.trim() || desk.busy.value !== null"
          :is-loading="desk.busy.value === 'scan'"
          @click="scan"
          >{{ ui('Review text') }}</RightsButton
        >
      </div>
      <div v-if="scanResult" class="space-y-4 rounded-2xl border border-border bg-card p-6">
        <h2 class="font-editorial text-2xl">{{ ui('Review result') }}</h2>
        <p class="text-sm leading-7">{{ scanResult.summary }}</p>
        <div v-if="scanResult.suggestions.length">
          <h3 class="mb-2 text-xs font-semibold text-primary">{{ ui('Suggestions') }}</h3>
          <ul class="space-y-2 text-sm leading-6">
            <li v-for="item in scanResult.suggestions" :key="item">{{ item }}</li>
          </ul>
        </div>
        <div v-if="scanResult.issues.length" class="rounded-xl bg-warning-soft p-4">
          <h3 class="mb-2 text-xs font-semibold text-warning">{{ ui('Review') }}</h3>
          <ul class="space-y-2 text-xs leading-6">
            <li v-for="item in scanResult.issues" :key="item">{{ item }}</li>
          </ul>
        </div>
        <p class="text-xs leading-6 text-muted-foreground">
          {{ ui('Suggestions do not change product facts automatically.') }}
        </p>
      </div>
      <div
        v-else
        class="flex min-h-64 items-center justify-center rounded-2xl border border-dashed border-border p-8 text-center text-sm text-muted-foreground"
      >
        {{ ui('The result will appear here.') }}
      </div>
    </section>
    <SourceImageAnalysisPanel v-if="opened.has('analysis')" v-show="tab === 'analysis'" />
    <GenerationPanel v-if="opened.has('generate')" v-show="tab === 'generate'" />
    <ConfirmModal ref="confirm" />
    <UnsavedChangesGuard
      ref="guard"
      :is-dirty="hasEdits"
      description="Typed text is not saved yet. Keep editing, or continue without it."
    />
  </div>
</template>
