/** Defines which posts one page of the list holds; an absent filter keeps every open post. */
export interface DraftListApiRequest {
  pageNumber: number;
  pageSize: number;
  status?: string;
  isArchived?: boolean;
  /** The text the title holds. */
  searchText?: string;
}
