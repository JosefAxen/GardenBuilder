import { ArrowLeft } from 'lucide-react'
import { useEffect, useState } from 'react'
import { Link, useParams } from 'react-router'
import {
  type CaseDetail,
  type CaseEvent,
  type CaseStatus,
  changeStatus,
  CONFIDENCE_NAMES,
  getCase,
  getCaseScene,
  type PriceSnapshot,
  STATUS_NAMES,
} from '../../api/adminQuotes'
import type { SceneDocument } from '../../api/scene'
import { Card, Notice } from '../../ui'
import { formatRange } from '../../editor/priceFormat'
import { SceneViewer } from '../../editor/viewer/SceneViewer'
import './quotes.css'

const when = new Intl.DateTimeFormat('sv-SE', { day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit' })
const day = new Intl.DateTimeFormat('sv-SE', { day: 'numeric', month: 'short' })
const kronor = new Intl.NumberFormat('sv-SE', { maximumFractionDigits: 0, signDisplay: 'always' })
const quantity = new Intl.NumberFormat('sv-SE', { maximumFractionDigits: 1 })
const UNITS: Record<string, string> = { piece: 'st', meter: 'm', 'square-meter': 'm²', hour: 'h' }

function eventText(event: CaseEvent): string {
  const who = event.staffName ?? 'Personal'
  switch (event.type) {
    case 'submitted':
      return 'Kunden skickade förfrågan'
    case 'updated':
      return `Kunden skickade uppdatering ${event.requestNumber}`
    case 'opened':
      return `${who} öppnade ärendet`
    default:
      return `${who}: ${event.from ? STATUS_NAMES[event.from] : ''} → ${event.to ? STATUS_NAMES[event.to] : ''}`
  }
}

/** One quote case for staff: contact, status, the frozen design in 3D, the price as the customer saw it, and history. */
export function QuoteCasePage() {
  const { id = '' } = useParams()
  const [detail, setDetail] = useState<CaseDetail | null>(null)
  const [failed, setFailed] = useState(false)
  const [number, setNumber] = useState<number | null>(null)
  const [scene, setScene] = useState<SceneDocument | null>(null)

  useEffect(() => {
    getCase(id)
      .then((result) => {
        setDetail(result)
        setNumber((current) => current ?? result.requests.at(-1)?.number ?? null)
      })
      .catch(() => setFailed(true))
  }, [id])

  useEffect(() => {
    if (number === null) return
    let current = true
    getCaseScene(id, number)
      .then((result) => current && setScene(result))
      .catch(() => current && setFailed(true))
    return () => {
      current = false
    }
  }, [id, number])

  const setStatus = async (status: CaseStatus) => {
    try {
      await changeStatus(id, status)
      setDetail(await getCase(id))
    } catch {
      setFailed(true)
    }
  }

  const request = detail?.requests.find((r) => r.number === number)
  const previous = detail?.requests.find((r) => number !== null && r.number === number - 1)

  return (
    <div className="admin">
      <header className="admin-header">
        <Link to="/admin" className="admin-header__mark">
          <ArrowLeft aria-hidden size={18} strokeWidth={1.9} /> Förfrågningar
        </Link>
      </header>
      <main className="admin-main quote-case">
        {failed && <Notice tone="error">Ärendet kunde inte hämtas. Ladda om sidan.</Notice>}
        {detail && (
          <>
            <Card as="section" className="admin-card quote-case__contact" aria-labelledby="case-name">
              <div className="quote-case__title">
                <h1 id="case-name">{detail.contact.name}</h1>
                <label className="quote-list__filter">
                  <span>Status</span>
                  <select value={detail.status} onChange={(e) => void setStatus(e.target.value as CaseStatus)}>
                    {Object.entries(STATUS_NAMES).map(([code, name]) => (
                      <option key={code} value={code}>
                        {name}
                      </option>
                    ))}
                  </select>
                </label>
              </div>
              <dl className="quote-case__facts">
                <div>
                  <dt>E-post</dt>
                  <dd>
                    <a href={`mailto:${detail.contact.email}`}>{detail.contact.email}</a>
                  </dd>
                </div>
                {detail.contact.phone && (
                  <div>
                    <dt>Telefon</dt>
                    <dd>
                      <a href={`tel:${detail.contact.phone}`}>{detail.contact.phone}</a>
                    </dd>
                  </div>
                )}
                <div>
                  <dt>Adress</dt>
                  <dd>
                    {detail.contact.street}, {detail.contact.postalCode} {detail.contact.city}
                  </dd>
                </div>
              </dl>
              <p className="quote-case__way">Vill bli kontaktad via {detail.contact.contactBy === 'phone' ? 'telefon' : 'e-post'}</p>
              {detail.contact.message && <blockquote className="quote-case__message">{detail.contact.message}</blockquote>}
            </Card>

            <div className="quote-case__versions" role="group" aria-label="Förfrågningar från kunden">
              {detail.requests.map((r) => (
                <button key={r.number} type="button" className={r.number === number ? 'is-current' : undefined} aria-pressed={r.number === number} onClick={() => setNumber(r.number)}>
                  {r.number === 1 ? 'Förfrågan 1' : `Uppdatering ${r.number}`}, {day.format(new Date(r.submittedAt))}
                </button>
              ))}
            </div>

            <div className="quote-case__scene">{scene && <SceneViewer document={scene} />}</div>

            {request && <PriceTable price={request.price} previous={previous?.price} />}

            <Card as="section" className="admin-card" aria-labelledby="case-history">
              <h2 id="case-history">Historik</h2>
              <ol className="quote-case__history">
                {detail.events.map((event, index) => (
                  <li key={`${event.at}-${index}`}>
                    <span className="num">{when.format(new Date(event.at))}</span> {eventText(event)}
                  </li>
                ))}
              </ol>
            </Card>
          </>
        )}
      </main>
    </div>
  )
}

function PriceTable({ price, previous }: { price: PriceSnapshot; previous?: PriceSnapshot }) {
  const change = previous ? (price.total.low + price.total.high - previous.total.low - previous.total.high) / 2 : null
  return (
    <Card as="section" className="admin-card" aria-labelledby="case-price">
      <h2 id="case-price">Pris som kunden såg</h2>
      <table className="quote-table">
        <tbody>
          {price.lines.map((line, index) => (
            <tr key={`${line.label}-${index}`}>
              <td>{line.label}</td>
              <td className="num">
                {quantity.format(line.quantity)} {UNITS[line.unit] ?? line.unit}
              </td>
              <td className="num">{formatRange(line.amount.low, line.amount.high)}</td>
            </tr>
          ))}
        </tbody>
        <tfoot>
          <tr>
            <th scope="row">Totalt inkl. moms</th>
            <td />
            <td className="num">{formatRange(price.total.low, price.total.high)}</td>
          </tr>
          <tr>
            <td>Varav moms</td>
            <td />
            <td className="num">{formatRange(price.vat.low, price.vat.high)}</td>
          </tr>
        </tfoot>
      </table>
      <p className="admin-muted">
        Säkerhet: {CONFIDENCE_NAMES[price.confidence] ?? price.confidence}
        {change !== null && change !== 0 && <> · {kronor.format(change)} kr mot förra förfrågan</>}
      </p>
    </Card>
  )
}
