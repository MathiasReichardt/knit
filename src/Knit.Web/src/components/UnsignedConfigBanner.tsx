import { useEffect, useRef, useState } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { ShieldAlert } from 'lucide-react'
import { api, qk } from '../api/client'
import { CopyCommandIconButton } from './CopyButton'
import { InlinePopover } from './inline/InlinePopover'

const TRUST = 'knit trust'

/**
 * A config.local.json this machine did not sign stops every API call, so each
 * view shows only its own error. This names the cause on every view until it
 * is settled — by a person at a terminal, never from here.
 */
export function UnsignedConfigBanner() {
  const client = useQueryClient()
  const root = useQuery({ queryKey: qk.root, queryFn: api.root, staleTime: Infinity })
  const unsigned = root.data?.unsigned ?? null
  const [anchor, setAnchor] = useState<HTMLButtonElement | null>(null)
  const [open, setOpen] = useState(false)

  // Settled (trusted or deleted): every view refused while it lasted.
  const was = useRef(unsigned)
  useEffect(() => {
    if (was.current && !unsigned) void client.invalidateQueries()
    was.current = unsigned
  }, [unsigned, client])

  useEffect(() => {
    if (!open) return
    const onKey = (e: KeyboardEvent) => { if (e.key === 'Escape') setOpen(false) }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [open])

  if (!unsigned) return null

  return (
    <div
      role="alert"
      className="flex items-center gap-2 border-b border-amber-300 bg-amber-50 px-4 py-2 text-sm text-amber-900 dark:border-amber-900/60 dark:bg-amber-950/40 dark:text-amber-200"
    >
      <ShieldAlert className="h-4 w-4 shrink-0" aria-hidden />
      <span className="min-w-0 flex-1">
        <span className="break-all font-mono">{unsigned}</span> is not signed on this machine — Knit applies
        none of it and shows nothing until it is settled.
      </span>
      <button
        ref={setAnchor}
        type="button"
        onClick={() => setOpen(o => !o)}
        aria-expanded={open}
        className="shrink-0 rounded-md bg-amber-100 px-2 py-1 font-medium hover:bg-amber-200 dark:bg-amber-900/40 dark:hover:bg-amber-900/60"
      >
        How to fix
      </button>
      {open && (
        <InlinePopover anchor={anchor} onClose={() => setOpen(false)} className="w-[28rem] max-w-[calc(100vw-1rem)] p-3 space-y-2 text-xs">
          <p className="text-zinc-700 dark:text-zinc-300">
            <strong>Came with the repo or a download:</strong> delete the file.
          </p>
          <p className="text-zinc-700 dark:text-zinc-300">
            <strong>You wrote it:</strong> review it, then run this in a terminal in the repo — it shows what the
            file sets and asks before signing.
          </p>
          <div className="flex items-center gap-2">
            <code className="min-w-0 flex-1 select-all rounded bg-zinc-100 dark:bg-zinc-800 px-1.5 py-0.5 font-mono text-zinc-800 dark:text-zinc-200">
              {TRUST}
            </code>
            <CopyCommandIconButton value={TRUST} />
          </div>
          <p className="text-zinc-500 dark:text-zinc-400">The page picks it up once it is settled.</p>
        </InlinePopover>
      )}
    </div>
  )
}
