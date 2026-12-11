import { create } from 'zustand'
import type { QuoteRef } from '../lib/quoteRef'

interface QuoteIntentState {
  intent: (QuoteRef & { nonce: number }) | null
  request: (ref: QuoteRef) => void
  consume: () => void
}

/**
 * Carries a quote ref pasted into the jump box to the doc it opens: the
 * rendered body whose `docRef` is `intent.doc` highlights the passage on
 * arrival and consumes it. The nonce replays a jump to the same quote.
 */
export const useQuoteIntent = create<QuoteIntentState>((set) => ({
  intent: null,
  request: (ref) => set((s) => ({ intent: { ...ref, nonce: (s.intent?.nonce ?? 0) + 1 } })),
  consume: () => set({ intent: null }),
}))
