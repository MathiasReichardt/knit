import { useEffect, useRef } from 'react'
import { isOutsideView, outsideStep } from '../lib/outsideView'

/**
 * Whether the selected item falls outside the pane's rows, and a callback
 * when a pinned item comes back in (a filter change now matches it). Call
 * before the pane's own reveal effects, so a return arms them in the same
 * commit.
 */
export function useOutsideView(
  selectedId: string | null,
  shown: ReadonlySet<string> | null,
  onReturn: (id: string) => void,
): boolean {
  const pinnedId = useRef<string | null>(null)
  const onReturnRef = useRef(onReturn)
  useEffect(() => {
    onReturnRef.current = onReturn
  })
  useEffect(() => {
    const s = outsideStep(pinnedId.current, selectedId, shown)
    pinnedId.current = s.pinnedId
    if (s.returned) onReturnRef.current(s.returned)
  }, [selectedId, shown])
  return isOutsideView(selectedId, shown)
}
