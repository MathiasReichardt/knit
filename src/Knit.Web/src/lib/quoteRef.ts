import { fold } from './searchHighlight'

/**
 * Quote refs: a section ref plus the passage the user selected, for pasting
 * into an agent chat — `doc:auth#limits "retry after ⟦5⟧ seconds"`. The
 * `⟦…⟧` part is the selection, the text around it is context added only until
 * the quote is unique in the section. Matching folds case and diacritics and
 * ignores whitespace, so a selection across table cells or list items matches
 * the rendered text without per-element handling.
 */

export interface Quote {
  before: string
  /** The selected text; a long one is `first words … last words`. */
  selection: string
  after: string
  /** The header of the table column the selection sits in. */
  column?: string
}

const OPEN = '⟦'
const CLOSE = '⟧'
const GAP = ' … '
const LONG_CHARS = 120
const LONG_WORDS = 6
const MAX_CONTEXT_WORDS = 10

// Text a quote can't be matched back to: diagrams, and the heading's copy button.
const SKIP = 'svg, [data-fence], button, script, style'
const BLOCK = 'p, li, td, th, h1, h2, h3, h4, h5, h6, pre, blockquote, dt, dd, figcaption'

const isSpace = (c: string | undefined) => c !== undefined && /\s/.test(c)
const collapse = (s: string) => s.replace(/\s+/g, ' ')
const compact = (s: string) => fold(s).replace(/\s+/g, '')

interface TextView {
  text: string
  nodes: { node: Text; at: number }[]
}

/**
 * The rendered text of `root` (within `scope`, if given), with a space at every
 * block or cell boundary so neighbouring cells and list items stay separate words.
 */
function textView(root: Element, scope?: Range): TextView {
  const walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT)
  const nodes: TextView['nodes'] = []
  let text = ''
  let block: Element | null = null
  let node: Node | null
  while ((node = walker.nextNode())) {
    const parent = node.parentElement
    if (!parent || parent.closest(SKIP)) continue
    if (scope && !scope.intersectsNode(node)) continue
    const value = node.nodeValue ?? ''
    if (value.length === 0) continue
    const nodeBlock = parent.closest(BLOCK)
    if (text.length > 0 && nodeBlock !== block) text += ' '
    block = nodeBlock
    nodes.push({ node: node as Text, at: text.length })
    text += value
  }
  return { text, nodes }
}

const headingsIn = (root: Element) =>
  Array.from(root.querySelectorAll<HTMLElement>('h1, h2, h3')).filter((h) => !h.closest(SKIP))

/** The section of heading `i`: the heading plus its subsections, up to the next heading of its level or above. */
function spanOf(root: Element, headings: HTMLElement[], i: number): Range {
  const level = Number(headings[i]!.tagName[1])
  const end = headings.slice(i + 1).find((n) => Number(n.tagName[1]) <= level)
  const span = document.createRange()
  span.setStartBefore(headings[i]!)
  if (end) span.setEndBefore(end)
  else span.setEnd(root, root.childNodes.length)
  return span
}

/** The deepest h2/h3 whose span (heading plus subsections) holds all of `range`. */
function sectionOf(root: Element, range: Range): { id: string; span: Range } | null {
  const headings = headingsIn(root)
  let best: { id: string; span: Range; level: number } | null = null
  headings.forEach((h, i) => {
    const level = Number(h.tagName[1])
    if (level === 1 || !h.id) return
    const span = spanOf(root, headings, i)
    const holds =
      span.compareBoundaryPoints(Range.START_TO_START, range) <= 0 &&
      span.compareBoundaryPoints(Range.END_TO_END, range) >= 0
    if (holds && (!best || level > best.level)) best = { id: h.id, span, level }
  })
  return best
}

