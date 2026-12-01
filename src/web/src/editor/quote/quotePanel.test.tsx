// @vitest-environment jsdom
import { cleanup, render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { MyQuote } from '../../api/quotes'
import type { SceneDocument, SceneElement } from '../../api/scene'
import { usePriceStore } from '../priceStore'
import { useSaveStore } from '../saveStore'
import { useSceneStore } from '../sceneStore'
import { QuoteButton } from './QuotePanel'
import { useQuoteStore } from './quoteStore'

const plot = {
  kind: 'plot',
  id: 'plot',
  status: 'existing-keep',
  measurementSource: 'estimated',
  sloped: false,
  points: [{ x: -10, y: -10 }, { x: 10, y: -10 }, { x: 10, y: 10 }, { x: -10, y: 10 }],
} as SceneElement

function lawn(id: string, measured: boolean): SceneElement {
  return {
    kind: 'surface',
    id,
    status: 'new',
    measurementSource: measured ? 'customer' : 'estimated',
    ...(measured ? { measured: 1 } : {}),
    articleId: 'grass',
    material: 'grass',
    points: [{ x: 0, y: 0 }, { x: 1, y: 0 }, { x: 1, y: 1 }, { x: 0, y: 1 }],
  } as SceneElement
}

const mine: MyQuote = {
  caseId: 'c1',
  number: 1,
  submittedAt: '2026-11-24T09:00:00Z',
  status: 'sent',
  changedSince: false,
  contact: { name: 'Anna Berg', email: 'anna@example.se', phone: null, street: 'Storgatan 4', postalCode: '411 03', city: 'Göteborg', contactBy: 'email', message: null },
}

function scene(sloped = false, measuredCount = 2): SceneDocument {
  const lawns = Array.from({ length: 5 }, (_, i) => lawn(`lawn-${i}`, i < measuredCount))
  return { formatVersion: 4, elements: [{ ...plot, sloped } as SceneElement, ...lawns] }
}

function show(options: { mine?: MyQuote | null; sloped?: boolean; missing?: number } = {}) {
  useSceneStore.getState().load(scene(options.sloped))
  useSaveStore.setState({ gardenId: 'g1', designId: 'd1', status: 'saved', revision: 2 })
  usePriceStore.setState({
    estimate: {
      lines: [],
      subtotals: { material: { low: 0, high: 0 }, labor: { low: 0, high: 0 }, removal: { low: 0, high: 0 }, fixed: { low: 0, high: 0 } },
      total: { low: 84_000, high: 132_000 },
      vat: { low: 16_800, high: 26_400 },
      confidence: 'low',
      missingArticles: options.missing ?? 0,
    },
    loading: false,
    error: null,
  })
  useQuoteStore.setState({ gardenId: 'g1', mine: options.mine ?? null, state: 'idle', message: null, fieldErrors: {} })
  return render(<QuoteButton />)
}

describe('the quote panel', () => {
  beforeEach(() => vi.stubGlobal('fetch', vi.fn(async () => new Response(null, { status: 204 }))))
  afterEach(() => {
    cleanup()
    vi.unstubAllGlobals()
  })

  it('reminds the customer to measure the 3 parts of 5 that are estimated', async () => {
    show()
    await userEvent.click(screen.getByRole('button', { name: 'Skicka förfrågan' }))
    expect(screen.getByText('3 av 5 delar har uppskattade mått. Mät gärna innan du skickar, så blir priset säkrare.')).toBeTruthy()
    expect(screen.getByText('Priset är ungefärligt. Den bindande offerten kommer från säljaren.')).toBeTruthy()
    expect(screen.getByText('Vi använder dina uppgifter bara för att kontakta dig om din trädgård och din offert.')).toBeTruthy()
  })

  it('the panel lies on top of the page, not inside the header, so nothing covers it', async () => {
    show()
    await userEvent.click(screen.getByRole('button', { name: 'Skicka förfrågan' }))
    expect(screen.getByRole('dialog').parentElement).toBe(document.body)
  })

  it('no reminder on a sloped plot', async () => {
    show({ sloped: true })
    await userEvent.click(screen.getByRole('button', { name: 'Skicka förfrågan' }))
    expect(screen.queryByText(/uppskattade mått/)).toBeNull()
  })

  it('missing articles stop the sending', async () => {
    show({ missing: 2 })
    await userEvent.click(screen.getByRole('button', { name: 'Skicka förfrågan' }))
    expect(screen.getByText('2 delar finns inte längre i sortimentet. Byt ut dem innan du skickar.')).toBeTruthy()
    const send = screen.getAllByRole('button', { name: 'Skicka förfrågan' }).at(-1) as HTMLButtonElement
    expect(send.disabled).toBe(true)
  })

  it('after sending, thanks the customer and names the contact way', async () => {
    // Like the server: no request until one is sent.
    let sent = false
    vi.stubGlobal('fetch', vi.fn(async (_url: string, init?: RequestInit) => {
      if (init?.method === 'POST') {
        sent = true
        return new Response(JSON.stringify({ caseId: 'c1', number: 1, submittedAt: '2026-11-24T09:00:00Z' }), { status: 201 })
      }
      return sent
        ? new Response(JSON.stringify({ ...mine, contact: { ...mine.contact, contactBy: 'phone', phone: '070-1234567' } }), { status: 200 })
        : new Response(null, { status: 204 })
    }))
    show()
    await userEvent.click(screen.getByRole('button', { name: 'Skicka förfrågan' }))
    await userEvent.type(screen.getByLabelText('Namn'), 'Anna Berg')
    await userEvent.type(screen.getByLabelText('E-post'), 'anna@example.se')
    await userEvent.type(screen.getByLabelText('Telefon (frivilligt)'), '070-1234567')
    await userEvent.type(screen.getByLabelText('Gatuadress'), 'Storgatan 4')
    await userEvent.type(screen.getByLabelText('Postnummer'), '41103')
    await userEvent.type(screen.getByLabelText('Ort'), 'Göteborg')
    await userEvent.click(screen.getByLabelText('Via telefon'))
    await userEvent.click(screen.getAllByRole('button', { name: 'Skicka förfrågan' }).at(-1)!)

    expect(await screen.findByText('Tack! Din förfrågan är skickad. Säljaren hör av sig via telefon.')).toBeTruthy()
  })

  it('an existing request shows its date', () => {
    show({ mine })
    expect(screen.getByText('Förfrågan skickad 24 nov.')).toBeTruthy()
  })

  it('right after sending, with nothing changed, the button waits for a change', () => {
    show({ mine })
    expect((screen.getByRole('button', { name: 'Skicka förfrågan' }) as HTMLButtonElement).disabled).toBe(true)
  })

  it('a changed design turns the button into "Skicka uppdatering"', () => {
    show({ mine: { ...mine, changedSince: true } })
    expect((screen.getByRole('button', { name: 'Skicka uppdatering' }) as HTMLButtonElement).disabled).toBe(false)
  })

  it('a closed case says the quote is sent', () => {
    show({ mine: { ...mine, status: 'closed' } })
    expect(screen.getByText('Offerten är skickad. Kontakta säljaren för ändringar.')).toBeTruthy()
    expect((screen.getByRole('button', { name: 'Skicka förfrågan' }) as HTMLButtonElement).disabled).toBe(true)
  })
})
