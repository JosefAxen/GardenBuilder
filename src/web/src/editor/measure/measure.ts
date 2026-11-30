import type { LineElement, Point2, SceneDocument, SceneElement, SurfaceElement } from '../../api/scene'
import { findArticle, useCatalogStore } from '../catalogStore'
import { distanceToPolygon } from '../geometry'
import { selectionName } from '../label/labelFacts'
import { useSceneStore } from '../sceneStore'
import { PLOT_TOLERANCE } from '../shapeCommands'

/** The largest measure the server takes, in m² or meters (SceneValidator.MaxMeasured). */
export const MAX_MEASURED = 10_000

const NOT_POSITIVE = 'Skriv ett mått större än 0.'
const TOO_LARGE = 'Måttet kan vara högst 10 000.'

/** Signed area by the shoelace formula; positive when the corners run counter-clockwise. */
function signedArea(points: Point2[]): number {
  return points.reduce((sum, p, i) => {
    const q = points[(i + 1) % points.length]
    return sum + p.x * q.y - q.x * p.y
  }, 0) / 2
}

function length(points: Point2[]): number {
  return points.slice(1).reduce((sum, p, i) => sum + Math.hypot(p.x - points[i].x, p.y - points[i].y), 0)
}

/** Square meters for a surface, meters for a line, null for what is not priced by size. Same as the server. */
export function sizeOf(element: SceneElement): number | null {
  if (element.kind === 'surface') return Math.abs(signedArea(element.points))
  if (element.kind === 'line') return length(element.points)
  return null
}

/** A surface or line that is priced: new, or existing and removed. Kept existing parts cost nothing. */
export function isMeasurable(element: SceneElement): element is SurfaceElement | LineElement {
  return (element.kind === 'surface' || element.kind === 'line') && element.status !== 'existing-keep'
}

/** The area-weighted centroid of a polygon. */
function centroid(points: Point2[]): Point2 {
  const area = signedArea(points)
  let x = 0
  let y = 0
  points.forEach((p, i) => {
    const q = points[(i + 1) % points.length]
    const cross = p.x * q.y - q.x * p.y
    x += (p.x + q.x) * cross
    y += (p.y + q.y) * cross
  })
  return { x: x / (6 * area), y: y / (6 * area) }
}

/** The point halfway along a line's length. */
function midpointAlong(points: Point2[]): Point2 {
  let left = length(points) / 2
  for (let i = 1; i < points.length; i++) {
    const a = points[i - 1]
    const b = points[i]
    const segment = Math.hypot(b.x - a.x, b.y - a.y)
    if (left <= segment && segment > 0) return { x: a.x + ((b.x - a.x) * left) / segment, y: a.y + ((b.y - a.y) * left) / segment }
    left -= segment
  }
  return points[points.length - 1]
}

/**
 * The part's corners scaled around its middle until its size is value: a surface by √(value / area) around its
 * centroid, a line by value / length around the point halfway along it. The form and the place stay the same.
 */
export function scaledTo(element: SurfaceElement | LineElement, value: number): Point2[] {
  const size = sizeOf(element) ?? 0
  if (size <= 0) return element.points
  const factor = element.kind === 'surface' ? Math.sqrt(value / size) : value / size
  const middle = element.kind === 'surface' ? centroid(element.points) : midpointAlong(element.points)
  return element.points.map((p) => ({ x: middle.x + (p.x - middle.x) * factor, y: middle.y + (p.y - middle.y) * factor }))
}

/** Why the part cannot get this measure, in Swedish, or null when it can. */
export function measureProblem(document: SceneDocument, id: string, value: number): string | null {
  if (!(value > 0)) return NOT_POSITIVE
  if (value > MAX_MEASURED) return TOO_LARGE
  const element = document.elements.find((e) => e.id === id)
  if (!element || !isMeasurable(element)) return null
  const plot = document.elements.find((e) => e.kind === 'plot')
  if (plot && scaledTo(element, value).some((p) => distanceToPolygon(p, plot.points) > PLOT_TOLERANCE)) {
    const article = findArticle(element.articleId, useCatalogStore.getState().articles)
    return `${selectionName(element, article)} blir för stor för tomten.`
  }
  return null
}

/** Measures the selected part: runs the command, or returns why it cannot and changes nothing. */
export function measureSelected(value: number): string | null {
  const { document, selectedId, execute } = useSceneStore.getState()
  if (!selectedId) return null
  const problem = measureProblem(document, selectedId, value)
  if (problem) return problem
  execute({ type: 'measure', id: selectedId, value })
  return null
}
