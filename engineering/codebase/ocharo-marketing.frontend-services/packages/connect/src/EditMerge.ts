import { ValueExtensions, type Fields } from './ValueExtensions';

/** Represents a place two people changed: a field, then an item's name or number, then that item's field. */
export type MergePath = readonly (string | number)[];

/** Defines how a list tells its items apart: by their whole value, by an id, or by fields a person can rewrite. */
export type ItemIdentity = 'value' | { readonly id: string } | { readonly fields: readonly string[] };

/** Defines how the parts of a record relate when two edits of it meet. */
export interface MergePlan {
  /** How each list tells its items apart, by the list's field; a list not named here is one value. */
  readonly lists?: Readonly<Record<string, ItemIdentity>>;
  /** The fields of the record at `path` that only make sense together. */
  readonly units?: (mine: Fields, theirs: Fields, path: MergePath) => readonly (readonly string[])[];
}

/** Represents where two edits met. */
export interface MergeNotes {
  /** Where both sides changed the same thing; the merge holds mine there. */
  readonly overlaps: readonly MergePath[];
  /** Their new items that may be a rewrite of one I changed or removed; the merge holds them beside mine. */
  readonly doubles: readonly MergePath[];
}

/** Represents two edits of a list laid over each other, and where each version's items went. */
export interface ListMergeResult<T> extends MergeNotes {
  readonly items: T[];
  /** Each item's index in `items`; a removed one has a negative number, the same in every version. */
  readonly places: Readonly<Record<'base' | 'mine' | 'theirs', readonly number[]>>;
}

/** @internal Represents one item of a merged list. */
interface Entry {
  readonly value: unknown;
  readonly isKept: boolean;
}

/** @internal Represents one edit of a list, read against the version it started from. */
interface Side {
  /** Each base item's index in the edited list, or -1 for one that is gone. */
  readonly found: readonly number[];
  readonly isReordered: boolean;
}

const { isBlank, isRecord, isSame } = ValueExtensions;

/** @internal Tells whether two values both hold something, and the same. */
const isShared = (left: unknown, right: unknown): boolean => !isBlank(left) && isSame(left, right);

/** @internal Reads one field of an item. */
const read = (item: unknown, field: string): unknown => (isRecord(item) ? item[field] : undefined);

/** @internal Reads the text that names an item to a person, or `null`. */
function nameOf(item: unknown, identity: ItemIdentity): string | null {
  if (identity === 'value') return null;
  const fields = 'id' in identity ? [identity.id] : identity.fields;
  const name = fields.map((field) => read(item, field)).find((value) => typeof value === 'string' && value.trim());
  return typeof name === 'string' ? name.trim() : null;
}

/** @internal Finds each item in another version of its list, or -1 where nothing sure says which one it is. */
function pair(items: readonly unknown[], others: readonly unknown[], identity: ItemIdentity): number[] {
  const found = items.map(() => -1);
  const free = new Set(others.keys());
  const open = () => [...items.keys()].filter((index) => found[index] === -1);
  const take = (index: number, at: number | undefined) => {
    if (at !== undefined && free.delete(at)) found[index] = at;
  };
  /** Pairs the items whose field says the same, unless either side says it twice. */
  const pairBy = (field: string) => {
    for (const index of open()) {
      const value = read(items[index], field);
      const says = (item: unknown) => isSame(read(item, field), value);
      if (isBlank(value) || open().filter((other) => says(items[other])).length > 1) continue;
      const matches = [...free].filter((at) => says(others[at]));
      if (matches.length === 1) take(index, matches[0]);
    }
  };
  if (identity !== 'value' && 'id' in identity) {
    const { id } = identity;
    const isNew = (item: unknown) => isBlank(read(item, id));
    const contentOf = (item: unknown) => (isRecord(item) ? { ...item, [id]: null } : item);
    pairBy(id);
    // An item sent without an id is known by its content once stored, and by its place in an edit made since.
    for (const index of open().filter((at) => isNew(items[at]))) {
      const stored = [...free].find((at) => isSame(contentOf(items[index]), contentOf(others[at])));
      take(index, stored ?? (free.has(index) && isNew(others[index]) ? index : undefined));
    }
    return found;
  }
  for (const index of open()) if (index in others && isSame(items[index], others[index])) take(index, index);
  for (const index of open()) {
    const twin = [...free].find((at) => isSame(items[index], others[at]));
    take(index, twin);
  }
  if (identity !== 'value') identity.fields.forEach(pairBy);
  return found;
}

