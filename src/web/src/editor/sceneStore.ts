import { create } from 'zustand'
import type { Point2, RoofShape, SceneDocument, SceneElement, SceneView, SurfaceMaterial } from '../api/scene'
import type { CatalogArticle } from '../api/catalog'
import { demoScene, stressElements } from './demoScene'
import { placementProblem } from './placement'
import { nearPlot } from './dream/viewRules'
import { isMeasurable, scaledTo } from './measure/measure'

/**
 * Editor state. The scene document lives here and React Three Fiber renders from it;
 * no state lives only in three.js objects. Every change to the document is a command, which gives undo and redo.
 */
export type SceneCommand =
  | { type: 'add'; element: SceneElement }
  | { type: 'move'; id: string; position: Point2; rotation?: number }
  /** Swaps the article but keeps place and rotation, so the customer can quickly try alternatives. */
  | { type: 'replace'; id: string; articleId: string; material?: SurfaceMaterial }
  /** Deletes a new element. An existing one stays in the scene, marked 'existing-remove', so it can be priced and kept again. */
  | { type: 'remove'; id: string }
  /** Takes back the removal of an existing element. */
  | { type: 'keep'; id: string }
  /** Several commands that undo and redo as one step. */
  | { type: 'batch'; commands: SceneCommand[] }
  /** The whole scene at once, for example a design proposal the customer tries. Undo brings back the scene before. */
  | { type: 'replace-scene'; document: SceneDocument }
  /** Shape commands, for the plot and buildings only: move, add or remove one corner, or draw all corners anew. */
  | { type: 'move-point'; id: string; index: number; point: Point2 }
  /** Inserts a corner before index (index equal to the number of corners adds it last). */
  | { type: 'insert-point'; id: string; index: number; point: Point2 }
  /** Removes a corner, but never below three. */
  | { type: 'remove-point'; id: string; index: number }
  | { type: 'redraw'; id: string; points: Point2[] }
  /** The house's colours and roof, for example as the photos showed them. Null colours are left out. */
  | { type: 'house-look'; id: string; wallColor: string | null; roofColor: string | null; roof: RoofShape }
  /** A saved camera view for dream images. Check it with viewProblem first. */
  /** The customer's own measure: scales a surface or line to that size (m² or m) and marks it measured. */
  | { type: 'measure'; id: string; value: number }
  /** Takes the customer's measure away again; the shape stays. */
  | { type: 'unmeasure'; id: string }
  | { type: 'add-view'; view: SceneView }
  | { type: 'remove-view'; id: string }

const MIN_CORNERS = 3

/**
 * Changes the corners of a plot or a building; everything else is left as it is. A new plot also drops the saved views
 * that are now too far from it, in the same step: the server refuses a design with such a view, so keeping it would
 * stop every later save. Undo brings the view back together with the old plot.
 */
function reshape(document: SceneDocument, id: string, change: (points: Point2[]) => Point2[] | null): SceneDocument {
  const reshaped = updateElement(document, id, (e) => {
    if (e.kind !== 'plot' && e.kind !== 'building') return e
    const points = change(e.points)
    return points && points.length >= MIN_CORNERS ? { ...e, points } : e
  })
  const plot = reshaped.elements.find((e) => e.id === id)
  if (reshaped === document || plot?.kind !== 'plot' || !reshaped.views) return reshaped
  const views = reshaped.views.filter((v) => nearPlot(v, plot.points))
  return views.length === reshaped.views.length ? reshaped : { ...reshaped, views }
}

/**
 * Changes the one element with this id. Returns the same document when there is no such element or the update
 * leaves it as it was, so a command that changes nothing can be recognised and does not become an undo step.
 */
function updateElement(document: SceneDocument, id: string, update: (e: SceneElement) => SceneElement): SceneDocument {
  const index = document.elements.findIndex((e) => e.id === id)
  if (index < 0) return document
  const updated = update(document.elements[index])
  if (updated === document.elements[index]) return document
  return { ...document, elements: document.elements.with(index, updated) }
}

