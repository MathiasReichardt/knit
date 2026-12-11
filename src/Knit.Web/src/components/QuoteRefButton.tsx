import { useEffect, useState, type RefObject } from 'react'
import { createPortal } from 'react-dom'
import { TextQuote } from 'lucide-react'
import { quotable, quoteRefAt } from '../lib/quoteRef'
import { useToasts } from '../stores/toasts'

const SIZE = 28

function selectedRange(root: HTMLElement | null): Range | null {
  const sel = window.getSelection()
  if (!root || !sel || sel.rangeCount === 0 || sel.isCollapsed) return null
  const range = sel.getRangeAt(0)
  return quotable(root, range) ? range : null
}

/**
 * A floating button at a text selection in the rendered doc `rootRef`: copies
 * a quote ref (`<docRef>#<anchor> "…⟦selection⟧…"`) to point an agent at
 * the passage.
 */
export function QuoteRefButton({ rootRef, docRef }: { rootRef: RefObject<HTMLElement | null>; docRef: string }) {
  const toast = useToasts((s) => s.push)
  const [pos, setPos] = useState<{ top: number; left: number } | null>(null)

  useEffect(() => {
    let frame = 0
    const place = () => {
      frame = 0
      const range = selectedRange(rootRef.current)
      const rects = range ? Array.from(range.getClientRects()) : []
      const last = rects[rects.length - 1]
      if (!last) {
        setPos(null)
        return
      }
      setPos({
        top: Math.min(last.bottom + 4, window.innerHeight - SIZE),
        left: Math.min(Math.max(last.right - SIZE / 2, 0), window.innerWidth - SIZE),
      })
    }
    const schedule = () => {
      if (!frame) frame = requestAnimationFrame(place)
    }
    document.addEventListener('selectionchange', schedule)
    window.addEventListener('scroll', schedule, true)
    window.addEventListener('resize', schedule)
    return () => {
      document.removeEventListener('selectionchange', schedule)
      window.removeEventListener('scroll', schedule, true)
      window.removeEventListener('resize', schedule)
      cancelAnimationFrame(frame)
    }
  }, [rootRef])

  if (!pos) return null

  const copy = () => {
    const root = rootRef.current
    const range = selectedRange(root)
    const ref = root && range ? quoteRefAt(root, range, docRef) : null
    if (!ref) return
    navigator.clipboard.writeText(ref.text).then(
      () => toast('success', ref.unique ? 'Quote ref copied' : 'Quote ref copied — the passage repeats, it matches more than once'),
      () => toast('error', 'Could not copy the quote ref'),
    )
  }

  return createPortal(
    <button
      type="button"
      title="Copy quote ref"
      aria-label="Copy quote ref"
      // Keep the selection: a mousedown on a button would collapse it.
      onMouseDown={(e) => e.preventDefault()}
      onClick={copy}
      style={{ top: pos.top, left: pos.left, width: SIZE, height: SIZE }}
      className={
        'fixed z-40 inline-flex items-center justify-center rounded border shadow-sm ' +
        'border-zinc-300 bg-white text-zinc-600 hover:text-blue-600 hover:bg-zinc-100 ' +
        'dark:border-zinc-700 dark:bg-zinc-900 dark:text-zinc-300 dark:hover:bg-zinc-800'
      }
    >
      <TextQuote className="h-4 w-4" />
    </button>,
    document.body,
  )
}
