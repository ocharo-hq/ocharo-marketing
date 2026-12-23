import { computed, proxyRefs } from 'vue';
import { useVersionedForm } from '@ocharomarketing/connect/UseVersionedForm';
import type { ApiFailure } from '@wod-sdk-beta/fe/foundation/http';

import type { InquiryModel, InquiryStatus } from '../../domain/marketing';
import { inquiriesApi } from '../../integration/inquiries';
import { InquiryExtensions } from './InquiryExtensions';

/** Names one text an operator edits. */
type FollowUpText = keyof Pick<InquiryModel, 'note' | 'assignedTo' | 'nextStep'>;

/** Represents one enquiry on the page: its stored version, the operator's edits and the state of their save. */
export type InquiryEdit = ReturnType<typeof createInquiryEdit>;

/** Creates the edits of one enquiry; `onRefused` receives each failure the edits cannot settle by themselves. */
export function createInquiryEdit(inquiry: InquiryModel, onRefused: (failure: ApiFailure) => void) {
  const versioned = useVersionedForm<InquiryModel, InquiryModel>({
    // One instant is written in one way, so that a time saved here and read back is no change.
    toForm: (stored) => ({ ...stored, followUpAt: InquiryExtensions.toInstant(stored.followUpAt) }),
    read: ({ id }) => inquiriesApi.getInquiry(id),
    save: ({ id, revision, status, note, assignedTo, followUpAt, nextStep }) =>
      inquiriesApi.updateInquiry(id, {
        expectedRevision: revision,
        status,
        note,
        followUp: { assignedTo, followUpAt, nextStep },
      }),
    onRefused,
  });
  const { saved, form, conflict, isSaving, isDirty } = versioned;
  versioned.adopt(inquiry);
  /** The newest version known to be stored. */
  const stored = computed(() => conflict.value ?? saved.value ?? inquiry);
  /** Whether edits are unsaved, on their way or waiting for the operator's choice. */
  const isOpen = computed(() => isDirty.value || isSaving.value || conflict.value !== null);

  /** Takes in the enquiry as a read answered it; edits stay, and a newer version beside them is a conflict. */
  function receive(read: InquiryModel): void {
    if (!isSaving.value) versioned.receive(read);
  }

  return proxyRefs({
    id: inquiry.id,
    stored,
    form,
    conflict,
    conflictFields: versioned.conflictFields,
    overlaps: versioned.overlaps,
    isSaving,
    isDirty,
    isOpen,

    receive,

    /** Looks whether someone else saved the enquiry since it was read. */
    async recheck(): Promise<void> {
      const current = await inquiriesApi.getInquiry(inquiry.id);
      if (current.ok) receive(current.value);
    },

    setStatus(status: InquiryStatus): void {
      if (form.value) form.value.status = status;
    },

    /** Writes one text; an emptied one is no value. */
    write(field: FollowUpText, text: string): void {
      if (form.value) form.value[field] = text || null;
    },

    /** Sets when the follow-up is due, `null` for no date. */
    schedule(instant: string | null): void {
      if (form.value) form.value.followUpAt = InquiryExtensions.toInstant(instant);
    },

    discard: versioned.discard,
    takeTheirs: versioned.takeTheirs,
    /** Saves the edits; resolves whether they are stored. */
    submit: async () => isDirty.value && versioned.submit(),
    /** Saves the edits over the version someone else saved. */
    keepMine: versioned.keepMine,
  });
}
