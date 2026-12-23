import { ref, watch } from 'vue';

import { InquiryStatus } from '../../domain/marketing';
import { inquiriesApi } from '../../integration/inquiries';
import { useTabReturn } from './UseTabReturn';

/** @internal How many follow-ups this tab saved; each one can change the count. */
const savedInquiries = ref(0);

/** Tells every count on screen that an enquiry was saved here. */
export function announceInquirySave(): void {
  savedInquiries.value++;
}

/** Manages how many enquiries nobody has answered, `null` until known; it is read while `isAllowed`. */
export function useNewInquiryCount(isAllowed: () => boolean) {
  const count = ref<number | null>(null);
  let latest = 0;

  /** Reads the count; the last known one stays when a read fails. */
  async function load(): Promise<void> {
    const own = ++latest;
    if (!isAllowed()) {
      count.value = null;
      return;
    }
    const result = await inquiriesApi.searchInquiries({ status: InquiryStatus.New, offset: 0, limit: 1 });
    if (own === latest && result.ok) count.value = result.value.total;
  }

  watch([isAllowed, savedInquiries], () => void load(), { immediate: true });
  useTabReturn(() => void load());

  return count;
}
