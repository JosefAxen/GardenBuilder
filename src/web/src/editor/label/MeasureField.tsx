import { Ruler } from 'lucide-react'
import { useState } from 'react'
import type { SceneElement } from '../../api/scene'
import { Button, Field } from '../../ui'
import { measureSelected, sizeOf } from '../measure/measure'
import { useSceneStore } from '../sceneStore'

const SLOPED = 'Tomten lutar, så priset blir inte snävare av ett eget mått. Säljaren mäter vid platsbesöket.'
const oneDecimal = new Intl.NumberFormat('sv-SE', { maximumFractionDigits: 1 })

/**
 * The customer's own measure on a lawn, bed, hedge or fence: the size today, the measure if there is one, and a field
 * to type what the customer measured. Saving scales the part to that size, so the 3D scene and the price agree.
 */
export function MeasureField({ element, readOnly = false }: { element: SceneElement & { kind: 'surface' | 'line' }; readOnly?: boolean }) {
  const sloped = useSceneStore((s) => s.document.elements.some((e) => e.kind === 'plot' && e.sloped))
  const [text, setText] = useState('')
  const [problem, setProblem] = useState<string | null>(null)
  const unit = element.kind === 'surface' ? 'm²' : 'm'
  const size = sizeOf(element) ?? 0

  const save = () => {
    const why = measureSelected(Number(text.trim().replace(',', '.').replace(/\s/g, '')))
    setProblem(why)
    if (!why) setText('')
  }

  return (
    <div className="plant-label__measure">
      <p className="plant-label__size num">
        {element.kind === 'surface' ? 'Yta' : 'Längd'} ca {oneDecimal.format(size)} {unit}
      </p>
      {element.measurementSource === 'customer' && element.measured != null && (
        <div className="plant-label__measured">
          <span className="num">
            Eget mått: {oneDecimal.format(element.measured)} {unit}
          </span>
          {!readOnly && (
            <Button size="s" variant="quiet" onClick={() => useSceneStore.getState().execute({ type: 'unmeasure', id: element.id })}>
              Ta bort mått
            </Button>
          )}
        </div>
      )}
      {!readOnly && (
      <form
        className="plant-label__measure-form"
        onSubmit={(event) => {
          event.preventDefault()
          save()
        }}
      >
        <Field label={`Jag har mätt (${unit})`} error={problem ?? undefined} hint={sloped ? SLOPED : undefined}>
          {(field) => (
            <input
              {...field}
              inputMode="decimal"
              autoComplete="off"
              value={text}
              onChange={(event) => {
                setText(event.target.value)
                setProblem(null)
              }}
            />
          )}
        </Field>
        <Button type="submit" size="s" variant="secondary" icon={Ruler}>
          Spara mått
        </Button>
      </form>
      )}
    </div>
  )
}
