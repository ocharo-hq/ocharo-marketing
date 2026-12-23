/** Represents one image of the library. */
export interface AssetModel {
  /** The id value. */
  id: string;

  /** The fileName value. */
  fileName: string;

  /** The contentType value. */
  contentType: string;

  /** The byteLength value. */
  byteLength: number;

  /** The sha256 value. */
  sha256: string;

  /** The provenance value. */
  provenance: string;

  /** The url value. */
  url: string;

  /** The role value. */
  role: string;

  /** When the image was stored; absent from the oldest ones. */
  createdAt?: string | null;

  /** When the image was archived; absent from an open one. */
  archivedAt?: string | null;
}
