import { computed, reactive, ref, shallowRef, watch } from 'vue';
import { EditExtensions } from '@ocharomarketing/connect/EditExtensions';
import { TashkentExtensions } from '@ocharomarketing/connect/TashkentExtensions';
import { useVersionedForm } from '@ocharomarketing/connect/UseVersionedForm';
import { toggleItem } from '@wod-sdk-beta/fe/foundation/collections';
import type { ApiFailure } from '@wod-sdk-beta/fe/foundation/http';
import { ResultExtensions } from '@wod-sdk-beta/fe/foundation/results';

import {
  MarketingExtensions,
  PostExtensions,
  type ChannelType,
  type DraftModel,
  type PostEditModel,
} from '../../domain/marketing';
import { postsApi } from '../../integration/posts';
import { RefusalExtensions, useMarketingWorkspace } from '../common';
import { PostEditExtensions } from './PostEditExtensions';
import { usePostActions } from './UsePostActions';

/** @internal The preset a new card starts from. */
const DefaultPresetId = 't02-bone';
/** @internal The status of a post, or of a part of it, that is gone. */
const NotFoundStatus = 404;
/** @internal The refusals the editor explains itself: something is gone, or a version moved on. */
const OwnStatuses: readonly number[] = [NotFoundStatus, 409];

/** Defines what an editor opens: a stored post, or a new one with its product and preset. */
export interface PostEditorOptions {
  readonly post: DraftModel | null;
  readonly productId?: string;
  readonly presetId?: string;
  /** The captions an earlier editor of the post replaced. */
  readonly earlierCaptions?: readonly string[];
}

/** Defines whether the channel limits of the stored version are known. */
export const LimitsState = {
  /** Refers to limits the API has not answered yet. */
  Pending: 'pending',
  Known: 'known',
  /** Refers to a read of the limits that failed. */
  Unavailable: 'unavailable',
} as const;

export type LimitsState = (typeof LimitsState)[keyof typeof LimitsState];

