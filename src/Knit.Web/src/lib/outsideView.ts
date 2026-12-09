/**
 * The selected item fails the pane's filter / lens: the pane has loaded its
 * rows (`shown`, null while loading) and the selection is not among them.
 * Filtering is server-side, so "among the rows" is the only test there is.
 */
export function isOutsideView(selectedId: string | null, shown: ReadonlySet<string> | null): boolean {
  return selectedId !== null && shown !== null && !shown.has(selectedId)
}

export interface OutsideStep {
  pinned: boolean
  /** The selected item was pinned and now matches: show it in place and flash it. */
  returned: string | null
  /** What to remember as pinned for the next step. */
  pinnedId: string | null
}

/**
 * One step of the pinned row's life, derived from the previous step's pinned
 * id. A pinned item that now matches "returns"; selecting another item or
 * leaving the page forgets it, so a later match never flashes out of nowhere.
 */
export function outsideStep(
  prevPinnedId: string | null,
  selectedId: string | null,
  shown: ReadonlySet<string> | null,
): OutsideStep {
  if (isOutsideView(selectedId, shown)) return { pinned: true, returned: null, pinnedId: selectedId }
  if (shown === null && prevPinnedId === selectedId) return { pinned: false, returned: null, pinnedId: prevPinnedId }
  const returned = selectedId !== null && prevPinnedId === selectedId ? selectedId : null
  return { pinned: false, returned, pinnedId: null }
}
