import { useEffect, useRef } from 'react'
import { ArrowUpToLine } from 'lucide-react'
import { isTyping } from '../lib/arrowNav'
import { isTopShortcut } from '../lib/outlineNav'

// Only the most recently mounted doc answers Ctrl+Home, should two share a screen.
const mounted: symbol[] = []

/** Scrolls the doc to its first line; Ctrl+Home does the same while it is shown. */
export function TopButton({ onTop }: { onTop: () => void }) {
  const onTopRef = useRef(onTop)
  useEffect(() => {
    onTopRef.current = onTop
  })
  useEffect(() => {
    const me = Symbol('top')
    mounted.push(me)
    // In a text field Ctrl+Home moves the caret; the editor's own keymap takes it first.
    const onKey = (e: KeyboardEvent) => {
      if (mounted[mounted.length - 1] !== me || e.defaultPrevented || !isTopShortcut(e) || isTyping(e.target)) return
      e.preventDefault()
      onTopRef.current()
    }
    window.addEventListener('keydown', onKey)
    return () => {
      window.removeEventListener('keydown', onKey)
      mounted.splice(mounted.indexOf(me), 1)
    }
  }, [])
  return (
    <button
      type="button"
      onClick={() => onTop()}
      title="Top of the doc (Ctrl+Home)"
      aria-label="Top of the doc"
      aria-keyshortcuts="Control+Home Meta+Home Meta+ArrowUp"
      className="p-1 rounded text-zinc-500 hover:text-blue-600 hover:bg-zinc-100 dark:hover:bg-zinc-900"
    >
      <ArrowUpToLine className="h-4 w-4" />
    </button>
  )
}
