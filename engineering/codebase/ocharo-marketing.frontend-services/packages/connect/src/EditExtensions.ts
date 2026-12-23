import { createEditMerge, type ListMergeResult, type MergeNotes, type MergePath, type MergePlan } from './EditMerge';
import { ValueExtensions } from './ValueExtensions';

export type { ItemIdentity, ListMergeResult, MergeNotes, MergePath, MergePlan } from './EditMerge';

/** Represents two edits laid over each other. */
export interface MergeResult<T> extends MergeNotes {
  readonly value: T;
}

/** Represents my edits over the version saved meanwhile. */
export interface ConflictMerge<T> {
  readonly value: T;
  /** What both people changed, in words; `value` holds mine there. */
  readonly overlaps: readonly string[];
  /** Their new items that may be a rewrite of one I changed or removed, in words; `value` holds them beside mine. */
  readonly doubles: readonly string[];
}

/** Extends an edited record with the reads a save conflict needs. */
export const EditExtensions = {
  isSame: ValueExtensions.isSame,

  /** Copies a record of plain values, so that an edit never reaches the original. */
  copy<T>(value: T): T {
    return JSON.parse(JSON.stringify(value)) as T;
  },

  /** Lists the fields that differ between two versions of a record. */
  changedFields<T extends object>(from: T, to: T): (keyof T & string)[] {
    const fields = Object.keys({ ...from, ...to }) as (keyof T & string)[];
    return fields.filter((field) => !ValueExtensions.isSame(from[field], to[field]));
  },

  /** Lays the edits made since `base` over `theirs`, field by field and item by item. */
  merge<T extends object>(base: T, mine: T, theirs: T, plan: MergePlan = {}): MergeResult<T> {
    const { value, overlaps, doubles } = createEditMerge(plan);
    return { value: value(base, mine, theirs, []) as T, overlaps, doubles };
  },

  /** Lays the edits made since `base` over `theirs`, naming where they met by the record's own fields. */
  mergeFields<T extends object>(base: T, mine: T, theirs: T, plan?: MergePlan): ConflictMerge<T> {
    const { value, overlaps, doubles } = EditExtensions.merge(base, mine, theirs, plan);
    const named = (paths: readonly MergePath[]) => [...new Set(paths.map(([field]) => String(field)))];
    return { value, overlaps: named(overlaps), doubles: named(doubles) };
  },

  /** Lays the edits of a list over each other; `field` names it in the plan and in the notes. */
  mergeList<T>(base: readonly T[], mine: readonly T[], theirs: readonly T[], field: string, plan: MergePlan) {
    const identity = plan.lists?.[field] ?? 'value';
    return createEditMerge(plan).list(base, mine, theirs, [field], identity) as ListMergeResult<T>;
  },
} as const;
