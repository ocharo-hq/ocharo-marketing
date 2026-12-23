<script setup lang="ts">
import { computed, nextTick, onMounted, ref, useTemplateRef, watch } from 'vue';
import { useRouter } from 'vue-router';
import { ArrowLeft, CalendarPlus, Check, Download } from 'lucide-vue-next';

import { downloadBlob } from '@wod-sdk-beta/fe/foundation/files';
import { Icon } from '@wod-sdk-beta/fe/foundation/icons';
import { Button } from '@wod-sdk-beta/fe/presentation/actions';
import { Alert } from '@wod-sdk-beta/fe/presentation/feedback';
import ConfirmModal from '@ocharomarketing/connect/ConfirmModal.vue';
import RightsButton from '@ocharomarketing/connect/RightsButton.vue';
import SaveConflictAlert from '@ocharomarketing/connect/SaveConflictAlert.vue';
import UnsavedChangesGuard from '@ocharomarketing/connect/UnsavedChangesGuard.vue';
import { useRights } from '@ocharomarketing/connect/UseRights';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { useMarketingWorkspace } from '../../../application/common';
import { leaveHandover, takeHandover, useCardRender, usePostEditor } from '../../../application/posts';
import type { DraftModel } from '../../../domain/marketing';
import StatusIndicator from '../../common/StatusIndicator.vue';
import PostMediaPicker from '../PostMediaPicker.vue';
import CardRecipeFields from './CardRecipeFields.vue';
import CardRenderPanel from './CardRenderPanel.vue';
import PlanPostModal from './PlanPostModal.vue';
import PostActionsMenu from './PostActionsMenu.vue';
import PostImages from './PostImages.vue';
import PostProductPicker from './PostProductPicker.vue';
import PostTextPanel from './PostTextPanel.vue';

/** Defines props for the editor of one post. */
interface PostEditorProps {
  /** The stored post, `null` for a new one. */
  readonly post: DraftModel | null;
  /** The product a new post starts with. */
  readonly productId?: string;
  /** The template a new post starts with. */
  readonly presetId?: string;
}

/** Renders the editor of a post: its card, its reviewed text and what may happen to it next. */
defineOptions({ name: 'PostEditor' });
/** @internal The English sources of who may review and plan a post. */
const ReviewersOnly = 'Only people with approval access can mark a post as reviewed.';
const PlannersOnly = 'Only people with approval access can plan a post.';
/** @internal The controls that can take the focus back. */
const Focusable = 'button, input, textarea, [role="combobox"]';
const props = defineProps<PostEditorProps>();
const { t } = useUiLocale();
const { editRefusal } = useRights();
const router = useRouter();
const desk = useMarketingWorkspace();
const handover = takeHandover(props.post?.id);
const editor = usePostEditor({
  post: props.post,
  productId: props.productId,
  presetId: props.presetId,
  earlierCaptions: handover?.earlierCaptions,
});
const { form, stored, product, conflict, conflictParts, overlaps, breaches, isGone, isWorking } = editor;
const {
  isDirty,
  isArchived,
  isApproved,
  earlierCaptions,
  save,
  approve,
  keepMine,
  takeTheirs,
  archive,
  restore,
  duplicate,
} = editor;
const render = useCardRender(form, handover?.render ?? null);
const isPlanOpen = ref(false);
const root = useTemplateRef<HTMLElement>('root');
const confirm = useTemplateRef<InstanceType<typeof ConfirmModal>>('confirm');
const isBusy = computed(() => desk.busy.value !== null);
/** Whether another version, or none, stands where the edits would go. */
const isBlocked = computed(() => conflict.value !== null || isGone.value || isArchived.value);
/** Whether the post was stored under another address than the open one, with nothing left to save. */
const isMisplaced = computed(
  () =>
    stored.value !== null && stored.value.id !== props.post?.id && !isDirty.value && !isWorking.value && !isBusy.value,
);

watch(isMisplaced, (misplaced) => misplaced && openOwnAddress(), { flush: 'post' });
onMounted(() => {
  if (handover) restoreFocus(handover.focused);
  if (props.post && !props.post.limitBreaches) void editor.check();
});

/** Names a control as its reader knows it. */
function nameOf(control: Element): string {
  return control.getAttribute('aria-label') ?? control.textContent?.trim() ?? '';
}