/** Applies a command. Returns the same document object when nothing changes. */
export function applyCommand(document: SceneDocument, command: SceneCommand): SceneDocument {
  switch (command.type) {
    case 'add':
      return { ...document, elements: [...document.elements, command.element] }
    case 'move':
      return updateElement(document, command.id, (e) => {
        if (e.kind !== 'point' || e.status === 'existing-remove') return e
        const rotation = command.rotation ?? e.rotation
        const unchanged = e.position.x === command.position.x && e.position.y === command.position.y && e.rotation === rotation
        return unchanged ? e : { ...e, position: command.position, rotation }
      })
    case 'replace':
      // Only elements that point at an article can be swapped; the plot and buildings have none. A surface also
      // takes the new article's material, so the scene and the catalog say the same thing.
      return updateElement(document, command.id, (e) => {
        if (!('articleId' in e) || e.status === 'existing-remove') return e
        const material = e.kind === 'surface' && command.material ? command.material : undefined
        if (e.articleId === command.articleId && (material === undefined || (e.kind === 'surface' && e.material === material))) return e
        return material ? { ...e, articleId: command.articleId, material } : { ...e, articleId: command.articleId }
      })
    case 'remove': {
      const element = document.elements.find((e) => e.id === command.id)
      if (!element) return document
      if (element.status === 'new') return { ...document, elements: document.elements.filter((e) => e.id !== command.id) }
      return updateElement(document, command.id, (e) => (e.status === 'existing-keep' ? { ...e, status: 'existing-remove' } : e))
    }
    case 'keep':
      return updateElement(document, command.id, (e) => (e.status === 'existing-remove' ? { ...e, status: 'existing-keep' } : e))
    case 'batch':
      return command.commands.reduce(applyCommand, document)
    case 'replace-scene':
      return command.document
    case 'move-point':
      return reshape(document, command.id, (points) => {
        const old = points[command.index]
        if (!old || (old.x === command.point.x && old.y === command.point.y)) return null
        return points.with(command.index, command.point)
      })
    case 'insert-point':
      return reshape(document, command.id, (points) =>
        command.index < 0 || command.index > points.length ? null : points.toSpliced(command.index, 0, command.point),
      )
    case 'remove-point':
      return reshape(document, command.id, (points) =>
        command.index < 0 || command.index >= points.length || points.length <= MIN_CORNERS ? null : points.toSpliced(command.index, 1),
      )
    case 'redraw':
      return reshape(document, command.id, () => command.points)
    case 'house-look':
      return updateElement(document, command.id, (e) => {
        if (e.kind !== 'building') return e
        const next = {
          ...e,
          roof: command.roof,
          ...(command.wallColor ? { wallColor: command.wallColor } : {}),
          ...(command.roofColor ? { roofColor: command.roofColor } : {}),
        }
        return next.roof === e.roof && next.wallColor === e.wallColor && next.roofColor === e.roofColor ? e : next
      })
    case 'measure':
      return updateElement(document, command.id, (e) => {
        if (!isMeasurable(e)) return e
        const measured = Math.round(command.value * 100) / 100
        return { ...e, points: scaledTo(e, command.value), measurementSource: 'customer', measured }
      })
    case 'unmeasure':
      return updateElement(document, command.id, (e) => {
        if (!isMeasurable(e) || e.measurementSource !== 'customer') return e
        const { measured: _measured, ...rest } = e
        return { ...rest, measurementSource: 'estimated' }
      })
    case 'add-view':
      return { ...document, views: [...(document.views ?? []), command.view] }
    case 'remove-view': {
      const views = document.views ?? []
      if (!views.some((v) => v.id === command.id)) return document
      return { ...document, views: views.filter((v) => v.id !== command.id) }
    }
  }
}

/** What a click in the scene does. */
export type Tool =
  | { mode: 'select' }
  | { mode: 'place'; articleId: string }
  | { mode: 'line'; articleId: string; start?: Point2 }
  /** Handles on the corners of the plot or a building. */
  | { mode: 'shape'; id: string }
  /** Drawing the plot or a building anew, corner by corner. */
  | { mode: 'draw'; id: string; points: Point2[] }
  /** Showing where a photo was taken: first where the customer stood, then the direction. */
  | { mode: 'pin'; photoId: string; position?: Point2 }

/** A corner being dragged in the shape tool. insert: a mid-edge handle, so the drop adds a corner before index. */
export type ShapeDrag = { id: string; index: number; insert: boolean; point: Point2 }

/** An element being dragged. Kept outside the document until the drop, so one drag is one undo step. */
export type Drag = { id: string; position: Point2; offset: Point2; moved: boolean }

export type Perf = { fps: number; drawCalls: number; triangles: number }

