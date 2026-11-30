import type { ReactNode } from 'react'
import { Link } from 'react-router'
import { QuoteButton } from '../quote/QuotePanel'
import { SaveStatus } from '../SaveStatus'

/**
 * The fir header: the wordmark and save status on the left, the price and "Skicka förfrågan" on the right. The step
 * bar comes with the customer flow (delprojekt 12).
 */
export function EditorHeader({ price }: { price?: ReactNode }) {
  return (
    <header className="editor-header">
      <div className="editor-brand">
        <Link to="/" className="editor-brand__mark">
          GardenBuilder
        </Link>
        <SaveStatus />
      </div>
      <div className="editor-header__end">
        {price}
        <QuoteButton />
      </div>
    </header>
  )
}
