import type { CatalogArticle, Light } from '../../api/catalog'
import type { SceneElement, SurfaceMaterial } from '../../api/scene'

export type LabelFact = { label: string; value: string }

const ROMAN = ['', 'I', 'II', 'III', 'IV', 'V', 'VI', 'VII', 'VIII']
const LIGHT: Record<Light, string> = { sun: 'Sol', 'part-shade': 'Halvskugga', shade: 'Skugga' }
const meters = new Intl.NumberFormat('sv-SE', { maximumFractionDigits: 1 })

/**
 * The facts on a plant label, in the order a customer reads them: hardiness zone, planting height, mature height and
 * width, light. Only what the article has; an article with none gives an empty list.
 */
export function labelFacts(article: CatalogArticle): LabelFact[] {
  const facts: LabelFact[] = []
  if (article.hardinessZone !== null) facts.push({ label: 'Växtzon', value: `I–${ROMAN[article.hardinessZone] ?? article.hardinessZone}` })
  if (article.height !== null) facts.push({ label: 'Höjd vid plantering', value: `${Math.round(article.height * 100)} cm` })
  if (article.matureHeight !== null) facts.push({ label: 'Fullvuxen höjd', value: `${meters.format(article.matureHeight)} m` })
  if (article.matureWidth !== null) facts.push({ label: 'Fullvuxen bredd', value: `${meters.format(article.matureWidth)} m` })
  if (article.light.length > 0) facts.push({ label: 'Läge', value: article.light.map((l) => LIGHT[l]).join('–') })
  return facts
}

const MATERIAL_NAMES: Record<SurfaceMaterial, string> = {
  grass: 'gräs',
  paving: 'plattor',
  gravel: 'grus',
  decking: 'trädäck',
  bed: 'rabatt',
}

/** The name to show for a selected element, also when it has no article (e.g. an existing lawn). */
export function selectionName(element: SceneElement, article: CatalogArticle | undefined): string {
  if (article) return article.name
  if (element.kind === 'surface') return `Befintlig yta (${MATERIAL_NAMES[element.material]})`
  return 'Befintligt element'
}
