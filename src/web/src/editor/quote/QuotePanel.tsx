import { Send, X } from 'lucide-react'
import { type FormEvent, type KeyboardEvent as ReactKeyboardEvent, useEffect, useRef, useState } from 'react'
import { createPortal } from 'react-dom'
import { CLOSED, type ContactBy, missingText, type QuoteInput } from '../../api/quotes'
import { Button, Field, IconButton, Notice } from '../../ui'
import { isMeasurable } from '../measure/measure'
import { formatRange } from '../priceFormat'
import { usePriceStore } from '../priceStore'
import { useSaveStore } from '../saveStore'
import { useSceneStore } from '../sceneStore'
import { loadQuote, sendQuote, useQuoteStore } from './quoteStore'
import './quote.css'

const APPROXIMATE = 'Priset är ungefärligt. Den bindande offerten kommer från säljaren.'
const PRIVACY = 'Vi använder dina uppgifter bara för att kontakta dig om din trädgård och din offert.'
const day = new Intl.DateTimeFormat('sv-SE', { day: 'numeric', month: 'short' })

/** "Skicka förfrågan" in the header, the date of the latest request, and the panel it opens. */
export function QuoteButton() {
  const gardenId = useSaveStore((s) => s.gardenId)
  const revision = useSaveStore((s) => s.revision)
  const saveStatus = useSaveStore((s) => s.status)
  const mine = useQuoteStore((s) => s.mine)
  const [open, setOpen] = useState(false)

  // Read again after every save, so "Skicka uppdatering" appears once the design has changed.
  useEffect(() => {
    if (gardenId) void loadQuote(gardenId)
  }, [gardenId, revision])

  const closed = mine?.status === 'closed'
  const saved = saveStatus === 'saved' || saveStatus === 'idle'
  const label = mine?.changedSince ? 'Skicka uppdatering' : 'Skicka förfrågan'

  return (
    <div className="quote-entry">
      {mine && <span className="quote-entry__sent">{closed ? CLOSED : `Förfrågan skickad ${day.format(new Date(mine.submittedAt))}`}</span>}
      {/* After a request, the button waits until the design has changed: sending the same design again does nothing. */}
      <Button variant="accent" size="s" icon={Send} disabled={!gardenId || !saved || closed || (mine !== null && !mine.changedSince)} onClick={() => setOpen(true)}>
        {label}
      </Button>
      {/* On the page itself: inside the header, the scene's label and shelf would cover it. */}
      {open && createPortal(<QuotePanel onClose={() => setOpen(false)} />, document.body)}
    </div>
  )
}

const EMPTY: QuoteInput = { name: '', email: '', phone: '', street: '', postalCode: '', city: '', contactBy: 'email', message: '', website: '' }

