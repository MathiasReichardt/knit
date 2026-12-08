import { useState } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { RefreshCw, RefreshCwOff, X } from 'lucide-react'
import { api, qk } from '../api/client'

/**
 * The server can't push every change: the watch on .knit/ failed or stopped,
 * or .knit/ is on a network volume whose other writers it never hears of.
 * Views stay correct when fetched; they just don't follow edits on their own.
 */
export function LiveUpdatesBanner() {
  const client = useQueryClient()
  const health = useQuery({ queryKey: qk.health, queryFn: api.health })
  const live = health.data?.liveUpdates
  const [dismissed, setDismissed] = useState<string | null>(null)

  if (!live || (live.state !== 'unreliable' && live.state !== 'unavailable')) return null
  const key = `${live.state}:${live.reason ?? ''}`
  if (dismissed === key) return null

  const text = live.state === 'unavailable'
    ? `Live updates are off — ${live.reason ?? 'the server cannot watch .knit/.'} Refresh to see changes.`
    : live.reason ?? 'Live updates may miss edits made from another machine. Refresh to see changes.'

  return (
    <div
      role="status"
      className="flex items-center gap-2 border-b border-amber-300 bg-amber-50 px-4 py-2 text-sm text-amber-900 dark:border-amber-900/60 dark:bg-amber-950/40 dark:text-amber-200"
    >
      <RefreshCwOff className="h-4 w-4 shrink-0" aria-hidden />
      <span className="min-w-0 flex-1">{text}</span>
      <button
        type="button"
        onClick={() => void client.invalidateQueries()}
        className="inline-flex shrink-0 items-center gap-1.5 rounded-md bg-amber-100 px-2 py-1 font-medium hover:bg-amber-200 dark:bg-amber-900/40 dark:hover:bg-amber-900/60"
      >
        <RefreshCw className="h-3.5 w-3.5" aria-hidden />
        Refresh
      </button>
      <button
        type="button"
        onClick={() => setDismissed(key)}
        title="Dismiss"
        aria-label="Dismiss"
        className="shrink-0 rounded-md p-1 hover:bg-amber-100 dark:hover:bg-amber-900/40"
      >
        <X className="h-4 w-4" aria-hidden />
      </button>
    </div>
  )
}
