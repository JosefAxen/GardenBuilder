// @vitest-environment jsdom
import { cleanup, render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter, Route, Routes } from 'react-router'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { CaseDetail, CaseList } from '../../api/adminQuotes'
import { QuoteCasePage } from './QuoteCasePage'
import { QuoteList } from './QuoteList'

vi.mock('../../editor/viewer/SceneViewer', () => ({
  SceneViewer: ({ document }: { document: { elements: unknown[] } }) => <div data-testid="viewer">{document.elements.length} delar</div>,
}))

const range = { low: 84_000, high: 132_000 }
const price = {
  lines: [{ kind: 'material', label: 'Tujahäck 60–80 cm', quantity: 10, unit: 'meter', amount: { low: 4500, high: 5800 } }],
  subtotals: { material: range, labor: range, removal: { low: 0, high: 0 }, fixed: { low: 0, high: 0 } },
  total: range,
  vat: { low: 16_800, high: 26_400 },
  confidence: 'low',
  missingArticles: 0,
}

const list: CaseList = {
  total: 2,
  unread: 1,
  items: [
    { id: 'c1', status: 'new', name: 'Anna Berg', city: 'Lund', street: 'Storgatan 4', low: 84_000, high: 132_000, confidence: 'low', updatedAt: '2026-11-24T09:12:00Z', unread: true, kind: 'updated', requests: 2 },
    { id: 'c2', status: 'in-progress', name: 'Per Ek', city: 'Malmö', street: 'Ekvägen 2', low: 41_000, high: 58_000, confidence: 'medium', updatedAt: '2026-11-23T09:12:00Z', unread: false, kind: 'new', requests: 1 },
  ],
}

const detail: CaseDetail = {
  id: 'c1',
  status: 'new',
  createdAt: '2026-11-22T09:00:00Z',
  contact: { name: 'Anna Berg', email: 'anna@example.se', phone: '070-1234567', street: 'Storgatan 4', postalCode: '411 03', city: 'Lund', contactBy: 'phone', message: 'Vi vill ha en häck.' },
  requests: [
    { number: 1, submittedAt: '2026-11-22T09:00:00Z', versionNumber: 2, price: { ...price, total: { low: 80_000, high: 120_000 } } },
    { number: 2, submittedAt: '2026-11-24T09:00:00Z', versionNumber: 3, price },
  ],
  events: [{ at: '2026-11-22T09:00:00Z', type: 'submitted', staffName: null, from: null, to: null, requestNumber: 1 }],
}

const scene = (n: number) => ({ formatVersion: 4, elements: Array.from({ length: n }, (_, i) => ({ id: `e${i}` })) })

describe('Förfrågningar in admin', () => {
  let fetchMock: ReturnType<typeof vi.fn>
  beforeEach(() => {
    let status = 'new'
    fetchMock = vi.fn(async (url: string, init?: RequestInit) => {
      if (url.startsWith('/api/admin/quote-cases?')) return Response.json(list)
      if (url.endsWith('/status')) {
        status = JSON.parse(String(init?.body)).status
        return new Response(null, { status: 204 })
      }
      if (url.endsWith('/requests/1/scene')) return Response.json(scene(1))
      if (url.endsWith('/requests/2/scene')) return Response.json(scene(2))
      return Response.json({
        ...detail,
        status,
        events: status === 'new' ? detail.events : [...detail.events, { at: '2026-11-24T10:00:00Z', type: 'status-changed', staffName: 'Josef', from: 'new', to: status, requestNumber: null }],
      })
    })
    vi.stubGlobal('fetch', fetchMock)
  })
  afterEach(() => {
    cleanup()
    vi.unstubAllGlobals()
  })

  it('lists the cases with the unread badge and count', async () => {
    render(<MemoryRouter><QuoteList /></MemoryRouter>)
    expect(await screen.findByText('Anna Berg')).toBeTruthy()
    expect(screen.getByText('1 ny')).toBeTruthy()
    expect(screen.getByText('Uppdaterad')).toBeTruthy()
    expect(screen.getByText('Per Ek')).toBeTruthy()
    expect(fetchMock.mock.calls[0][0]).toBe('/api/admin/quote-cases?status=open&page=1')
  })

  it('changing the filter asks for every case', async () => {
    render(<MemoryRouter><QuoteList /></MemoryRouter>)
    await screen.findByText('Anna Berg')
    await userEvent.selectOptions(screen.getByLabelText('Visa'), 'all')
    await waitFor(() => expect(fetchMock.mock.calls.at(-1)?.[0]).toBe('/api/admin/quote-cases?status=all&page=1'))
  })

  function showCase() {
    render(
      <MemoryRouter initialEntries={['/admin/forfragningar/c1']}>
        <Routes>
          <Route path="/admin/forfragningar/:id" element={<QuoteCasePage />} />
        </Routes>
      </MemoryRouter>,
    )
  }

  it('the case page shows contact, price and the newest request', async () => {
    showCase()
    expect(await screen.findByRole('heading', { name: 'Anna Berg' })).toBeTruthy()
    expect(screen.getByRole('link', { name: 'anna@example.se' }).getAttribute('href')).toBe('mailto:anna@example.se')
    expect(screen.getByRole('link', { name: '070-1234567' }).getAttribute('href')).toBe('tel:070-1234567')
    expect(screen.getByText('Vill bli kontaktad via telefon')).toBeTruthy()
    expect(await screen.findByText('2 delar')).toBeTruthy()
    expect(screen.getByText('Tujahäck 60–80 cm')).toBeTruthy()
  })

  it('posts a new status and shows it in the history', async () => {
    showCase()
    await screen.findByRole('heading', { name: 'Anna Berg' })
    await userEvent.selectOptions(screen.getByLabelText('Status'), 'in-progress')
    await waitFor(() => expect(fetchMock.mock.calls.some(([url]) => String(url).endsWith('/status'))).toBe(true))
    expect(await screen.findByText(/Josef: Ny → Under arbete/)).toBeTruthy()
  })

  it('picking request 1 loads its scene', async () => {
    showCase()
    await screen.findByText('2 delar')
    await userEvent.click(screen.getByRole('button', { name: /Förfrågan 1/ }))
    expect(await screen.findByText('1 delar')).toBeTruthy()
  })
})
