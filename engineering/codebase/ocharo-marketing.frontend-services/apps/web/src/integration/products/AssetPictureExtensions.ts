/** Extends a stored image's address with its small picture. */
export const AssetPictureExtensions = {
  /** Resolves the address of the small WebP the API serves for lists. */
  thumbnail(url: string): string {
    return `${url}/preview`;
  },

  /** Loads the original into a picture the API made no preview for; once, so a missing file stays missing. */
  showOriginal(event: Event, url: string): void {
    const picture = event.target as HTMLImageElement;
    if (picture.getAttribute('src') === AssetPictureExtensions.thumbnail(url)) picture.setAttribute('src', url);
  },
} as const;
