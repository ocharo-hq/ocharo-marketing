import { computed, ref, shallowRef, type Ref } from 'vue';

import { EditExtensions, type ConflictMerge } from './EditExtensions';

/** Defines a stored record whose writes are checked against the version they started from. */
export interface VersionedRecord {
  readonly revision: number;
}

/** Defines what an operator edits of a stored record. */
export interface VersionedEditOptions<TForm extends object, TStored extends VersionedRecord> {
  /** Reads the editable content of a stored version. */
  readonly toForm: (stored: TStored) => TForm;
  /** Lays two edits over each other; field by field unless the record has rules of its own. */
  readonly merge?: (base: TForm, mine: TForm, theirs: TForm) => ConflictMerge<TForm>;
}

/** Manages the edits of one versioned record, and the choice after someone else saved it first. */
export function useVersionedEdit<TForm extends object, TStored extends VersionedRecord>({
  toForm,
  merge = (base, mine, theirs) => EditExtensions.mergeFields(base, mine, theirs),
}: VersionedEditOptions<TForm, TStored>) {
  /** The stored version the edits started from, `null` for a record that is not stored. */
  const saved = shallowRef<TStored | null>(null);
  /** The content the edits started from. */
  const base = shallowRef<TForm | null>(null);
  const form = ref(null) as Ref<TForm | null>;
  /** The version someone else saved over the one the edits started from. */
  const conflict = shallowRef<TStored | null>(null);
  /** What the last save without an answer sent: it may be stored. */
  const unheard = shallowRef<TForm | null>(null);
  const isDirty = computed(() => form.value !== null && !EditExtensions.isSame(form.value, base.value));
  /** My edits over the version saved meanwhile. */
  const merged = computed(() =>
    conflict.value && form.value && base.value ? merge(base.value, form.value, toForm(conflict.value)) : null,
  );
  /** What both people changed, in words. */
  const overlaps = computed(() => merged.value?.overlaps ?? []);
  /** Their new items that may be a rewrite of mine, in words; both stay, for a person to look at. */
  const doubles = computed(() => merged.value?.doubles ?? []);
  /** The fields the other version changed. */
  const conflictFields = computed(() =>
    conflict.value && base.value ? EditExtensions.changedFields(base.value, toForm(conflict.value)) : [],
  );

  function show(stored: TStored | null, content: TForm | null): void {
    saved.value = stored;
    base.value = content;
    form.value = content && EditExtensions.copy(content);
    conflict.value = null;
    unheard.value = null;
  }

  /** Shows a stored version; edits are dropped. */
  function adopt(stored: TStored): void {
    show(stored, toForm(stored));
  }

  /** Shows the content of a record that is not stored yet. */
  function start(content: TForm): void {
    show(null, content);
  }

  /** Shows nothing; edits are dropped. */
  function clear(): void {
    show(null, null);
  }

  /** Drops the edits for the newest version known. */
  function discard(): void {
    const latest = conflict.value ?? saved.value;
    if (latest) adopt(latest);
    else show(null, base.value);
  }

  /** Lays the edits made since `from` over a stored version, or `null` when both changed the same thing. */
  function fit(from: TForm, edits: TForm, stored: TStored): TForm | null {
    const { value, overlaps: both, doubles: unsure } = merge(from, edits, toForm(stored));
    return both.length || unsure.length ? null : value;
  }

  /** Tells whether a stored version already has every change `edits` made. */
  function holds(edits: TForm, stored: TStored): boolean {
    const laid = base.value && fit(base.value, edits, stored);
    return laid !== null && EditExtensions.isSame(laid, toForm(stored));
  }

  /** Tells whether a stored version is my own save whose answer was lost, not another person's. */
  function isMine(stored: TStored): boolean {
    return unheard.value !== null && holds(unheard.value, stored);
  }

  /** Takes in a version read again; tells whether it was newer. It replaces an untouched form or waits beside edits. */
  function receive(stored: TStored): boolean {
    const known = conflict.value ?? saved.value;
    if (known && stored.revision <= known.revision) return false;
    const mine = unheard.value;
    if (mine && form.value && holds(mine, stored)) {
      if (stored.revision === (saved.value?.revision ?? 0) + 1 && fit(mine, form.value, stored)) {
        settle(mine, stored);
        return true;
      }
      base.value = mine;
    }
    if (!form.value || !isDirty.value || holds(form.value, stored)) adopt(stored);
    else conflict.value = stored;
    return true;
  }

  /** Remembers a save of `sent` that brought no version back: it may be stored all the same. */
  function miss(sent: TForm): void {
    if (!EditExtensions.isSame(sent, base.value)) unheard.value = sent;
  }

  /** Takes over the record that my create without an answer made; what was typed since stays as an edit. */
  function recover(stored: TStored): void {
    const mine = unheard.value;
    if (!mine || !form.value) return;
    base.value = mine;
    if (fit(mine, form.value, stored)) settle(mine, stored);
    else conflict.value = stored;
  }

  /** Takes the answer to a save of `sent`; text typed meanwhile stays, and a newer version waits beside it. */
  function settle(sent: TForm, stored: TStored): void {
    if (!form.value) return;
    const typed = merge(sent, form.value, toForm(stored)).value;
    const newer = conflict.value;
    adopt(stored);
    form.value = EditExtensions.copy(typed);
    if (newer) receive(newer);
  }

  /** Lays the edits over the other version, ready to be saved on it; tells whether there was one. */
  function rebase(): boolean {
    if (!conflict.value || !merged.value) return false;
    const mine = merged.value.value;
    adopt(conflict.value);
    form.value = EditExtensions.copy(mine);
    return true;
  }

  /** Drops the edits for the other version. */
  function takeTheirs(): void {
    if (conflict.value) adopt(conflict.value);
  }

  return {
    saved,
    form,
    conflict,
    overlaps,
    doubles,
    conflictFields,
    isDirty,
    unheard,
    isMine,
    adopt,
    start,
    clear,
    discard,
    receive,
    miss,
    recover,
    settle,
    rebase,
    takeTheirs,
  };
}
