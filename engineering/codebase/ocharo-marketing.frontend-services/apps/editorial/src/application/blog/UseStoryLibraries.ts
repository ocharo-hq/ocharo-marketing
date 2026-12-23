import { reactive, shallowRef } from 'vue';
import { requestFailureMessage } from '@ocharomarketing/connect/RequestFeedback';
import type { CatalogueProduct, MediaView, StoryOption } from '../../domain/blog/BlogModels';
import { photoRefusal } from '../../domain/blog/BlogRules';
import { blogApi } from '../../integration/blog';
import { useBlogStore } from './BlogStore';

/** Manages what a story links to: the image library, the catalogue's pieces and the other stories. */
export function useStoryLibraries() {
  const store = useBlogStore();
  const media = shallowRef<MediaView[]>([]);
  const products = shallowRef<CatalogueProduct[]>([]);
  const stories = shallowRef<StoryOption[]>([]);
  /** The lists whose last read failed; each says so where it is picked from. */
  const failed = reactive({ media: false, products: false, stories: false });

  async function loadLibraries() {
    const [images, pieces, others] = await Promise.all([blogApi.media(), blogApi.catalogue(), blogApi.list({})]);
    failed.media = !images.ok;
    failed.products = !pieces.ok;
    failed.stories = !others.ok;
    if (images.ok) media.value = images.value;
    if (pieces.ok) products.value = pieces.value;
    if (others.ok) stories.value = others.value;
  }

  /** Lists a stored image first, once. */
  function addMedia(image: MediaView) {
    media.value = [image, ...media.value.filter((other) => other.sha256 !== image.sha256)];
  }

  /** Stores one image and lists it; returns it, or `null` when it was refused. */
  async function upload(file: File): Promise<MediaView | null> {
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
    addMedia(result.value);
    return result.value;
  }

  return { media, products, stories, failed, loadLibraries, addMedia, upload };
}
