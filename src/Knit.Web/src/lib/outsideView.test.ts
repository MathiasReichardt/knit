import { describe, expect, it } from 'vitest'
import { isOutsideView, outsideStep } from './outsideView'

const shown = (...ids: string[]) => new Set(ids)

describe('isOutsideView', () => {
  it('pins a selection the pane does not show', () => {
    expect(isOutsideView('x', shown('a', 'b'))).toBe(true)
  })

  it('does not pin a shown selection, even one under a collapsed ancestor', () => {
    expect(isOutsideView('a', shown('a', 'b'))).toBe(false)
  })

  it('does not pin while the pane is loading', () => {
    expect(isOutsideView('x', null)).toBe(false)
  })

  it('does not pin without a selection', () => {
    expect(isOutsideView(null, shown('a'))).toBe(false)
  })
})

describe('outsideStep', () => {
  it('remembers a pinned selection', () => {
    expect(outsideStep(null, 'x', shown('a'))).toEqual({ pinned: true, returned: null, pinnedId: 'x' })
  })

  it('returns the pinned item once a filter change matches it', () => {
    expect(outsideStep('x', 'x', shown('a', 'x'))).toEqual({ pinned: false, returned: 'x', pinnedId: null })
  })

  it('keeps the pinned item across the reload a filter change causes', () => {
    const loading = outsideStep('x', 'x', null)
    expect(loading).toEqual({ pinned: false, returned: null, pinnedId: 'x' })
    expect(outsideStep(loading.pinnedId, 'x', shown('x')).returned).toBe('x')
  })

  it('forgets the pinned item when another one is selected', () => {
    expect(outsideStep('x', 'a', shown('a', 'x'))).toEqual({ pinned: false, returned: null, pinnedId: null })
  })

  it('forgets it when the selection drops', () => {
    expect(outsideStep('x', null, shown('x'))).toEqual({ pinned: false, returned: null, pinnedId: null })
  })

  it('does not flash an item that was never pinned', () => {
    expect(outsideStep(null, 'a', shown('a')).returned).toBeNull()
  })
})
