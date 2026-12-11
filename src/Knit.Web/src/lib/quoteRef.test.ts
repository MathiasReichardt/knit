import { afterEach, describe, expect, it } from 'vitest'
import { renderMarkdown } from './markdown'
import { HeadingSlugger } from './outline'
import { findQuote, quoteRefAt } from './quoteRef'

let host: HTMLElement

afterEach(() => host?.remove())

function doc(markdown: string): HTMLElement {
  host = document.createElement('div')
  host.innerHTML = renderMarkdown(markdown, new HeadingSlugger(), undefined, { sectionLinks: true })
  document.body.appendChild(host)
  return host
}

/** The `nth` text node position of `text` (0-based occurrence across the doc). */
function at(root: Element, text: string, nth = 0): { node: Text; offset: number } {
  const walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT)
  let seen = 0
  let node: Node | null
  while ((node = walker.nextNode())) {
    const value = node.nodeValue ?? ''
    for (let i = value.indexOf(text); i >= 0; i = value.indexOf(text, i + 1)) {
      if (seen++ === nth) return { node: node as Text, offset: i }
    }
  }
  throw new Error(`"${text}" #${nth} not found`)
}

function select(root: Element, from: string, to = from, nth = 0, toNth = nth): Range {
  const a = at(root, from, nth)
  const b = at(root, to, toNth)
  const range = document.createRange()
  range.setStart(a.node, a.offset)
  range.setEnd(b.node, b.offset + to.length)
  return range
}

const quote = (root: Element, range: Range) => quoteRefAt(root, range, 'doc:auth')

describe('copying a quote ref', () => {
  it('quotes a unique phrase in prose bare, under its section', () => {
    const root = doc('## Limits\n\nTokens expire after 1 h.')
    expect(quote(root, select(root, 'expire after 1 h'))).toEqual({
      text: 'doc:auth#limits "⟦expire after 1 h⟧"',
      unique: true,
    })
  })

  it('adds context to a repeated phrase until it names the selected occurrence', () => {
    const root = doc('## Retry\n\nRetry after 5 seconds, then wait 5 minutes.')
    const copied = quote(root, select(root, '5', '5', 1))!
    expect(copied).toEqual({ text: 'doc:auth#retry "wait ⟦5⟧"', unique: true })

    const text = 'Retry after 5 seconds, then wait 5 minutes.'
    const [hit] = findQuote(text, { before: 'wait ', selection: '5', after: '' })
    expect(hit).toEqual(findQuote(text, { before: '', selection: '5', after: '' })[1])
  })

  const table = '## Access\n\n| User | Admin | Dev |\n|---|---|---|\n| bob | yes | no |\n| alice | yes | yes |'

  it('names the column of a table cell and keeps neighbouring cells apart', () => {
    const root = doc(table)
    expect(quote(root, select(root, 'yes'))).toEqual({
      text: 'doc:auth#access "bob ⟦yes⟧" (column "Admin")',
      unique: true,
    })
  })

  it('quotes a selection across table rows without a column', () => {
    const root = doc(table)
    expect(quote(root, select(root, 'no', 'alice'))?.text).toBe('doc:auth#access "⟦no alice⟧"')
  })

  it('quotes a selection across list items', () => {
    const root = doc('## Steps\n\n- alpha one\n- beta two')
    expect(quote(root, select(root, 'one', 'beta'))?.text).toBe('doc:auth#steps "⟦one beta⟧"')
  })

  it('takes the deepest section holding the whole selection', () => {
    const root = doc('## Auth\n\nintro\n\n### Tokens\n\nshort lived\n\n### Keys\n\nrotated')
    expect(quote(root, select(root, 'short lived'))?.text).toBe('doc:auth#tokens "⟦short lived⟧"')
    expect(quote(root, select(root, 'lived', 'rotated'))?.text).toBe('doc:auth#auth "⟦lived Keys rotated⟧"')
  })

  it('drops the anchor above the first heading and across two h2s', () => {
    const root = doc('Intro words here.\n\n## One\n\nfirst\n\n## Two\n\nsecond')
    expect(quote(root, select(root, 'Intro words'))?.text).toBe('doc:auth "⟦Intro words⟧"')
    expect(quote(root, select(root, 'first', 'second'))?.text).toBe('doc:auth "⟦first Two second⟧"')
  })

  it('shortens a long selection to its first and last words, which still match', () => {
    const words = Array.from({ length: 30 }, (_, i) => `word${i}`).join(' ')
    const root = doc(`## Long\n\n${words}.`)
    const copied = quote(root, select(root, 'word0', 'word29'))!
    expect(copied.text).toBe(
      'doc:auth#long "⟦word0 word1 word2 word3 word4 word5 … word24 word25 word26 word27 word28 word29⟧"',
    )
    expect(findQuote(words, { before: '', selection: 'word0 word1 word2 word3 word4 word5 … word24 word25 word26 word27 word28 word29', after: '' }))
      .toHaveLength(1)
  })

  it('copies identical rows anyway, marked not unique', () => {
    const root = doc('## Rows\n\n| a | b |\n|---|---|\n' + '| x | y |\n'.repeat(12))
    expect(quote(root, select(root, 'y', 'y', 6))).toMatchObject({ unique: false })
  })

  it('matches case, accents and whitespace loosely', () => {
    expect(findQuote('Café\n  au   LAIT', { before: '', selection: 'cafe au lait', after: '' })).toHaveLength(1)
  })

  it('gives nothing for an empty selection or one in a diagram', () => {
    const root = doc('## A\n\ntext')
    const empty = document.createRange()
    empty.setStart(at(root, 'text').node, 1)
    expect(quote(root, empty)).toBeNull()

    const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg')
    svg.appendChild(document.createElementNS('http://www.w3.org/2000/svg', 'text')).textContent = 'node label'
    root.appendChild(svg)
    expect(quote(root, select(root, 'node label'))).toBeNull()
  })
})