/** Moves to the stored post's own address, so a reload opens it; the page there takes over what is not stored. */
async function openOwnAddress(): Promise<void> {
  const id = stored.value?.id;
  if (!id) return;
  const active = document.activeElement;
  leaveHandover({
    postId: id,
    render: render.state.value,
    earlierCaptions: earlierCaptions.value,
    focused: active && root.value?.contains(active) ? nameOf(active) : null,
  });
  await router.replace(`/posts/${encodeURIComponent(id)}`);
}

/** Puts the focus back on the control that had it at the earlier address. */
function restoreFocus(name: string | null): void {
  if (name === null) return;
  const control = [...(root.value?.querySelectorAll<HTMLElement>(Focusable) ?? [])].find(
    (item) => nameOf(item) === name,
  );
  control?.focus({ preventScroll: true });
}

/** Puts the reviewed image text on screen; the replaced caption can be brought back. */
function useReviewedCopy(): void {
  const copy = desk.reviewedCopy.value;
  if (!copy) return;
  editor.replaceCaption(copy.text);
  desk.reviewedCopy.value = null;
}

/** Downloads the reviewed version with its original images. */
async function exportPost(): Promise<void> {
  if (!stored.value || !isApproved.value) return;
  const { id } = stored.value;
  const result = await desk.exportDraft(id);
  if (!result.ok) return;
  downloadBlob(result.value, `ocharo-post-${id}.zip`);
  desk.notice.value = 'Post package downloaded.';
}

/** Deletes the post once the operator agrees. */
async function askRemove(): Promise<void> {
  const accepted = await confirm.value?.confirm({
    title: 'Delete this post?',
    description: 'Its text, its earlier versions and its card recipe are removed for good. The images stay.',
    action: 'Delete post',
  });
  if (!accepted || !(await editor.remove())) return;
  // The guard must see the edits gone before the page is left.
  await nextTick();
  desk.navigate('/posts');
}
</script>