type SceneState = {
  document: SceneDocument
  past: SceneDocument[]
  future: SceneDocument[]
  /** What was selected before each step in past, so undo can select it again (for example the original after "Byt"). */
  pastSelected: (string | null)[]
  selectedId: string | null
  tool: Tool
  drag: Drag | null
  shapeDrag: ShapeDrag | null
  /** 'top' looks straight down with north up, for shaping the plot and pinning photos. */
  view: 'perspective' | 'top'
  /** Ground point under the pointer, for the placement preview. */
  hover: Point2 | null
  /** A short message to the customer, in Swedish, for example why something could not be placed. */
  notice: string | null
  detail: 'low' | 'high'
  perf: Perf | null
  /** While on, the scene is drawn every frame so the fps reading means something; otherwise only on change. */
  measuring: boolean
  /** Showing a frozen design in admin: it can be looked at and selected, but no command changes it. */
  readOnly: boolean
  execute: (command: SceneCommand) => void
  /** Shows a saved design. Not a command and not an undo step: undo can never take back the loading itself. */
  load: (document: SceneDocument) => void
  undo: () => void
  redo: () => void
  select: (id: string | null) => void
  setTool: (tool: Tool) => void
  setDrag: (drag: Drag | null) => void
  setShapeDrag: (shapeDrag: ShapeDrag | null) => void
  setView: (view: 'perspective' | 'top') => void
  /** Ends a drag where the pointer was released: one move, or nothing if the spot is not allowed. */
  dropDrag: () => void
  /** Ends a drag that was interrupted (the window lost focus, the browser cancelled the pointer): nothing moves. */
  cancelDrag: () => void
  setHover: (hover: Point2 | null) => void
  setNotice: (notice: string | null) => void
  setDetail: (detail: 'low' | 'high') => void
  setPerf: (perf: Perf) => void
  setMeasuring: (on: boolean) => void
}

export const useSceneStore = create<SceneState>((set, get) => ({
  document: demoScene,
  past: [],
  future: [],
  pastSelected: [],
  selectedId: null,
  tool: { mode: 'select' },
  drag: null,
  shapeDrag: null,
  view: 'perspective',
  hover: null,
  notice: null,
  detail: 'high',
  perf: null,
  measuring: false,
  readOnly: false,
  execute: (command) =>
    set((state) => {
      if (state.readOnly) return state
      const document = applyCommand(state.document, command)
      if (document === state.document) return state
      return { document, past: [...state.past, state.document], pastSelected: [...state.pastSelected, state.selectedId], future: [], notice: null }
    }),
  load: (document) => set({ document, past: [], pastSelected: [], future: [], selectedId: null, drag: null, shapeDrag: null, notice: null }),
  undo: () =>
    set((state) => {
      const previous = state.past.at(-1)
      if (!previous) return state
      const exists = (id: string | null | undefined) => id != null && previous.elements.some((e) => e.id === id)
      const before = state.pastSelected.at(-1)
      const selectedId = exists(before) ? before! : exists(state.selectedId) ? state.selectedId : null
      return { document: previous, past: state.past.slice(0, -1), pastSelected: state.pastSelected.slice(0, -1), future: [state.document, ...state.future], selectedId }
    }),
  redo: () =>
    set((state) => {
      const [next, ...rest] = state.future
      if (!next) return state
      const selectedId = state.selectedId && next.elements.some((e) => e.id === state.selectedId) ? state.selectedId : null
      return { document: next, past: [...state.past, state.document], pastSelected: [...state.pastSelected, state.selectedId], future: rest, selectedId }
    }),
  select: (selectedId) => set({ selectedId }),
  setTool: (tool) => set({ tool, hover: null, notice: null }),
  setDrag: (drag) => set({ drag }),
  setShapeDrag: (shapeDrag) => set({ shapeDrag }),
  setView: (view) => set({ view }),
  dropDrag: () => {
    const { drag, document, execute } = get()
    if (!drag) return
    set({ drag: null })
    if (!drag.moved) return
    const problem = placementProblem(document, [drag.position])
    if (problem) set({ notice: problem })
    else execute({ type: 'move', id: drag.id, position: drag.position })
  },
  cancelDrag: () => set({ drag: null }),
  setHover: (hover) => set({ hover }),
  setNotice: (notice) => set({ notice }),
  setDetail: (detail) => set({ detail }),
  setPerf: (perf) => set({ perf }),
  setMeasuring: (measuring) => set({ measuring, perf: null }),
}))

/**
 * PROTOTYPE: adds 300 plants from the catalog in one undo step and turns on measuring, for the performance target in
 * docs/design.md. Does nothing when no plant is in stock (for example before the catalog has loaded).
 */
export function addStressTest(articles: CatalogArticle[]) {
  const plants = articles.filter((a) => a.geometry === 'point' && a.stockStatus === 'in-stock')
  if (plants.length === 0) return
  const { document, execute, setMeasuring } = useSceneStore.getState()
  execute({ type: 'batch', commands: stressElements(300, plants, document.elements.length).map((element) => ({ type: 'add', element })) })
  setMeasuring(true)
}
