/** Defines which images one page of the library holds; an absent filter keeps every open image. */
export interface AssetListApiRequest {
  pageNumber: number;
  pageSize: number;
  role?: string;
  isArchived?: boolean;
  /** The text the file name, the source note or the image type holds. */
  searchText?: string;
}
