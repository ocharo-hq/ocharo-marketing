import { ref } from 'vue';

import type { ApiFailure } from '@wod-sdk-beta/fe/foundation/http';
import type { Result } from '@wod-sdk-beta/fe/foundation/results';

import { EditExtensions } from './EditExtensions';
import { FailureExtensions } from './FailureExtensions';
import { useVersionedEdit, type VersionedEditOptions, type VersionedRecord } from './UseVersionedEdit';

/** @internal The status of a write whose version is no longer the stored one. */
const ConflictStatus = 409;

/** Defines how one versioned record is read and saved. */
export interface VersionedFormOptions<
  TForm extends object,
  TStored extends VersionedRecord,
> extends VersionedEditOptions<TForm, TStored> {
  /** Reads the stored version of a record whose save was refused. */
  readonly read: (stored: TStored) => Promise<Result<TStored, ApiFailure>>;
  /** Saves the edits over the version they started from. */
  readonly save: (edits: TForm, stored: TStored) => Promise<Result<TStored, ApiFailure>>;
  /** Stores a record for the first time; without it only a stored record is saved. */
  readonly create?: (edits: TForm) => Promise<Result<TStored, ApiFailure>>;
  /** Finds the record that a create without an answer made; `null` when it was never stored. */
  readonly recover?: (lost: TForm) => Promise<Result<TStored | null, ApiFailure>>;
  /** Receives a refusal that no newer version explains. */
  readonly onRefused?: (failure: ApiFailure) => void;
}

/** Manages the edits of one stored record with their save. */
export function useVersionedForm<TForm extends object, TStored extends VersionedRecord>(
  options: VersionedFormOptions<TForm, TStored>,
) {
  const edit = useVersionedEdit(options);
  const isSaving = ref(false);

  /** @internal Takes over the record an earlier create made; `null` when nothing of it is stored. */
  async function recover(lost: TForm): Promise<boolean | null> {
    const found = await options.recover!(lost);
    if (!found.ok) {
      options.onRefused?.(found.failure);
      return false;
    }
    if (!edit.saved.value && found.value) edit.recover(found.value);
    if (edit.conflict.value) return false;
    if (!edit.saved.value) return null;
    return edit.isDirty.value ? send() : true;
  }

  /** @internal Sends the edits, and again over an earlier save of mine whose answer was lost. */
  async function send(): Promise<boolean> {
    const stored = edit.saved.value;
    if (!edit.form.value || (!stored && !options.create)) return false;
    if (!stored && edit.unheard.value && options.recover) {
      const recovered = await recover(edit.unheard.value);
      if (recovered !== null) return recovered;
    }
    const sent = EditExtensions.copy(edit.form.value);
    const result = await (stored ? options.save(sent, stored) : options.create!(sent));
    // Another record opened meanwhile: this answer is not about it.
    if (edit.saved.value !== stored) return result.ok;
    if (result.ok) {
      edit.settle(sent, result.value);
      return true;
    }
    if (result.failure.status !== ConflictStatus) {
      if (FailureExtensions.isUnheard(result.failure)) edit.miss(sent);
      options.onRefused?.(result.failure);
      return false;
    }
    const wasDirty = edit.isDirty.value;
    const current = stored && (await options.read(stored));
    if (current?.ok && edit.saved.value === stored) edit.receive(current.value);
    if (edit.conflict.value) return false;
    if (edit.saved.value === stored) {
      options.onRefused?.(result.failure);
      return false;
    }
    return edit.isDirty.value ? send() : wasDirty;
  }

  /** Saves the edits; resolves whether they are stored. */
  async function submit(): Promise<boolean> {
    if (isSaving.value || edit.conflict.value) return false;
    isSaving.value = true;
    try {
      return await send();
    } finally {
      isSaving.value = false;
    }
  }

  /** Lays the edits over the other version and saves them, unless a person has to look at the result first. */
  async function keepMine(): Promise<boolean> {
    if (isSaving.value) return false;
    const isClear = !edit.doubles.value.length;
    return edit.rebase() && isClear && submit();
  }

  return { ...edit, isSaving, submit, keepMine };
}
