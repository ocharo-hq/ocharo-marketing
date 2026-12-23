import type { CardRenderState } from './UseCardRender';

/** Represents what an editor leaves for the next one of the same post, as its address changes after the first save. */
export interface PostHandover {
  readonly postId: string;
  readonly render: CardRenderState | null;
  readonly earlierCaptions: readonly string[];
  /** The name of the control that had the focus. */
  readonly focused: string | null;
}

/** @internal The state no editor took yet. */
let left: PostHandover | null = null;

/** Leaves an editor's unstored state for the next editor of its post. */
export function leaveHandover(handover: PostHandover): void {
  left = handover;
}

/** Takes the state left for a post, once; `null` when none was. */
export function takeHandover(postId: string | undefined): PostHandover | null {
  const handover = left?.postId === postId ? left : null;
  left = null;
  return handover;
}
