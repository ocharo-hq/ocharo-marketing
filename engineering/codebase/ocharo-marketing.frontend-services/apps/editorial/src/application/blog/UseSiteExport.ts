import { ref } from 'vue';
import { downloadBlob } from '@wod-sdk-beta/fe/foundation/files';
import { requestFailureMessage } from '@ocharomarketing/connect/RequestFeedback';
import { blogApi } from '../../integration/blog';

/** @internal The name the export is saved under. */
const ExportFileName = 'ocharo-blog-site.zip';

/** Manages the download of the static site, one export at a time. */
export function useSiteExport() {
  const isExporting = ref(false);
  /** Why the last export gave no file; `null` when it did. */
  const exportFailure = ref<string | null>(null);

  async function exportSite(): Promise<void> {
    if (isExporting.value) return;
    isExporting.value = true;
    const result = await blogApi.exportSite();
    isExporting.value = false;
    exportFailure.value = result.ok ? null : requestFailureMessage(result.failure);
    if (result.ok) downloadBlob(result.value, ExportFileName);
  }

  return { isExporting, exportFailure, exportSite };
}
