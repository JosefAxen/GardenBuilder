import type { QuoteContact } from './quotes'
import type { SceneDocument } from './scene'

export type CaseStatus = 'new' | 'in-progress' | 'site-visit-booked' | 'quote-sent' | 'won' | 'lost'

export const STATUS_NAMES: Record<CaseStatus, string> = {
  new: 'Ny',
  'in-progress': 'Under arbete',
  'site-visit-booked': 'Platsbesök bokat',
  'quote-sent': 'Offert skickad',
  won: 'Vunnen',
  lost: 'Förlorad',
}

export const CONFIDENCE_NAMES: Record<string, string> = { low: 'Låg', medium: 'Medel', high: 'Hög' }

/** One row in the case list (CaseEndpoints.CaseItem in the Leads module). */
export type CaseItem = {
  id: string
  status: CaseStatus
  name: string
  city: string
  street: string
  low: number
  high: number
  confidence: string
  updatedAt: string
  unread: boolean
  kind: 'new' | 'updated'
  requests: number
}

export type CaseList = { items: CaseItem[]; total: number; unread: number }

export type SnapshotRange = { low: number; high: number }

/** The price as the customer saw it when sending (PriceSnapshot). */
export type PriceSnapshot = {
  lines: { kind: string; label: string; quantity: number; unit: string; amount: SnapshotRange }[]
  subtotals: { material: SnapshotRange; labor: SnapshotRange; removal: SnapshotRange; fixed: SnapshotRange }
  total: SnapshotRange
  vat: SnapshotRange
  confidence: string
  missingArticles: number
}

export type CaseRequest = { number: number; submittedAt: string; versionNumber: number; price: PriceSnapshot }

export type CaseEvent = {
  at: string
  type: 'submitted' | 'updated' | 'status-changed' | 'opened'
  staffName: string | null
  from: CaseStatus | null
  to: CaseStatus | null
  requestNumber: number | null
}

export type CaseDetail = {
  id: string
  status: CaseStatus
  createdAt: string
  contact: QuoteContact
  requests: CaseRequest[]
  events: CaseEvent[]
}

/** "open" is everything except won and lost. */
export type CaseFilter = 'open' | 'all' | CaseStatus

const base = '/api/admin/quote-cases'

async function call(url: string, init: RequestInit = {}): Promise<Response> {
  const response = await fetch(url, { ...init, credentials: 'same-origin' })
  if (!response.ok) throw new Error(`http-${response.status}`)
  return response
}

export async function listCases(filter: CaseFilter, page = 1): Promise<CaseList> {
  return (await (await call(`${base}?status=${filter}&page=${page}`)).json()) as CaseList
}

export async function getCase(id: string): Promise<CaseDetail> {
  return (await (await call(`${base}/${id}`)).json()) as CaseDetail
}

export async function getCaseScene(id: string, number: number): Promise<SceneDocument> {
  return (await (await call(`${base}/${id}/requests/${number}/scene`)).json()) as SceneDocument
}

export async function changeStatus(id: string, status: CaseStatus): Promise<void> {
  await call(`${base}/${id}/status`, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ status }) })
}
