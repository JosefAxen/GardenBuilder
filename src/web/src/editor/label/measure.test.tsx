// @vitest-environment jsdom
import { cleanup, render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it } from 'vitest'
import type { SceneDocument, SceneElement, SurfaceElement } from '../../api/scene'
import { useCatalogStore } from '../catalogStore'
import { useSceneStore } from '../sceneStore'
import { PlantLabel } from './PlantLabel'

const plot = {
  kind: 'plot',
  id: 'plot',
  status: 'existing-keep',
  measurementSource: 'estimated',
  sloped: false,
  points: [{ x: -10, y: -10 }, { x: 10, y: -10 }, { x: 10, y: 10 }, { x: -10, y: 10 }],
} as SceneElement

/** A new 6 × 7 m lawn: 42 m². */
const lawn: SurfaceElement = {
  kind: 'surface',
  id: 'lawn',
  status: 'new',
  measurementSource: 'estimated',
  articleId: null,
  material: 'grass',
  points: [{ x: -3, y: -8 }, { x: 3, y: -8 }, { x: 3, y: -1 }, { x: -3, y: -1 }],
}

function show(element: SceneElement, sloped = false) {
  const document = { formatVersion: 4, elements: [{ ...plot, sloped }, element] } as SceneDocument
  useSceneStore.getState().load(document)
  useSceneStore.getState().select(element.id)
  return render(<PlantLabel />)
}

const current = () => useSceneStore.getState().document.elements.find((e) => e.id === 'lawn') as SurfaceElement

describe('the measure field on the label', () => {
  beforeEach(() => useCatalogStore.setState({ articles: [] }))
  afterEach(cleanup)

  it('shows the size of a new lawn', () => {
    show(lawn)
    expect(screen.getByText('Yta ca 42 m²')).toBeTruthy()
  })

  it('typing 38 and pressing Enter measures the lawn', async () => {
    show(lawn)
    await userEvent.type(screen.getByLabelText('Jag har mätt (m²)'), '38{Enter}')
    expect(screen.getByText('Eget mått: 38 m²')).toBeTruthy()
    expect(current().measured).toBe(38)
  })

  it('"Ta bort mått" takes the measure away', async () => {
    show({ ...lawn, measurementSource: 'customer', measured: 42 })
    await userEvent.click(screen.getByRole('button', { name: 'Ta bort mått' }))
    expect(screen.queryByText(/Eget mått/)).toBeNull()
    expect(current().measurementSource).toBe('estimated')
  })

  it('a kept existing part has no field', () => {
    show({ ...lawn, status: 'existing-keep' })
    expect(screen.queryByLabelText(/Jag har mätt/)).toBeNull()
  })

  it('a part that is removed can be measured too', () => {
    show({ ...lawn, status: 'existing-remove' })
    expect(screen.getByLabelText('Jag har mätt (m²)')).toBeTruthy()
  })

  it('a sloped plot shows why the price will not narrow', () => {
    show(lawn, true)
    expect(screen.getByText('Tomten lutar, så priset blir inte snävare av ett eget mått. Säljaren mäter vid platsbesöket.')).toBeTruthy()
  })

  it('a size too large for the plot is refused and the number stays', async () => {
    show(lawn)
    const field = screen.getByLabelText('Jag har mätt (m²)') as HTMLInputElement
    await userEvent.type(field, '500')
    await userEvent.click(screen.getByRole('button', { name: 'Spara mått' }))
    expect(screen.getByText('Befintlig yta (gräs) blir för stor för tomten.')).toBeTruthy()
    expect(field.value).toBe('500')
    expect(current().measured).toBeUndefined()
  })

  it('a hedge shows its length in meters', () => {
    show({ kind: 'line', id: 'lawn', status: 'new', measurementSource: 'estimated', articleId: null, points: [{ x: -5, y: -8 }, { x: 5, y: -8 }] })
    expect(screen.getByText('Längd ca 10 m')).toBeTruthy()
    expect(screen.getByLabelText('Jag har mätt (m)')).toBeTruthy()
  })
})