/** Manages the edits of one post: its saves, its review, its plans and the choice after someone else saved it. */
export function usePostEditor({ post, productId, presetId, earlierCaptions: earlier = [] }: PostEditorOptions) {
  const desk = useMarketingWorkspace();
  const actions = usePostActions();
  const edit = useVersionedForm<PostEditModel, DraftModel>({
    toForm: PostExtensions.toEdit,
    merge: PostExtensions.merge,
    read: ({ id }) => readStored(id),
    async save(edits, { id, revision }) {
      const result = await desk.updateDraft(id, PostEditExtensions.toRequest(edits, revision));
      if (!result.ok && result.failure.status === NotFoundStatus) await readStored(id);
      return result;
    },
    create: (edits) => desk.createDraft(PostEditExtensions.toRequest(edits)),
    // The desk sends an unchanged request under its first id, so this finds the post instead of making another.
    async recover(lost) {
      const result = await desk.createDraft(PostEditExtensions.toRequest(lost));
      return !result.ok && RefusalExtensions.isFinal(result.failure) ? ResultExtensions.ok(null) : result;
    },
    // The desk reports every other refusal itself, and a deleted post has its own notice.
    onRefused(failure) {
      if (OwnStatuses.includes(failure.status) && !isGone.value)
        desk.error.value = desk.failureMessage(failure) || null;
    },
  });
  const { conflict, conflictFields, overlaps, isDirty } = edit;
  if (post) edit.adopt(post);
  else edit.start(createEdit());
  /** The content on screen, the same object whichever version it holds. */
  const form = reactive(
    Object.fromEntries(
      Object.keys(edit.form.value!).map((field) => [
        field,
        computed({
          get: () => edit.form.value![field as keyof PostEditModel],
          set: (value) => Object.assign(edit.form.value!, { [field]: value }),
        }),
      ]),
    ),
  ) as unknown as PostEditModel;
  /** The latest answer about the version the edits started from, with what changes beside its content. */
  const answered = shallowRef<DraftModel | null>(null);
  /** The stored version the edits started from, `null` before the first save. */
  const stored = computed(() => {
    const [saved, latest] = [edit.saved.value, answered.value];
    return latest && saved?.id === latest.id && saved.revision === latest.revision ? latest : saved;
  });
  /** Whether the stored post is gone; the edits can only become a new one. */
  const isGone = ref(false);
  const hasLimitsFailed = ref(false);
  const limitsState = computed<LimitsState>(() => {
    if (!stored.value || stored.value.limitBreaches) return LimitsState.Known;
    return hasLimitsFailed.value ? LimitsState.Unavailable : LimitsState.Pending;
  });
  /** How many acts that end in another version are running. */
  const running = ref(0);
  /** How many of them ended; a read that started before the last one tells nothing new. */
  let endedActs = 0;
  /** Whether an act made the last read worthless, so that another one is due after it. */
  let isCheckDue = false;
  /** The captions a replacement took off the screen, the latest last. */
  const earlierCaptions = shallowRef(earlier);

  const isWorking = computed(() => running.value > 0);
  const isArchived = computed(() => Boolean(stored.value?.archivedAt));
  /** Whether what is on screen is the stored version a person reviewed. */
  const isApproved = computed(
    () => stored.value !== null && stored.value.approvedRevision === stored.value.revision && !isDirty.value,
  );
  const breaches = computed(() => stored.value?.limitBreaches ?? []);
  /** Names what the other version changed. */
  const conflictParts = computed(() => PostExtensions.partsOf(conflictFields.value as (keyof PostEditModel)[]));
  const product = computed(() => desk.workspace.value?.products.find((item) => item.id === form.productId));

  // A card shows its recipe, so a changed recipe drops the images rendered from the old one; a new version is no edit.
  watch(
    [edit.form, () => JSON.stringify(PostEditExtensions.toComposition(form))],
    ([content], [previous]) => {
      if (content !== previous || !form.boundMediaIds.length) return;
      form.mediaIds = form.mediaIds.filter((id) => !form.boundMediaIds.includes(id));
      form.boundMediaIds = [];
    },
    { flush: 'sync' },
  );

  /** Builds the content of a new post on the asked product, or the first listed one. */
  function createEdit(): PostEditModel {
    const listed = MarketingExtensions.listedProducts(desk.workspace.value);
    const chosen = listed.find((item) => item.id === productId) ?? listed[0];
    return PostExtensions.createEdit({
      title: chosen?.name ?? '',
      productId: chosen?.id ?? '',
      presetId: presetId ?? DefaultPresetId,
    });
  }

  /** Reads a stored post; one that is gone is told on the page. */
  async function readStored(id: string) {
    const result = await postsApi.getDraft(id);
    if (!result.ok && result.failure.status === NotFoundStatus && stored.value?.id === id) isGone.value = true;
    return result;
  }

  /** Lets a version replace the one on screen; a caption that goes with it can be brought back. */
  function replace(show: () => void): void {
    const { caption } = form;
    show();
    if (form.caption !== caption) keepCaption(caption);
  }

  /** Takes in a version of the post; edits are never dropped without the operator. */
  function receive(version: DraftModel): void {
    if (version.revision !== edit.saved.value?.revision) replace(() => edit.receive(version));
    if (version.revision !== edit.saved.value?.revision) return;
    const known = stored.value?.revision === version.revision ? stored.value.limitBreaches : undefined;
    answered.value = { ...version, limitBreaches: version.limitBreaches ?? known };
  }

  /** Reads the current version of the stored post, with its limits; resolves whether it was read. */
  async function check(): Promise<boolean> {
    const id = stored.value?.id;
    if (!id) return false;
    const started = endedActs;
    hasLimitsFailed.value = false;
    const result = await readStored(id);
    if (stored.value?.id !== id) return false;
    if (started !== endedActs || edit.isSaving.value) {
      isCheckDue = true;
      return checkAgain();
    }
    hasLimitsFailed.value = !result.ok && !isGone.value;
    if (result.ok) receive(result.value);
    return result.ok;
  }

  /** Repeats a read that an act overtook, once no act runs any more. */
  async function checkAgain(): Promise<boolean> {
    if (!isCheckDue || running.value > 0) return false;
    isCheckDue = false;
    return check();
  }

  /** Explains a refused act: a newer version opens its choice, anything else shows the API's reason. */
  async function explain(failure: ApiFailure): Promise<void> {
    if (!OwnStatuses.includes(failure.status)) return;
    const revision = stored.value?.revision;
    await check();
    if (conflict.value || isGone.value) return;
    if (stored.value?.revision !== revision)
      desk.notice.value = 'Someone else saved this post. Their version is shown; check it again.';
    else desk.error.value = desk.failureMessage(failure) || null;
  }

  /** Keeps an act's outcome and the edits typed meanwhile together until it ends. */
  async function work<T>(act: () => Promise<T>): Promise<T> {
    running.value++;
    try {
      return await act();
    } finally {
      running.value--;
      endedActs++;
      void checkAgain();
    }
  }

  /** Runs one save and reports it; resolves whether the edits are stored. */
  function store(send: () => Promise<boolean>): Promise<boolean> {
    return work(async () => {
      if (!form.title.trim() || !form.productId) {
        desk.error.value = 'Choose a product and enter a title.';
        return false;
      }
      if (!(await send())) return false;
      isGone.value = false;
      desk.notice.value = 'Post saved.';
      return true;
    });
  }

  /** Saves the edits, as a new post when the stored one is gone; resolves whether they are stored. */
  function save(): Promise<boolean> {
    if (isGone.value && edit.saved.value) {
      const content = EditExtensions.copy(edit.form.value);
      edit.start(PostExtensions.createEdit({ title: '', productId: '', presetId: '' }));
      edit.form.value = content;
    }
    return store(edit.submit);
  }

  /** Marks the stored version as reviewed; edits are saved first, and limits they break are shown before. */
  function approve(): Promise<void> {
    return work(async () => {
      if (isDirty.value || !stored.value || isGone.value) {
        if (!(await save())) return;
        if (isDirty.value) {
          desk.error.value = 'New changes are unsaved. Save them first.';
          return;
        }
        if (breaches.value.length) {
          desk.notice.value = 'Post saved. Check the channel limits it breaks, then mark it as reviewed.';
          return;
        }
      }
      const { id, revision } = stored.value!;
      const result = await desk.approveDraft(id, revision);
      if (!result.ok) {
        await explain(result.failure);
        return;
      }
      receive(result.value);
      desk.notice.value = 'This version of the post is reviewed.';
    });
  }

  /** Plans the reviewed version on one channel at a Tashkent time; resolves whether it was planned. */
  function plan(channel: ChannelType, wallTime: string): Promise<boolean> {
    return work(async () => {
      if (!stored.value) return false;
      const instant = TashkentExtensions.toInstant(wallTime);
      if (!instant) {
        desk.error.value = 'Choose a date and time.';
        return false;
      }
      const result = await desk.scheduleDraft(stored.value.id, stored.value.revision, channel, instant);
      if (!result.ok) {
        await explain(result.failure);
        return false;
      }
      desk.notice.value = result.value.message ?? 'Post added to the plan.';
      return true;
    });
  }

  /** Archives the stored post; the text on screen stays. */
  function archive(): Promise<void> {
    return work(async () => {
      const version = stored.value && (await actions.archive(stored.value.id));
      if (version) receive(version);
    });
  }

  /** Brings the archived post back. */
  function restore(): Promise<void> {
    return work(async () => {
      const version = stored.value && (await actions.restore(stored.value.id));
      if (version) receive(version);
    });
  }

  /** Deletes the stored post; resolves whether it is gone with its edits. */
  function remove(): Promise<boolean> {
    return work(async () => {
      if (!stored.value || !(await actions.remove(stored.value.id))) return false;
      edit.discard();
      return true;
    });
  }

  /** Copies the stored version and opens the copy. */
  async function duplicate(): Promise<void> {
    if (stored.value && !isDirty.value) await actions.duplicate(stored.value.id);
  }

  /** Selects a product; its name replaces the title unless a person wrote one. */
  function chooseProduct(id: string): void {
    if (id === form.productId) return;
    const isProposed = !form.title.trim() || form.title === product.value?.name;
    form.productId = id;
    if (isProposed) form.title = product.value?.name ?? '';
  }

  /** Adds or removes a channel; none is connected by it. */
  function toggleChannel(channel: ChannelType): void {
    form.channels = toggleItem(form.channels, channel);
  }

  function keepCaption(caption: string): void {
    if (caption.trim()) earlierCaptions.value = [...earlierCaptions.value, caption];
  }

  /** Puts a prepared caption on screen; the replaced one can be brought back. */
  function replaceCaption(caption: string): void {
    replace(() => (form.caption = caption));
  }

  /** Brings back the caption the last replacement took off the screen. */
  function undoCaption(): void {
    const caption = earlierCaptions.value.at(-1);
    if (caption === undefined) return;
    form.caption = caption;
    earlierCaptions.value = earlierCaptions.value.slice(0, -1);
  }

  return {
    form,
    stored,
    product,
    conflict,
    conflictParts,
    overlaps,
    breaches,
    limitsState,
    earlierCaptions,
    isGone,
    isWorking,
    isDirty,
    isArchived,
    isApproved,
    check,
    save,
    approve,
    plan,
    /** Lays the edits over the other version and saves them. */
    keepMine: () => store(edit.keepMine),
    /** Drops the edits for the other version. */
    takeTheirs: () => replace(edit.takeTheirs),
    archive,
    restore,
    remove,
    duplicate,
    chooseProduct,
    toggleChannel,
    replaceCaption,
    undoCaption,
  };
}

/** The handle `usePostEditor` returns. */
export type PostEditor = ReturnType<typeof usePostEditor>;
