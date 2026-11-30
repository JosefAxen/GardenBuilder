import { useEffect, useState } from 'react'
import { Link } from 'react-router'
import { type CaseFilter, type CaseList, CONFIDENCE_NAMES, listCases, STATUS_NAMES } from '../../api/adminQuotes'
import { Badge, Card, Notice } from '../../ui'
import { formatRange } from '../../editor/priceFormat'
import './quotes.css'

const when = new Intl.DateTimeFormat('sv-SE', { day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit' })

const FILTERS: [CaseFilter, string][] = [
  ['open', 'Öppna'],
  ['all', 'Alla'],
  ...Object.entries(STATUS_NAMES).map(([code, name]) => [code as CaseFilter, name] as [CaseFilter, string]),
]

/** "Förfrågningar": the customers' quote cases, newest first, with unread ones marked. */
export function QuoteList() {
  const [filter, setFilter] = useState<CaseFilter>('open')
  const [list, setList] = useState<CaseList | null>(null)
  const [failed, setFailed] = useState(false)

  useEffect(() => {
    let current = true
    listCases(filter)
      .then((result) => {
        if (current) {
          setList(result)
          setFailed(false)
        }
      })
      .catch(() => current && setFailed(true))
    return () => {
      current = false
    }
  }, [filter])

  return (
    <Card as="section" className="admin-card quote-list" aria-labelledby="quote-list-title">
      <div className="quote-list__head">
        <h2 id="quote-list-title">
          Förfrågningar
          {list && list.unread > 0 && <span className="quote-list__count">{list.unread} {list.unread === 1 ? 'ny' : 'nya'}</span>}
        </h2>
        <label className="quote-list__filter">
          <span>Visa</span>
          <select value={filter} onChange={(e) => setFilter(e.target.value as CaseFilter)}>
            {FILTERS.map(([value, name]) => (
              <option key={value} value={value}>
                {name}
              </option>
            ))}
          </select>
        </label>
      </div>

      {failed && <Notice tone="error">Förfrågningarna kunde inte hämtas. Ladda om sidan.</Notice>}
      {list && list.items.length === 0 && <p className="admin-muted">Inga förfrågningar här ännu.</p>}
      {list && list.items.length > 0 && (
        <table className="quote-table">
          <thead>
            <tr>
              <th scope="col">Status</th>
              <th scope="col">Kund</th>
              <th scope="col">Ort</th>
              <th scope="col">Pris</th>
              <th scope="col">Säkerhet</th>
              <th scope="col">Senast</th>
            </tr>
          </thead>
          <tbody>
            {list.items.map((item) => (
              <tr key={item.id} className={item.unread ? 'is-unread' : undefined}>
                <td>
                  <span className="quote-table__status">
                    {item.unread && <span className="quote-table__dot" aria-hidden />}
                    <Badge tone={item.status === 'new' ? 'new' : 'neutral'}>{STATUS_NAMES[item.status]}</Badge>
                    {item.unread && <Badge tone="warn">{item.kind === 'updated' ? 'Uppdaterad' : 'Ny'}</Badge>}
                  </span>
                </td>
                <td>
                  <Link to={`/admin/forfragningar/${item.id}`} className="quote-table__name">
                    {item.name}
                  </Link>
                  <span className="quote-table__street">{item.street}</span>
                </td>
                <td>{item.city}</td>
                <td className="num">{formatRange(item.low, item.high)}</td>
                <td>{CONFIDENCE_NAMES[item.confidence] ?? item.confidence}</td>
                <td className="num">{when.format(new Date(item.updatedAt))}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </Card>
  )
}
