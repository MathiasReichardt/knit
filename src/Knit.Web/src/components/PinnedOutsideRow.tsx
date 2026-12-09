import { useQuery } from '@tanstack/react-query'
import { api, qk } from '../api/client'
import { STATE_COLOR, STATE_ICON, TYPE_COLOR, TYPE_ICON } from '../lib/glyphs'
import { Breadcrumb } from './ContextPanel'

interface Props {
  itemId: string
  onSelect: (id: string) => void
}

// The selected item when the filter or lens hides it: below a divider at the
// bottom of the pane, outside its scroll container so it stays in sight. The
// ancestors are a breadcrumb here, not tree rows — inserting them would make
// the pane lie about what the filter matches.
export function PinnedOutsideRow({ itemId, onSelect }: Props) {
  const item = useQuery({ queryKey: qk.item(itemId), queryFn: () => api.item(itemId) })
  const ctx = useQuery({ queryKey: qk.context(itemId), queryFn: () => api.itemContext(itemId) })
  const it = item.data
  const TypeIcon = it ? TYPE_ICON[it.type] : null
  const StateIcon = it ? STATE_ICON[it.state] : null
  return (
    <section
      aria-label="Selected item, not in current view"
      className="shrink-0 border-t border-zinc-200 dark:border-zinc-800 bg-white dark:bg-zinc-950"
    >
      <div className="px-3 pt-1.5 text-[11px] uppercase tracking-wide text-zinc-500 dark:text-zinc-400">
        Not in current view
      </div>
      <div className="px-3 pb-2 pt-1 text-sm">
        {ctx.data && ctx.data.parentChain.length > 0 && (
          <div className="mb-0.5 text-zinc-500 dark:text-zinc-400">
            <Breadcrumb parentChain={ctx.data.parentChain} onSelectItem={onSelect} keepSearch />
          </div>
        )}
        <div className="flex items-center gap-1.5 rounded px-1 py-0.5 bg-blue-100/60 dark:bg-blue-900/25 opacity-70">
          {TypeIcon && it && <TypeIcon className={`${TYPE_COLOR[it.type]} h-4 w-4 shrink-0`} aria-label={it.type} />}
          {StateIcon && it && <StateIcon className={`${STATE_COLOR[it.state]} h-4 w-4 shrink-0`} aria-label={it.state} />}
          <span className="truncate" title={it?.title}>{it?.title ?? '…'}</span>
          {it && <span className="ml-auto shrink-0 font-mono text-[11px] text-zinc-500">{it.shortId}</span>}
        </div>
      </div>
    </section>
  )
}