<template>
  <div ref="root" class="space-y-6">
    <div
      v-if="desk.reviewedCopy?.value"
      class="flex flex-wrap items-center justify-between gap-4 rounded-xl border border-primary/20 bg-primary-soft p-4"
    >
      <div>
        <p class="text-sm font-semibold">{{ t('Reviewed image analysis text') }}</p>
        <p class="mt-2 whitespace-pre-wrap break-words text-xs leading-6">{{ desk.reviewedCopy.value.text }}</p>
        <p class="mt-2 text-[11px] text-muted-foreground">
          {{
            t('Source analysis · revision {revision}. Save and review the post separately after adding it.', {
              revision: desk.reviewedCopy.value.revision,
            })
          }}
        </p>
      </div>
      <div class="flex flex-wrap gap-2">
        <Button size="sm" class="min-h-11 lg:min-h-0" @click="useReviewedCopy">{{ t('Add to post caption') }}</Button
        ><Button size="sm" variant="ghost" class="min-h-11 lg:min-h-0" @click="desk.reviewedCopy.value = null">{{
          t('Close')
        }}</Button>
      </div>
    </div>

    <div class="flex flex-wrap items-center justify-between gap-4">
      <div>
        <button
          type="button"
          class="inline-flex min-h-11 items-center gap-2 text-xs text-muted-foreground lg:min-h-8"
          @click="desk.navigate('/posts')"
        >
          <Icon :icon="ArrowLeft" :size="14" />{{ t('Back to posts') }}
        </button>
        <h1 class="mt-1 font-editorial text-3xl">{{ stored ? t('Edit post') : t('New post') }}</h1>
      </div>
      <div class="flex flex-wrap items-center gap-3">
        <StatusIndicator v-if="stored" :status="isApproved ? 'approved' : 'draft'" />
        <span v-if="isDirty" class="text-xs text-warning">{{ t('Unsaved') }}</span>
        <PostActionsMenu
          v-if="stored && !isGone"
          :title="stored.title"
          :is-archived="isArchived"
          :is-disabled="isBusy"
          :has-edits="isDirty"
          @duplicate="duplicate"
          @archive="archive"
          @restore="restore"
          @remove="askRemove"
        />
        <RightsButton
          needs="edit"
          class="min-h-11 lg:min-h-9"
          :is-loading="desk.busy.value === 'save'"
          :is-disabled="isBusy || isBlocked"
          @click="save"
          >{{ t('Save') }}</RightsButton
        >
      </div>
    </div>
    <p v-if="editRefusal" class="text-xs text-warning">{{ t(editRefusal) }}</p>

    <SaveConflictAlert
      v-if="conflict"
      title="Someone else saved this post"
      :changed="conflictParts"
      :overlaps="overlaps"
      :keep-refusal="editRefusal"
      :is-busy="isBusy || isWorking"
      @keep="keepMine"
      @take="takeTheirs"
    />
    <Alert
      v-else-if="isGone"
      severity="warning"
      :title="t('This post was deleted')"
      :description="t('Your text is still here. Save it as a new post to keep it.')"
    >
      <template #actions>
        <RightsButton needs="edit" size="sm" class="min-h-11 lg:min-h-0" :is-disabled="isBusy" @click="save">{{
          t('Save as a new post')
        }}</RightsButton>
      </template>
    </Alert>
    <Alert
      v-else-if="isArchived"
      severity="info"
      :title="t('This post is archived')"
      :description="t('Restore it to save, review or plan it.')"
    >
      <template #actions>
        <RightsButton
          needs="edit"
          size="sm"
          variant="outline"
          class="min-h-11 lg:min-h-0"
          :is-disabled="isBusy"
          @click="restore"
          >{{ t('Restore') }}</RightsButton
        >
      </template>
    </Alert>

    <div class="grid items-start gap-5 xl:grid-cols-[250px_minmax(280px,1fr)_330px]">
      <aside class="space-y-5 rounded-2xl border border-border bg-card p-5">
        <div>
          <h2 class="text-sm font-semibold">{{ t('1. Product') }}</h2>
          <p class="mt-2 text-xs leading-5 text-muted-foreground">{{ t('Start with the front view.') }}</p>
        </div>
        <fieldset :disabled="editRefusal !== null" class="space-y-5">
          <PostProductPicker :editor="editor" />
          <CardRecipeFields :editor="editor" />
        </fieldset>
      </aside>
      <CardRenderPanel :editor="editor" :render="render" />
      <aside class="space-y-5 rounded-2xl border border-border bg-card p-5">
        <h2 class="text-sm font-semibold">{{ t('3. Text and review') }}</h2>
        <PostTextPanel :editor="editor" />
        <div v-if="product" class="border-t border-border pt-4">
          <p class="text-xs font-semibold">{{ t('Product information') }}</p>
          <p class="mt-2 text-xs leading-5 text-muted-foreground">
            {{ [product.material, product.sizes.join(', ')].filter(Boolean).join(' · ') }}
          </p>
          <StatusIndicator class="mt-2" :status="product.reviewStatus" />
          <ul v-if="product.issues.length" class="mt-3 space-y-1 text-xs leading-5 text-warning">
            <li v-for="issue in product.issues" :key="issue">{{ t(issue) }}</li>
          </ul>
        </div>
        <PostMediaPicker v-model="form.mediaIds" :product-asset-ids="product?.assetIds ?? []" :breaches="breaches" />
        <PostImages :media-ids="form.mediaIds" :breaches="breaches" />
        <div class="space-y-2 border-t border-border pt-4">
          <RightsButton
            needs="approve"
            :approvers-only="ReviewersOnly"
            :is-full-width="true"
            class="min-h-11"
            :is-disabled="isBusy || isBlocked || isApproved"
            :is-loading="desk.busy.value === 'approve'"
            @click="approve"
            ><Icon :icon="Check" :size="16" class="mr-2" />{{
              isApproved ? t('This version was reviewed') : t('Mark as reviewed')
            }}</RightsButton
          >
          <div class="grid grid-cols-2 gap-2">
            <Button
              variant="outline"
              class="min-h-11"
              :is-disabled="!isApproved || isBusy"
              :is-loading="desk.busy.value === 'export'"
              @click="exportPost"
              ><Icon :icon="Download" :size="15" class="mr-2" />{{ t('Export') }}</Button
            ><RightsButton
              needs="approve"
              :approvers-only="PlannersOnly"
              variant="outline"
              class="min-h-11"
              :is-disabled="!isApproved || isBusy || isBlocked"
              @click="isPlanOpen = true"
              ><Icon :icon="CalendarPlus" :size="15" class="mr-2" />{{ t('To plan') }}</RightsButton
            >
          </div>
          <p v-if="!isApproved" class="text-xs leading-5 text-muted-foreground">
            {{ t('Export and planning open once this version is reviewed.') }}
          </p>
        </div>
      </aside>
    </div>
    <UnsavedChangesGuard
      :is-dirty="isDirty || isWorking"
      description="Save the text and chosen variant, or leave the page."
    />
    <PlanPostModal v-model:open="isPlanOpen" :editor="editor" />
    <ConfirmModal ref="confirm" />
  </div>
</template>
