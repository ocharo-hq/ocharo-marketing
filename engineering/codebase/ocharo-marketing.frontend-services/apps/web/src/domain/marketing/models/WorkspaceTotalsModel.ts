/** Represents how many records Marketing holds, beyond what the workspace lists. */
export interface WorkspaceTotalsModel {
  products: number;
  /** The images nobody archived. */
  assets: number;
  /** The posts nobody archived. */
  drafts: number;
  schedules: number;
  generationJobs: number;
  publicationOperations: number;
}