function columnOf(range: Range): string | undefined {
  const cellOf = (n: Node) => (n instanceof Element ? n : n.parentElement)?.closest('td') ?? null
  const cell = cellOf(range.startContainer)
  if (!cell || cell !== cellOf(range.endContainer)) return undefined
  const header = cell.closest('table')?.tHead?.rows[0]?.cells[cell.cellIndex]
  const name = collapse(header?.textContent ?? '').trim()
  return name || undefined
}

function shorten(selection: string): string {
  if (selection.length <= LONG_CHARS) return selection
  const words = selection.split(' ')
  if (words.length <= 2 * LONG_WORDS) return selection
  return words.slice(0, LONG_WORDS).join(' ') + GAP + words.slice(-LONG_WORDS).join(' ')
}

function indexesOf(hay: string, needle: string): number[] {
  const out: number[] = []
  if (!needle) return out
  for (let i = hay.indexOf(needle); i >= 0; i = hay.indexOf(needle, i + 1)) out.push(i)
  return out
}

/** Where `quote` matches in the compacted text `hay`: the `[start, end)` of each selection. */
function matchCompact(hay: string, quote: Quote): [number, number][] {
  const before = compact(quote.before)
  const after = compact(quote.after)
  const gap = quote.selection.indexOf(GAP)
  if (gap < 0) {
    const selection = compact(quote.selection)
    if (!selection) return []
    return indexesOf(hay, before + selection + after).map((i) => [i + before.length, i + before.length + selection.length])
  }
  const head = before + compact(quote.selection.slice(0, gap))
  const tail = compact(quote.selection.slice(gap + GAP.length)) + after
  const out: [number, number][] = []
  for (const i of indexesOf(hay, head)) {
    const j = hay.indexOf(tail, i + head.length)
    if (j >= 0) out.push([i + before.length, j + tail.length - after.length])
  }
  return out
}

/**
 * Where `quote` matches in `text`: the `[start, end)` of each selection, in
 * the compacted text (folded, whitespace removed). A long quote matches its
 * start, then the nearest end after it.
 */
export function findQuote(text: string, quote: Quote): [number, number][] {
  return matchCompact(compact(text), quote)
}

export function formatQuoteRef(ref: string, quote: Quote): string {
  const column = quote.column ? ` (column "${quote.column}")` : ''
  return `${ref} "${quote.before}${OPEN}${quote.selection}${CLOSE}${quote.after}"${column}`
}

const wordBack = (text: string, pos: number) => {
  let i = pos
  while (i > 0 && isSpace(text[i - 1])) i--
  while (i > 0 && !isSpace(text[i - 1])) i--
  return i
}

const wordForward = (text: string, pos: number) => {
  let i = pos
  while (i < text.length && isSpace(text[i])) i++
  while (i < text.length && !isSpace(text[i])) i++
  return i
}

/** Whether `range` is a non-empty selection in `root` outside a diagram. */
export function quotable(root: Element, range: Range): boolean {
  if (range.collapsed || !root.contains(range.commonAncestorContainer)) return false
  return [range.startContainer, range.endContainer].every(
    (end) => !(end instanceof Element ? end : end.parentElement)?.closest(SKIP),
  )
}

/**
 * The quote ref for `range`, selected in the rendered doc `root` whose ref is
 * `docRef`; null when the selection is empty, outside `root`, or in a diagram.
 * `unique` is false when ~10 words of context still match more than once.
 */
