import { beforeEach, describe, expect, it } from 'vitest'
import type { LineElement, Point2, SceneDocument, SurfaceElement } from '../../api/scene'
import { applyCommand, useSceneStore } from '../sceneStore'
import { isMeasurable, measureProblem, measureSelected, scaledTo, sizeOf } from './measure'

const plot = {
  kind: 'plot' as const,
  id: 'plot',
  status: 'existing-keep' as const,
  measurementSource: 'estimated' as const,
  sloped: false,
  points: [{ x: -10, y: -10 }, { x: 10, y: -10 }, { x: 10, y: 10 }, { x: -10, y: 10 }],
}

/** A new 6 × 7 m lawn (42 m²) around (1, 2). */
const lawn: SurfaceElement = {
  kind: 'surface',
  id: 'lawn',
  status: 'new',
  measurementSource: 'estimated',
  articleId: null,
  material: 'grass',
  points: [{ x: -2, y: -1.5 }, { x: 4, y: -1.5 }, { x: 4, y: 5.5 }, { x: -2, y: 5.5 }],
}

/** A new straight 10 m hedge from (-5, -8) to (5, -8). */
const hedge: LineElement = {
  kind: 'line',
  id: 'hedge',
  status: 'new',
  measurementSource: 'estimated',
  articleId: null,
  points: [{ x: -5, y: -8 }, { x: 0, y: -8 }, { x: 5, y: -8 }],
}

const scene: SceneDocument = { formatVersion: 4, elements: [plot, lawn, hedge] }

function centroid(points: Point2[]): Point2 {
  let area = 0
  let cx = 0
  let cy = 0
  points.forEach((p, i) => {
    const q = points[(i + 1) % points.length]
    const a = p.x * q.y - q.x * p.y
    area += a
    cx += (p.x + q.x) * a
    cy += (p.y + q.y) * a
  })
  return { x: cx / (3 * area), y: cy / (3 * area) }
}

function start(selectedId: string, document: SceneDocument = scene) {
  useSceneStore.setState({ document, past: [], future: [], pastSelected: [], selectedId, notice: null })
}

describe('measuring a part', () => {
  beforeEach(() => start('lawn'))

  it('sizeOf gives square meters for a surface and meters for a line', () => {
    expect(sizeOf(lawn)).toBeCloseTo(42, 6)
    expect(sizeOf(hedge)).toBeCloseTo(10, 6)
    expect(sizeOf(plot)).toBeNull()
  })

  it('a 6 × 7 lawn measured to 38 has area 38 and the same centroid', () => {
    const points = scaledTo(lawn, 38)
    expect(sizeOf({ ...lawn, points })).toBeCloseTo(38, 2)
    const before = centroid(lawn.points)
    const after = centroid(points)
    expect(after.x).toBeCloseTo(before.x, 6)
    expect(after.y).toBeCloseTo(before.y, 6)
  })

  it('a straight 10 m hedge measured to 12 is 12 long with the same midpoint', () => {
    const points = scaledTo(hedge, 12)
    expect(sizeOf({ ...hedge, points })).toBeCloseTo(12, 3)
    expect(points[1]).toEqual({ x: 0, y: -8 })
  })

  it('measure marks the part as measured by the customer', () => {
    expect(measureSelected(38)).toBeNull()
    const measured = useSceneStore.getState().document.elements.find((e) => e.id === 'lawn') as SurfaceElement
    expect(measured.measurementSource).toBe('customer')
    expect(measured.measured).toBe(38)
    expect(sizeOf(measured)).toBeCloseTo(38, 2)
  })

  it('measure then undo returns the exact previous document', () => {
    measureSelected(38)
    useSceneStore.getState().undo()
    expect(useSceneStore.getState().document).toBe(scene)
  })

  it('unmeasure keeps the points', () => {
    measureSelected(38)
    const measured = useSceneStore.getState().document
    const after = applyCommand(measured, { type: 'unmeasure', id: 'lawn' })
    const lawnAfter = after.elements.find((e) => e.id === 'lawn') as SurfaceElement
    expect(lawnAfter.measurementSource).toBe('estimated')
    expect(lawnAfter.measured).toBeUndefined()
    expect(lawnAfter.points).toEqual((measured.elements.find((e) => e.id === 'lawn') as SurfaceElement).points)
  })

  it('a kept existing surface is not measurable, and measuring it changes nothing', () => {
    const kept = { ...lawn, status: 'existing-keep' as const }
    expect(isMeasurable(kept)).toBe(false)
    expect(isMeasurable({ ...lawn, status: 'existing-remove' })).toBe(true)
    const document = { ...scene, elements: [plot, kept, hedge] }
    expect(applyCommand(document, { type: 'measure', id: 'lawn', value: 38 })).toBe(document)
  })

  it('a lawn that would leave the plot is refused and nothing changes', () => {
    const big: SurfaceElement = { ...lawn, points: [{ x: -9, y: -9 }, { x: 9, y: -9 }, { x: 9, y: 9 }, { x: -9, y: 9 }] }
    const document = { ...scene, elements: [plot, big, hedge] }
    start('lawn', document)

    expect(measureSelected(648)).toBe('Befintlig yta (gräs) blir för stor för tomten.')
    expect(useSceneStore.getState().document).toBe(document)
  })

  it('refuses zero and values over 10 000', () => {
    expect(measureProblem(scene, 'lawn', 0)).toBe('Skriv ett mått större än 0.')
    expect(measureProblem(scene, 'lawn', Number.NaN)).toBe('Skriv ett mått större än 0.')
    expect(measureProblem(scene, 'lawn', 10_001)).toBe('Måttet kan vara högst 10 000.')
  })
})
