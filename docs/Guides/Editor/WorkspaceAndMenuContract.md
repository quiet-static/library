# Editor commands and Workspace

## Quiet Static menu

The main Unity menu has these entries. Context commands in the Project and Hierarchy
windows retain their own **Quiet Static** submenus.

| Unity menu path | Use and result |
| --- | --- |
| Quiet Static > Authoring > Workspace | Browse catalogs, author Dialogue and Scene Flow graphs, work with loaded scene content, and open the scene analysis and narrative JSON tools. The **Story > Dialogue** view can create a tree directly in Unity. |
| Quiet Static > Authoring > Cinematic Trees | Create a tree or select one in the Project window. Edit or reorder beats, preview timing, validate IDs, and transfer JSON from the editor toolbar. |
| Quiet Static > Authoring > Props > Prop Management | Select a loaded scene or configure an Assets or Packages folder to find, place, and manage prefab instances. |
| Quiet Static > Authoring > Props > Prop Placement Mode | Open an editable scene, pick a prefab or model, then place it in the Scene view. The command shows its current checked state. |
| Quiet Static > Authoring > Props > Prop Selection Mode | Toggle picking for supported prop roots in the Scene view. This mode can be closed before entering Play Mode. |
| Quiet Static > Setup > Project Setup | Create or configure scene-flow assets and use project setup generators. Assign the bootstrap profile and bind scenes before testing the result. |
| Quiet Static > Setup > Import and Open Executable Example | Import the package's executable sample, configure its required build scenes, and open the sample bootstrap. Unity asks about unsaved scenes before proceeding. |
| Quiet Static > Validation > Validate Project | Open the Workspace Problems view and use **Refresh** to rescan. Issues link to affected assets or scene objects where available. |
| Quiet Static > Debugging > Create Debug Dashboard | Add the dashboard under the selected Hierarchy object or at the scene root. Enter Play Mode to inspect the running game. |
| Quiet Static > Utilities > Import Dialogue JSON... | Choose a supported versioned JSON file. Unity uses its declared asset path or the default generated dialogue folder. Invalid connections and conflicting ownership are reported before changes are applied. |
| Quiet Static > Utilities > Shader & Materials | Select an active scene or material scope. Review matching shaders and properties before applying edits. |
| Quiet Static > Utilities > Materials > Bulk Material Creator | Select textures and configure a shader, texture property, and suffix. The wizard creates material assets beside the selected textures. |
| Quiet Static > Utilities > Materials > Batch Extract Materials | Select model assets containing embedded materials, then choose how to extract them into editable material files and bind them back to the models. |

In the Project window, right-click an asset and use **Quiet Static > Import JSON**,
**Export JSON**, or **Open Graph**. Selection validation enables commands for supported
assets. In the Hierarchy, use **Quiet Static > Choose Setup…** for guided recipes,
**Attach Setup** for direct application, or **Inspect Scene Content** to scope the
Workspace to a selected object and its children. [Detailed tool workflows](NarrativeAndValidationTools.md)

## Content tab extension

Workspace tabs implement `IContentWorkspaceTab` in an Editor assembly and carry
`[ContentWorkspaceTab]`. The stable `Id` persists selection and filters, `DisplayName`
labels the tab, and `Order` establishes deterministic placement. Implementations must
have a public parameterless constructor and deterministic, case-insensitive search.
Use `SerializedObject`, Undo, dirty tracking, and explicit saves for mutations. Reuse
validation and reference services, preview destructive operations, and release Editor
resources in `OnDeselected()`.

Duplicate or blank tab IDs fail discovery. Discovered tabs outside the built-in
**Scene**, **Story**, **Game Logic**, and **Problems** navigation appear under **More**.

## Graph ownership

Dialogue and Scene Flow graph positions are stored in
`ProjectSettings/QuietStaticGraphLayouts.asset`, keyed by asset GUID and stable node ID.
Graph mutations resolve through stable IDs and rewrite index-backed links together.
The graph layout has no effect on playback.

Imported source-managed dialogue assets are read-only in the graph. Edit their JSON
and reimport, or use **Editable Copy** for a new editable tree with the same dialogue
content and independent ownership.