function QuotePanel({ onClose }: { onClose: () => void }) {
  const mine = useQuoteStore((s) => s.mine)
  const { state, message, fieldErrors } = useQuoteStore()
  const estimate = usePriceStore((s) => s.estimate)
  const elements = useSceneStore((s) => s.document.elements)
  const [input, setInput] = useState<QuoteInput>(() =>
    mine ? { ...mine.contact, phone: mine.contact.phone ?? '', message: '', website: '' } : EMPTY,
  )
  const [sentWay, setSentWay] = useState<ContactBy | null>(null)
  const dialog = useRef<HTMLDivElement>(null)

  useEffect(() => {
    useQuoteStore.setState({ state: 'idle', message: null, fieldErrors: {} })
    dialog.current?.querySelector<HTMLInputElement>('input:not([tabindex="-1"])')?.focus()
  }, [])

  const sloped = elements.some((e) => e.kind === 'plot' && e.sloped)
  const measurable = elements.filter(isMeasurable)
  const estimated = measurable.filter((e) => e.measurementSource !== 'customer').length
  const missing = estimate?.missingArticles ?? 0

  const change = (key: keyof QuoteInput) => (value: string) => setInput((current) => ({ ...current, [key]: value }))

  const submit = async (event: FormEvent) => {
    event.preventDefault()
    await sendQuote(input)
    if (useQuoteStore.getState().state === 'sent') setSentWay(input.contactBy)
  }

  const onKeyDown = (event: ReactKeyboardEvent) => {
    if (event.key !== 'Escape') return
    event.stopPropagation()
    event.nativeEvent.stopImmediatePropagation()
    onClose()
  }

  return (
    <div className="quote-sheet" role="dialog" aria-modal="true" aria-labelledby="quote-title" onKeyDown={onKeyDown}>
      <div ref={dialog} className="quote-sheet__panel">
        <header className="quote-sheet__head">
          <h2 id="quote-title">{mine?.changedSince ? 'Skicka uppdatering' : 'Skicka förfrågan'}</h2>
          <IconButton icon={X} label="Stäng" onClick={onClose} />
        </header>

        {sentWay ? (
          <div className="quote-sheet__thanks" role="status">
            <p>Tack! Din förfrågan är skickad. Säljaren hör av sig via {sentWay === 'phone' ? 'telefon' : 'e-post'}.</p>
            <Button variant="primary" onClick={onClose}>
              Tillbaka till trädgården
            </Button>
          </div>
        ) : (
          <form className="quote-sheet__form" onSubmit={(event) => void submit(event)} noValidate>
            <div className="quote-sheet__price">
              {estimate && <b className="num">{formatRange(estimate.total.low, estimate.total.high)}</b>}
              <p>{APPROXIMATE}</p>
            </div>

            {estimated > 0 && !sloped && (
              <Notice tone="info">
                {estimated} av {measurable.length} delar har uppskattade mått. Mät gärna innan du skickar, så blir priset säkrare.
              </Notice>
            )}
            {missing > 0 && <Notice tone="warn">{missingText(missing)}</Notice>}

            <Text label="Namn" value={input.name} error={fieldErrors.name} onChange={change('name')} autoComplete="name" />
            <Text label="E-post" value={input.email} error={fieldErrors.email} onChange={change('email')} autoComplete="email" type="email" />
            <Text label="Telefon (frivilligt)" value={input.phone} error={fieldErrors.phone} onChange={change('phone')} autoComplete="tel" type="tel" />
            <Text label="Gatuadress" value={input.street} error={fieldErrors.street} onChange={change('street')} autoComplete="street-address" />
            <div className="quote-sheet__row">
              <Text label="Postnummer" value={input.postalCode} error={fieldErrors.postalCode} onChange={change('postalCode')} autoComplete="postal-code" inputMode="numeric" />
              <Text label="Ort" value={input.city} error={fieldErrors.city} onChange={change('city')} autoComplete="address-level2" />
            </div>

            <fieldset className="quote-sheet__way">
              <legend>Hur vill du bli kontaktad?</legend>
              {(['email', 'phone'] as const).map((way) => (
                <label key={way}>
                  <input type="radio" name="contactBy" value={way} checked={input.contactBy === way} onChange={() => change('contactBy')(way)} />
                  {way === 'email' ? 'Via e-post' : 'Via telefon'}
                </label>
              ))}
              {fieldErrors.contactBy && <p className="quote-sheet__error">{fieldErrors.contactBy}</p>}
            </fieldset>

            <Field label="Något du vill berätta? (frivilligt)" error={fieldErrors.message}>
              {(field) => <textarea {...field} rows={3} maxLength={2000} value={input.message} onChange={(e) => change('message')(e.target.value)} />}
            </Field>

            {/* People never see this field; robots fill in every field they find. */}
            <input className="quote-sheet__trap" name="website" tabIndex={-1} autoComplete="off" aria-hidden value={input.website} onChange={(e) => change('website')(e.target.value)} />

            {message && state === 'failed' && <Notice tone="error">{message}</Notice>}

            <Button type="submit" variant="accent" icon={Send} disabled={missing > 0 || state === 'sending'}>
              {mine?.changedSince ? 'Skicka uppdatering' : 'Skicka förfrågan'}
            </Button>
            <p className="quote-sheet__privacy">{PRIVACY}</p>
          </form>
        )}
      </div>
    </div>
  )
}

function Text({
  label,
  value,
  error,
  onChange,
  type = 'text',
  autoComplete,
  inputMode,
}: {
  label: string
  value: string
  error?: string
  onChange: (value: string) => void
  type?: string
  autoComplete?: string
  inputMode?: 'numeric'
}) {
  return (
    <Field label={label} error={error}>
      {(field) => <input {...field} type={type} autoComplete={autoComplete} inputMode={inputMode} value={value} onChange={(e) => onChange(e.target.value)} />}
    </Field>
  )
}
