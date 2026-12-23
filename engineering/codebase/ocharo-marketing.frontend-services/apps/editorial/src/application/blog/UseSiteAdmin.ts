import { computed, reactive, ref, shallowRef } from 'vue';
import { requestFailureMessage } from '@ocharomarketing/connect/RequestFeedback';
import { useVersionedForm } from '@ocharomarketing/connect/UseVersionedForm';
import type { BrandStatus, MediaView, SettingsEnvelope, SiteSettings, StoryOption } from '../../domain/blog/BlogModels';
import { photoRefusal, settingsRefusals } from '../../domain/blog/BlogRules';
import { ConflictExtensions } from '../../domain/blog/ConflictExtensions';
import { blogApi } from '../../integration/blog';
import { BothShownNotice, useBlogStore } from './BlogStore';
import { useSiteRights } from './UseSiteRights';

/** The stories the Blog's English home page can feature. */
const FeaturedFilter = { status: 'published', publication: 'blog', language: 'en' } as const;

/** Manages the site settings with the image library, the Brand status and the stories they choose from. */
export function useSiteAdmin() {
  const store = useBlogStore();
  const { approvalRefusal } = useSiteRights();
  const media = shallowRef<MediaView[]>([]);
  const brand = shallowRef<BrandStatus | null>(null);
  const stories = shallowRef<StoryOption[]>([]);
  /** The lists whose last read failed. */
  const failed = reactive({ media: false, stories: false });
  const mediaRead = ref(false);
  const loading = ref(false);
  const versioned = useVersionedForm<SiteSettings, SettingsEnvelope>({
    toForm: (stored) => stored.settings,
    merge: ConflictExtensions.mergeSettings,
    read: () => blogApi.settings(),
    async save(edits, { revision }) {
      const written = await blogApi.saveSettings(edits, revision);
      if (!written.ok) return written;
      const current = await blogApi.settings();
      // Without a second read, the write's own answer shows what is stored.
      return current.ok ? current : written;
    },
    onRefused: (failure) => store.fail(requestFailureMessage(failure)),
  });
  const { saved, form: settings, conflict, overlaps, doubles, isDirty: dirty, isSaving: busy } = versioned;
  const refusals = computed(() =>
    settings.value ? settingsRefusals(settings.value, mediaRead.value ? media.value : null) : [],
  );
  /** Whether a save would let search engines index a site that is hidden from them now. */
  const isLaunching = computed(() => settings.value?.noIndex === false && saved.value?.settings.noIndex === true);

  async function loadSettings() {
    loading.value = true;
    try {
      const result = await blogApi.settings();
      if (result.ok) versioned.adopt(result.value);
      else store.fail(requestFailureMessage(result.failure));
      return result.ok;
    } finally {
      loading.value = false;
    }
  }
  async function loadMedia() {
    const result = await blogApi.media();
    failed.media = !result.ok;
    if (!result.ok) return store.fail(requestFailureMessage(result.failure));
    media.value = result.value;
    mediaRead.value = true;
  }
  async function loadBrand() {
    const result = await blogApi.brand();
    if (result.ok) brand.value = result.value;
    else store.fail(requestFailureMessage(result.failure));
  }
  async function loadStories() {
    const result = await blogApi.list(FeaturedFilter);
    failed.stories = !result.ok;
    if (result.ok) stories.value = result.value;
    else store.fail(requestFailureMessage(result.failure));
  }
  /** Reports a save that went through. */
  async function report(write: Promise<boolean>) {
    if (await write) store.succeed('Site settings saved.');
  }
  return {
    settings,
    media,
    brand,
    stories,
    failed,
    conflict,
    /** What both people changed since the edits started, in words. */
    overlaps,
    /** Their footer links that may be a rewrite of mine, in words. */
    doubles,
    approvalRefusal,
    busy,
    loading,
    dirty,
    refusals,
    isLaunching,
    loadMedia,
    loadStories,
    async load() {
      await Promise.all([loadSettings(), loadMedia(), loadBrand(), loadStories()]);
    },
    save: () => report(versioned.submit()),
    /** Lays the unsaved edits over the settings saved meanwhile and saves the result. */
    keepMine() {
      if (doubles.value.length) store.succeed(BothShownNotice);
      return report(versioned.keepMine());
    },
    /** Drops the unsaved edits and opens the settings saved meanwhile. */
    takeTheirs: versioned.takeTheirs,
    /** Stores one image and lists it; returns it, or `null` when it was refused. */
    async upload(file: File): Promise<MediaView | null> {
      const refusal = photoRefusal(file);
      if (refusal) {
        store.fail(refusal);
        return null;
      }
      const result = await blogApi.upload(file);
      if (!result.ok) {
        store.fail(requestFailureMessage(result.failure));
        return null;
      }
      media.value = [result.value, ...media.value.filter((image) => image.sha256 !== result.value.sha256)];
      store.succeed(`“${result.value.fileName}” is uploaded and selected. Save the settings to publish it.`);
      return result.value;
    },
  };
}
