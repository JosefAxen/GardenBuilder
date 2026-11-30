import { useEffect } from 'react'
import type { SceneDocument } from '../../api/scene'
import { useCatalogStore } from '../catalogStore'
import { PlantLabel } from '../label/PlantLabel'
import { SceneCanvas } from '../SceneCanvas'
import { useSceneStore } from '../sceneStore'
import '../editor.css'
import '../label/label.css'

/**
 * A frozen design in 3D for staff: the camera moves and parts can be selected to read their label, but nothing
 * changes. It borrows the editor's store, which is safe because admin never mounts the editor's save hook.
 */
export function SceneViewer({ document }: { document: SceneDocument }) {
  useEffect(() => {
    void useCatalogStore.getState().load()
  }, [])

  useEffect(() => {
    // Put back what was there when leaving: otherwise a customer's frozen garden would still be in the store, and an
    // editor opened later in the same tab could show it, or even save it as a new design.
    const before = useSceneStore.getState().document
    useSceneStore.setState({ readOnly: false })
    useSceneStore.getState().load(document)
    useSceneStore.setState({ readOnly: true, tool: { mode: 'select' } })
    return () => {
      useSceneStore.setState({ readOnly: false })
      useSceneStore.getState().load(before)
    }
  }, [document])

  return (
    <div className="scene-viewer editor-window">
      <SceneCanvas />
      <PlantLabel />
    </div>
  )
}