/** @internal Reads one edit of a list against the version it started from. */
function readSide(base: readonly unknown[], items: readonly unknown[], identity: ItemIdentity): Side {
  const found = pair(base, items, identity);
  const places = found.filter((at) => at !== -1);
  return { found, isReordered: places.some((at, index) => index > 0 && at < places[index - 1]!) };
}

/** @internal Tells whether both edits moved the items they share, each to another order. */
function isMovedTwice(mine: Side, theirs: Side): boolean {
  if (!mine.isReordered || !theirs.isReordered) return false;
  const shared = [...mine.found.keys()].filter((index) => mine.found[index] !== -1 && theirs.found[index] !== -1);
  const orderIn = ({ found }: Side) => [...shared].sort((a, b) => found[a]! - found[b]!);
  return !isSame(orderIn(mine), orderIn(theirs));
}

/** @internal Finds the base items an added item may be a rewrite of: the ones gone from the place it stands in. */
function goneAt(at: number, { found, isReordered }: Side): number[] {
  const gone = [...found.keys()].filter((index) => found[index] === -1);
  // In a reordered list no place says what stood there.
  if (isReordered) return gone;
  const kept = [...found.keys()].filter((index) => found[index] !== -1);
  const previous = kept.filter((index) => found[index]! < at).at(-1) ?? -1;
  const next = kept.find((index) => found[index]! > at) ?? found.length;
  return gone.filter((index) => index > previous && index < next);
}

/** @internal Lists an edited list's entries with each base item gone from it behind the one it followed. */
function withGone(entries: readonly Entry[], base: readonly Entry[]): Entry[] {
  const lined = [...entries];
  base.forEach((entry, index) => {
    if (!lined.includes(entry)) lined.splice(index ? lined.indexOf(base[index - 1]!) + 1 : 0, 0, entry);
  });
  return lined;
}

/** @internal Lines up the entries of both edits: one's order, each other entry behind the one it followed. */
function lineUp(first: readonly Entry[], second: readonly Entry[]): Entry[] {
  const lined = [...first];
  second.forEach((entry, index) => {
    if (!lined.includes(entry)) lined.splice(index ? lined.indexOf(second[index - 1]!) + 1 : 0, 0, entry);
  });
  return lined.filter(({ isKept }) => isKept);
}

