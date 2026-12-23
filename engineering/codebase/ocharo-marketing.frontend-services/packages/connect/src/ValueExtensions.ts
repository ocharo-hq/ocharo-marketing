/** Represents a record's fields by name. */
export type Fields = Readonly<Record<string, unknown>>;

/** Extends plain JSON values with the comparisons an edited record needs. */
export const ValueExtensions = {
  isRecord(value: unknown): value is Fields {
    return typeof value === 'object' && value !== null && !Array.isArray(value);
  },

  /** Tells whether a value holds nothing: the APIs store a blank text as no text. */
  isBlank(value: unknown): boolean {
    if (value === null || value === undefined) return true;
    if (typeof value === 'string') return value.trim() === '';
    if (Array.isArray(value)) return value.length === 0;
    return ValueExtensions.isRecord(value) && Object.values(value).every(ValueExtensions.isBlank);
  },

  /** Compares two values by content: a blank one is no value, and a text's outer spaces do not count. */
  isSame(left: unknown, right: unknown): boolean {
    const { isBlank, isRecord, isSame } = ValueExtensions;
    if (isBlank(left) || isBlank(right)) return isBlank(left) && isBlank(right);
    if (typeof left === 'string' && typeof right === 'string') return left.trim() === right.trim();
    if (Array.isArray(left) && Array.isArray(right))
      return left.length === right.length && left.every((item, index) => isSame(item, right[index]));
    if (isRecord(left) && isRecord(right))
      return Object.keys({ ...left, ...right }).every((field) => isSame(left[field], right[field]));
    return left === right;
  },
} as const;
