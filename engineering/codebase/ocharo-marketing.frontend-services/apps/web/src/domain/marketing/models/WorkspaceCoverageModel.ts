/** Represents from when on the workspace's cut lists hold every record; a missing older one is only not listed. */
export interface WorkspaceCoverageModel {
  /** Every open post updated later is listed; `null` when all of them are. */
  readonly draftsUpdatedAfter: string | null;
  /** Every plan due later is listed; `null` when all of them are. */
  readonly schedulesAfter: string | null;
}