export function quoteRefAt(root: Element, range: Range, docRef: string): { text: string; unique: boolean } | null {
  if (!quotable(root, range)) return null
  const section = sectionOf(root, range)
  const { text, nodes } = textView(root, section?.span)

  let start = Infinity
  let end = -Infinity
  for (const { node, at } of nodes) {
    if (!range.intersectsNode(node)) continue
    const from = node === range.startContainer ? range.startOffset : 0
    const to = node === range.endContainer ? range.endOffset : node.length
    start = Math.min(start, at + from)
    end = Math.max(end, at + to)
  }
  while (start < end && isSpace(text[start])) start++
  while (end > start && isSpace(text[end - 1])) end--
  if (!(start < end)) return null

  const selection = shorten(collapse(text.slice(start, end)))
  const column = columnOf(range)
  let from = start
  let to = end
  const quoteNow = (): Quote => ({
    before: collapse(text.slice(from, start)),
    selection,
    after: collapse(text.slice(end, to)),
    column,
  })
  let matches = findQuote(text, quoteNow()).length
  for (let words = 0; matches > 1 && words < MAX_CONTEXT_WORDS; words++) {
    const preferBefore = words % 2 === 0
    if ((preferBefore || to >= text.length) && from > 0) from = wordBack(text, from)
    else if (to < text.length) to = wordForward(text, to)
    else break
    matches = findQuote(text, quoteNow()).length
  }

  const ref = section ? `${docRef}#${section.id}` : docRef
  return { text: formatQuoteRef(ref, quoteNow()), unique: matches === 1 }
}

export interface QuoteRef {
  /** The doc's ref, without the section. */
  doc: string
  section?: string
  quote: Quote
}

const COLUMN_RE = /\s+\(column "(.*)"\)$/
const QUOTE_RE = /^(\S+)\s+"(.*)"$/

/** The parts of a pasted quote ref; null when `input` isn't one. */
export function parseQuoteRef(input: string): QuoteRef | null {
  let s = input.trim()
  // The column form first: a `"` inside the quote mustn't swallow it.
  const col = COLUMN_RE.exec(s)
  const column = col ? col[1] : undefined
  if (col) s = s.slice(0, col.index)
  const m = QUOTE_RE.exec(s)
  if (!m) return null
  const quoted = m[2]!
  const open = quoted.indexOf(OPEN)
  const close = quoted.indexOf(CLOSE)
  if (open < 0 || close < open || quoted.indexOf(OPEN, open + 1) >= 0 || quoted.indexOf(CLOSE, close + 1) >= 0) return null
  const ref = m[1]!
  const hash = ref.indexOf('#')
  return {
    doc: hash < 0 ? ref : ref.slice(0, hash),
    section: hash < 0 || hash === ref.length - 1 ? undefined : ref.slice(hash + 1),
    quote: {
      before: quoted.slice(0, open),
      selection: quoted.slice(open + 1, close),
      after: quoted.slice(close + 1),
      column,
    },
  }
}

export type QuoteStatus = 'found' | 'missing' | 'ambiguous'

/**
 * The ranges of the rendered doc `root` that `ref`'s quote selects, searched in
 * its section (the whole doc when it has none, or the section is gone).
 */
export function resolveQuote(root: Element, ref: Pick<QuoteRef, 'section' | 'quote'>): { ranges: Range[]; status: QuoteStatus } {
  const headings = headingsIn(root)
  const at = ref.section === undefined ? -1 : headings.findIndex((h) => h.id === ref.section)
  const { text, nodes } = textView(root, at < 0 ? undefined : spanOf(root, headings, at))

  // Compact offset → text-view offset, so a match maps back to its text nodes.
  let hay = ''
  const pos: number[] = []
  for (let i = 0; i < text.length; i++) {
    const c = fold(text[i]!)
    if (/\s/.test(c)) continue
    hay += c
    for (let k = 0; k < c.length; k++) pos.push(i)
  }
  const pointAt = (i: number) => {
    let n = 0
    while (n + 1 < nodes.length && nodes[n + 1]!.at <= i) n++
    return { node: nodes[n]!.node, offset: i - nodes[n]!.at }
  }
  const ranges = matchCompact(hay, ref.quote).map(([s, e]) => {
    const start = pointAt(pos[s]!)
    const end = pointAt(pos[e - 1]!)
    const range = document.createRange()
    range.setStart(start.node, start.offset)
    range.setEnd(end.node, end.offset + 1)
    return range
  })
  return { ranges, status: ranges.length === 0 ? 'missing' : ranges.length === 1 ? 'found' : 'ambiguous' }
}
