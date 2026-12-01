// @vitest-environment jsdom
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { useSaveStore } from '../saveStore'
import { loadQuote, sendQuote, useQuoteStore } from './quoteStore'

const contact = {
  name: 'Anna Berg',
  email: 'anna@example.se',
  phone: '',
  street: 'Storgatan 4',
  postalCode: '411 03',
  city: 'Göteborg',
  contactBy: 'email' as const,
  message: '',
  website: '',
}

describe('the quote store', () => {
  beforeEach(() => {
    useSaveStore.setState({ gardenId: 'g1', designId: 'd1', status: 'saved', revision: 2 })
    useQuoteStore.setState({ gardenId: 'g1', mine: null, state: 'idle', message: null, fieldErrors: {} })
  })
  afterEach(() => {
    vi.unstubAllGlobals()
  })

  it('sends the design and the contact details', async () => {
    const fetchMock = vi.fn(async (_url: string, init?: RequestInit) => {
      if (init?.method === 'POST') return new Response(JSON.stringify({ caseId: 'c1', number: 1, submittedAt: '2026-11-24T09:00:00Z' }), { status: 201 })
      return new Response(
        JSON.stringify({ caseId: 'c1', number: 1, submittedAt: '2026-11-24T09:00:00Z', status: 'sent', changedSince: false, contact: { ...contact, phone: null, message: null } }),
        { status: 200 },
      )
    })
    vi.stubGlobal('fetch', fetchMock)

    await sendQuote(contact)

    const [url, init] = fetchMock.mock.calls[0]
    expect(url).toBe('/api/gardens/g1/quote-requests')
    expect(JSON.parse(String(init?.body))).toEqual({ designId: 'd1', ...contact, phone: null, message: null })
    expect(useQuoteStore.getState().state).toBe('sent')
    expect(useQuoteStore.getState().mine?.number).toBe(1)
  })

  it('names the wrong fields in Swedish', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => new Response(JSON.stringify({ code: 'invalid-contact', fields: ['email', 'postalCode'] }), { status: 400 })))

    await sendQuote(contact)

    const state = useQuoteStore.getState()
    expect(state.state).toBe('failed')
    expect(state.fieldErrors).toEqual({ email: 'Skriv en giltig e-postadress.', postalCode: 'Postnumret har fem siffror.' })
    expect(state.message).toBe('Kontrollera de markerade fälten.')
  })

  it('a missing-articles answer names the count', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => new Response(JSON.stringify({ code: 'missing-articles', count: 2 }), { status: 409 })))

    await sendQuote(contact)

    expect(useQuoteStore.getState().message).toBe('2 delar finns inte längre i sortimentet. Byt ut dem innan du skickar.')
  })

  it('loads nothing when the garden has no request', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => new Response(null, { status: 204 })))

    await loadQuote('g1')

    expect(useQuoteStore.getState().mine).toBeNull()
  })
})