/** Creates a merge that lays two edits over each other and notes where they met. */
export function createEditMerge(plan: MergePlan) {
  const overlaps: MergePath[] = [];
  const doubles: MergePath[] = [];

  /** Merges one value; mine stands where both changed it. */
  function value(base: unknown, mine: unknown, theirs: unknown, path: MergePath): unknown {
    if (isSame(base, mine)) return theirs;
    if (isSame(base, theirs) || isSame(mine, theirs)) return mine;
    if (isRecord(mine) && isRecord(theirs)) return fields(isRecord(base) ? base : {}, mine, theirs, path);
    const identity = plan.lists?.[String(path.at(-1))];
    if (identity && [base, mine, theirs].every((side) => Array.isArray(side) || isBlank(side))) {
      const [from, left, right] = [base, mine, theirs].map((side) => (Array.isArray(side) ? side : []));
      return list(from!, left!, right!, path, identity).items;
    }
    overlaps.push(path);
    return mine;
  }

  function fields(base: Fields, mine: Fields, theirs: Fields, path: MergePath): Fields {
    const merged: Record<string, unknown> = {};
    for (const unit of plan.units?.(mine, theirs, path) ?? []) {
      const [from, left, right] = [base, mine, theirs].map((side) => unit.map((field) => side[field]));
      const isMine = !isSame(from, left);
      if (isMine && !isSame(from, right) && !isSame(left, right)) overlaps.push([...path, unit[0]!]);
      for (const field of unit) merged[field] = (isMine ? mine : theirs)[field];
    }
    for (const field of Object.keys({ ...theirs, ...mine }))
      if (!(field in merged)) merged[field] = value(base[field], mine[field], theirs[field], [...path, field]);
    return merged;
  }

  /** Merges a list item by item; an item nothing sure pairs stays as one of its own. */
  function list(
    base: readonly unknown[],
    mine: readonly unknown[],
    theirs: readonly unknown[],
    path: MergePath,
    identity: ItemIdentity,
  ): ListMergeResult<unknown> {
    const [left, right] = [readSide(base, mine, identity), readSide(base, theirs, identity)];
    const mineEntries: Entry[] = [];
    const theirEntries: Entry[] = [];
    const placeIn = (items: readonly unknown[], at: number): MergePath => [
      ...path,
      nameOf(items[at], identity) ?? at + 1,
    ];
    /** Whether I changed or removed each base item. */
    const isTouched: boolean[] = [];
    const baseEntries = base.map((item, index): Entry => {
      const [inMine, inTheirs] = [left.found[index]!, right.found[index]!];
      const isMineChanged = inMine !== -1 && !isSame(item, mine[inMine]);
      const isTheirsChanged = inTheirs !== -1 && !isSame(item, theirs[inTheirs]);
      isTouched[index] = inMine === -1 || isMineChanged;
      const isKeptByBoth = inMine !== -1 && inTheirs !== -1;
      // What one person removed and the other changed stays as I left it.
      if (!isKeptByBoth && (isMineChanged || isTheirsChanged)) overlaps.push(placeIn(base, index));
      const entry: Entry = {
        value: isKeptByBoth ? value(item, mine[inMine], theirs[inTheirs], placeIn(base, index)) : mine[inMine],
        isKept: isKeptByBoth || isMineChanged,
      };
      if (inMine !== -1) mineEntries[inMine] = entry;
      if (inTheirs !== -1) theirEntries[inTheirs] = entry;
      return entry;
    });

    const myNew = [...mine.keys()].filter((at) => !mineEntries[at]);
    const theirNew = [...theirs.keys()].filter((at) => !theirEntries[at]);
    // Two people can add different items under one name; only one id, or one content, makes them one.
    const twins = pair(
      myNew.map((at) => mine[at]),
      theirNew.map((at) => theirs[at]),
      identity !== 'value' && 'id' in identity ? identity : 'value',
    );
    myNew.forEach((at, index) => {
      const twin = theirNew[twins[index]!];
      const isTwin = twin !== undefined;
      mineEntries[at] = {
        value: isTwin ? value(undefined, mine[at], theirs[twin], placeIn(mine, at)) : mine[at],
        isKept: true,
      };
      if (isTwin) theirEntries[twin] = mineEntries[at];
    });
    const mineAlone = myNew.filter((_, index) => twins[index] === -1);
    const theirAlone = theirNew.filter((at) => !theirEntries[at]);
    for (const at of theirAlone) theirEntries[at] = { value: theirs[at], isKept: true };

    const [myLine, theirLine] = [withGone(mineEntries, baseEntries), withGone(theirEntries, baseEntries)];
    const lined = left.isReordered ? lineUp(myLine, theirLine) : lineUp(theirLine, myLine);
    if (identity !== 'value' && isMovedTwice(left, right)) overlaps.push(path);
    if (identity !== 'value' && 'fields' in identity) {
      // What stands where an item is gone may be a rewrite of it.
      for (const at of mineAlone)
        for (const index of goneAt(at, left)) if (right.found[index] === -1) overlaps.push(placeIn(base, index));
      const isLikeMine = (item: unknown) =>
        identity.fields.some((field) => mineAlone.some((at) => isShared(read(mine[at], field), read(item, field))));
      for (const at of theirAlone)
        if (goneAt(at, right).some((index) => isTouched[index]) || isLikeMine(theirs[at]))
          doubles.push([...path, nameOf(theirs[at], identity) ?? lined.indexOf(theirEntries[at]!) + 1]);
    }
    const placeOf = (entry: Entry) => (entry.isKept ? lined.indexOf(entry) : -1 - baseEntries.indexOf(entry));
    return {
      items: lined.map((entry) => entry.value),
      overlaps,
      doubles,
      places: { base: baseEntries.map(placeOf), mine: mineEntries.map(placeOf), theirs: theirEntries.map(placeOf) },
    };
  }

  return { value, list, overlaps, doubles };
}
