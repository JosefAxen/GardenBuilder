// @vitest-environment jsdom
import { act, cleanup, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { SceneDocument, SceneElement } from '../../api/scene'
import { useSceneStore } from '../sceneStore'

vi.mock('../SceneCanvas', () => ({ SceneCanvas: () => <div data-testid="canvas" /> }))

const { SceneViewer } = await import('./SceneViewer')

const lawn = {
  kind: 'surface',
  id: 'lawn',
  status: 'new',
  measurementSource: 'customer',
  measured: 42,
  articleId: null,
  material: 'grass',
  points: [{ x: -3, y: -8 }, { x: 3, y: -8 }, { x: 3, y: -1 }, { x: -3, y: -1 }],
} as SceneElement

const document: SceneDocument = {
  formatVersion: 4,
  elements: [
    { kind: 'plot', id: 'plot', status: 'existing-keep', measurementSource: 'estimated', sloped: false, points: [{ x: -10, y: -10 }, { x: 10, y: -10 }, { x: 10, y: 10 }, { x: -10, y: 10 }] } as SceneElement,
    lawn,
  ],
}

describe('the read-only scene viewer', () => {
  afterEach(cleanup)

  it('commands change nothing while it shows a scene', () => {
    render(<SceneViewer document={document} />)
    useSceneStore.getState().execute({ type: 'remove', id: 'lawn' })
    expect(useSceneStore.getState().document).toBe(document)
  })

  it('the label shows the measure but no buttons or field', () => {
    render(<SceneViewer document={document} />)
    act(() => useSceneStore.getState().select('lawn'))
    expect(screen.getByText('Eget mått: 42 m²')).toBeTruthy()
    expect(screen.queryByRole('button', { name: /Ta bort/ })).toBeNull()
    expect(screen.queryByLabelText(/Jag har mätt/)).toBeNull()
  })

  it('leaving the viewer puts back the design that was there, so a customer garden never reaches the editor', () => {
    const before: SceneDocument = { formatVersion: 4, elements: [] }
    useSceneStore.getState().load(before)
    const { unmount } = render(<SceneViewer document={document} />)
    unmount()
    expect(useSceneStore.getState().document).toBe(before)
  })

  it('leaving the viewer makes the editor editable again', () => {
    const { unmount } = render(<SceneViewer document={document} />)
    unmount()
    expect(useSceneStore.getState().readOnly).toBe(false)
  })
})
