import { create } from 'zustand'
import { FIELD_MESSAGES, type MyQuote, myQuote, QuoteError, type QuoteInput, submitQuote } from '../../api/quotes'
import { useSaveStore } from '../saveStore'

type QuoteStoreState = {
  gardenId: string | null
  /** The latest request for this garden, or null before the first one. */
  mine: MyQuote | null
  state: 'idle' | 'sending' | 'sent' | 'failed'
  /** A Swedish message about the latest attempt, or null. */
  message: string | null
  /** Swedish messages under the fields the server named. */
  fieldErrors: Record<string, string>
}

export const useQuoteStore = create<QuoteStoreState>(() => ({
  gardenId: null,
  mine: null,
  state: 'idle',
  message: null,
  fieldErrors: {},
}))

const set = useQuoteStore.setState

/** Reads the garden's latest request. Errors leave what was there: the button still works without it. */
export async function loadQuote(gardenId: string): Promise<void> {
  if (useQuoteStore.getState().gardenId !== gardenId) set({ gardenId, mine: null, state: 'idle', message: null, fieldErrors: {} })
  try {
    const mine = await myQuote(gardenId)
    if (useQuoteStore.getState().gardenId === gardenId) set({ mine })
  } catch {
    // Keep what we had; the next save tries again.
  }
}

/** Sends the saved design with the contact details, then reads the request back. */
export async function sendQuote(input: QuoteInput): Promise<void> {
  const { gardenId, designId } = useSaveStore.getState()
  if (!gardenId || !designId) return
  set({ state: 'sending', message: null, fieldErrors: {} })
  try {
    await submitQuote(gardenId, designId, input)
    set({ state: 'sent' })
    await loadQuote(gardenId)
  } catch (error) {
    const quoteError = error instanceof QuoteError ? error : new QuoteError('unavailable')
    const fieldErrors = Object.fromEntries(quoteError.fields.map((f) => [f, FIELD_MESSAGES[f] ?? quoteError.message]))
    set({ state: 'failed', message: quoteError.message, fieldErrors })
  }
}
