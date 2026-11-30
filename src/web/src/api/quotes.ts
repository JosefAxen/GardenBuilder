export type ContactBy = 'email' | 'phone'

/** The customer's contact details as the server stores them. */
export type QuoteContact = {
  name: string
  email: string
  phone: string | null
  street: string
  postalCode: string
  city: string
  contactBy: ContactBy
  message: string | null
}

/** What the form sends: the contact details, the design, and the hidden field only robots fill in. */
export type QuoteInput = Omit<QuoteContact, 'phone' | 'message'> & { phone: string; message: string; website: string }

/** The customer's latest request for this garden (MyRequest.MyRequestResponse in the Leads module). */
export type MyQuote = {
  caseId: string
  number: number
  submittedAt: string
  /** "sent" while the seller works on it; "closed" once the quote is sent or the case is over. */
  status: 'sent' | 'closed'
  /** The design has been saved since the request, so an update can be sent. */
  changedSince: boolean
  contact: QuoteContact
}

export type Submitted = { caseId: string; number: number; submittedAt: string }

export const FIELD_MESSAGES: Record<string, string> = {
  name: 'Skriv ditt namn.',
  email: 'Skriv en giltig e-postadress.',
  phone: 'Skriv ett telefonnummer med 6–20 siffror.',
  street: 'Skriv gatuadressen.',
  postalCode: 'Postnumret har fem siffror.',
  city: 'Skriv orten.',
  contactBy: 'Skriv ett telefonnummer om du vill bli uppringd.',
  message: 'Meddelandet kan vara högst 2 000 tecken.',
}

export const CLOSED = 'Offerten är skickad. Kontakta säljaren för ändringar.'

/** "2 delar finns inte längre …", or "1 del finns …". */
export function missingText(count: number): string {
  return `${count} ${count === 1 ? 'del' : 'delar'} finns inte längre i sortimentet. Byt ut dem innan du skickar.`
}

const MESSAGES: Record<string, string> = {
  'invalid-contact': 'Kontrollera de markerade fälten.',
  'invalid-scene': 'Designen har ett fel som måste rättas innan du skickar.',
  'no-changes': 'Du har inte ändrat något sedan din senaste förfrågan.',
  'case-closed': CLOSED,
  'too-many-requests': 'Du har skickat många förfrågningar i dag. Försök igen i morgon.',
}

/** Why sending failed: the server's code, the wrong fields, and a Swedish message. */
export class QuoteError extends Error {
  readonly code: string
  readonly fields: string[]

  constructor(code: string, fields: string[] = [], count = 0) {
    super(code === 'missing-articles' ? missingText(count) : (MESSAGES[code] ?? 'Det gick inte att skicka förfrågan. Försök igen om en stund.'))
    this.name = 'QuoteError'
    this.code = code
    this.fields = fields
  }
}

const requests = (gardenId: string) => `/api/gardens/${gardenId}/quote-requests`

async function send(url: string, init: RequestInit = {}): Promise<Response> {
  let response: Response
  try {
    response = await fetch(url, { ...init, credentials: 'same-origin', signal: AbortSignal.timeout(30_000) })
  } catch {
    throw new QuoteError('unavailable')
  }
  if (response.ok) return response
  const body = (await response.json().catch(() => null)) as { code?: string; fields?: string[]; count?: number } | null
  throw new QuoteError(body?.code ?? `http-${response.status}`, body?.fields ?? [], body?.count ?? 0)
}

/** Sends the design with the contact details. Empty optional fields go as null. */
export async function submitQuote(gardenId: string, designId: string, input: QuoteInput): Promise<Submitted> {
  const body = { designId, ...input, phone: input.phone.trim() || null, message: input.message.trim() || null }
  const response = await send(requests(gardenId), {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(body),
  })
  return (await response.json()) as Submitted
}

/** The customer's latest request for the garden, or null when there is none. */
export async function myQuote(gardenId: string): Promise<MyQuote | null> {
  const response = await send(requests(gardenId))
  return response.status === 204 ? null : ((await response.json()) as MyQuote)
}
