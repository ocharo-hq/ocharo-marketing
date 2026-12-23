/** Represents a stretch of time: `from` belongs to it, `to` does not. */
export interface PlanRange {
  readonly from: string;
  readonly to: string;
}

/** Extends a stretch of time with what a cut list of plans leaves out of it. */
export const PlanRangeExtensions = {
  /** Finds the part in which plans may be unlisted; `null` when a list whole after `listedAfter` holds them all. */
  unlisted({ from, to }: PlanRange, listedAfter: string | null | undefined): PlanRange | null {
    if (!listedAfter || Date.parse(from) > Date.parse(listedAfter)) return null;
    const end = Math.min(Date.parse(to), Date.parse(listedAfter) + 1);
    return { from, to: new Date(end).toISOString() };
  },
} as const;
