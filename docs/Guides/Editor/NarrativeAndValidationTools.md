# Narrative and Validation Tools

These editor-only tools inspect the existing Quiet Static runtime data. They do not
introduce new runtime managers, rewrite flag IDs, reorder dialogue nodes, or modify
content during validation.

## Narrative validation

Open **Quiet Static > Validation > Validate Project**, then select **Problems**.

The scan checks:

- empty and duplicate flag identifiers;
- missing flag references in serialized assets, prefabs, and currently open scenes;
- empty dialogue text and choices;
- invalid dialogue start/transition indexes and unreachable nodes;
- empty objective text and requirements with no flags;
- cutscene steps with only one side of a camera/pose pair assigned;
- missing or duplicate active command-channel receivers;
- unreadable or duplicate persistent readable overlays;
- invalid, ambiguous, or duplicate transition-fade paths;
- direct references to toolkit managers in another loaded scene;
- stale Authoring/Generated narrative synchronization, package-reference integrity,
  machine-local package paths, and development-only build scenes.

Select an issue to ping its asset or scene component. Closed scenes are not opened
automatically, so component validation covers currently loaded scenes only. Flag
reference detection is based on serialized property names containing `flag`; dynamic
code-generated IDs cannot be discovered.

## Content Workspace

Open **Quiet Static > Authoring > Workspace**. The navigation groups views by task.

| Menu | Views |
| --- | --- |
| Scene | Scene Content and Scene Flow |
| Story | Dialogue, Dialogue Resolvers, Readables, Cinematics, and Story Sequences |
| Game Logic | Flags, Objectives, and Game States |
| Problems | Project and loaded-scene validation results |

Scene Content and Dialogue Resolvers work on components in loaded scenes. The Workspace
remembers each view's search. In asset views, **Create Asset** adds a supported asset
type. The selected asset's **Actions** menu locates, finds references to, duplicates,
or deletes it.

Flags, objective definitions, game-state entries, and cinematic definitions expose a
**Safe ID Rename** foldout. Rename scans serialized assets, prefabs, and scenes, then shows
an impact preview before applying an Undo-supported source and consumer update. Stale
previews cannot be applied. The **Problems** tab combines narrative, synchronization,
open-scene, package-reference, package-path, and build-configuration rules and links
results back to their owning Unity objects. Batch/release validation additionally loads
and evaluates every enabled build scene rather than only the scenes currently open.

The Flags tab searches IDs and descriptions, scans exact serialized flag usage inline,
and exports the selected catalog. Deletion never silently rewrites string references.

Fields marked with `[FlagId]` use a searchable selector in the Inspector. The selector
stores the exact string ID, supports clearing, retains legacy/missing values until the
author explicitly changes them, and displays descriptions or missing-ID warnings.
The flag selector merges all imported flag databases and shows each catalog name and
value kind. IDs must be globally unique. Assign every runtime catalog explicitly to
the persistent FlagManager; editor discovery does not add runtime catalogs automatically.
See the [typed flags guide](../../../Runtime/Flags/README.md) for values and comparisons.

## Scene Content

Open **Scene > Scene Content** when the editing question begins with “what belongs to
this scene or this object?” Choose a loaded scene, then optionally assign a GameObject
scope or click **Use Selection**. A scope includes the selected object and every child,
which makes it useful for a room, NPC, prop group, or encounter root. You can also
right-click the root in the Hierarchy and choose **Quiet Static > Inspect Scene Content**.

The tab exposes three focused groups: flavor interactions, `DialogueEventPlayer`
references, and other `Interactable` targets. Flavor prompts and text can be edited
inline. Dialogue rows expose their tree, speaker, and focus reference and can open the
tree in the Dialogue Workspace. Other targets expose their player-facing prompt. The
shared Workspace search filters by object name and hierarchy path after the scene and
GameObject scope are applied.

This is a scene-object view rather than an asset ownership database. It only scans
loaded scenes, does not infer runtime-created references, and does not claim that an
asset referenced by a scene is exclusive to that scene.

## Cutscene Explorer and Cinematic Launch Routes

In **Workspace > Scene Tools > Cutscene Explorer**, choose all loaded scenes, a
scene, or the Hierarchy selection. Search by scene, object, step, shot, character,
Animator state, or trigger. Select a sequence to reorder and edit its steps, check
missing references, and play the sequence or a single step in Play Mode. Use
**Dialogue Cues** to edit the camera and character actions attached to named
dialogue nodes.

Open **Cinematic Launch Routes** from Scene Tools or the Cutscene Explorer. Choose
a loaded **Cinematic Scene Player** and a definition. Each beat shows the scene
bindings it uses, including missing or duplicate IDs. Choose **Edit Steps** beside
a bound sequence to open it in the explorer. Use **Edit Scene Bindings** to edit
the existing player. If you use scene launchers, open the destination scene to
verify the location, channel, and cinematic ID together.

## NPC Animation & Behaviors

Open **Workspace > Scene Tools > NPC Animation & Behaviors**. Choose all loaded
scenes, one scene, or a Hierarchy subtree. In Prefab Mode, the view scopes to the
prefab being edited. Expand an NPC to inspect its Animator, startup and movement
behaviors, dialogue settings, and dialogue reactions that reference it. A reaction
can live on a separate trigger volume, as Sam's does in House.

Select the NPCs and choose one field in **Batch Edit**. Use **Preview Changes** to
show current and proposed values and see which targets are compatible. **Apply
Compatible Changes** applies the valid edits together with Undo. Animator names
are checked against each target's controller. Startup modes are matched by name
on each NPC. Locomotion settings skip motors with existing animation callbacks
to the same Animator. Expand the component on a row for individual edits.

## Prop Management

Open **Quiet Static > Authoring > Props > Prop Management**. It is also available from the
Workspace's **Scene Tools** menu.

1. In **Assets**, choose a **Search Folder** or enter a **Folder Path** under
   `Assets` or `Packages`. The default is the Quiet Static Asset Library when
   installed and `Assets` otherwise. Open folder rows to browse the library, and
   use **Up** or **Root** to go back. Search finds prefabs and models by name or
   path in the current folder and its subfolders. Choose **Place** to start
   placing an asset or **Queue** to add it to **Build Prefab**.
2. In **Build Prefab**, drop Hierarchy props or Project prefabs and models into the
   queue. You can also select objects and choose **Queue Selection**. **Create
   Assembly** groups scene props at their existing world poses and lays out assets
   as linked instances. Arrange the children with Unity's transform tools. Choose
   **Save as Prefab** to write a new asset under `Assets` and keep the staging group
   available for editing.
3. In **Batch Interactions**, add the assembly root for a group inspection or add
   individual props from the scene or an editable project prefab. Choose **Inspect
   (Flavor Text)** or **Pick Up**, edit the rows, and **Preview Setup** before applying.
   Flavor text uses the selected Interaction UI Channel when a prop needs one.
   **Fill Blank Fields** applies shared text to rows with empty fields. Existing
   gameplay targets and conflicting hierarchies appear as skipped. Scene changes
   share one Undo action. Project prefab edits save to the asset and affect its
   instances. Use a project-owned prefab or variant for package and model sources.
4. In **Place and Snap**, choose the prefab, set **Prefab Scale**, and enter
   **Rotation** angles in degrees for X, Y, and Z. Choose **Start Placement**,
   then click a surface in the Scene view to place one copy. **Align to Surface**
   starts checked so the preview follows the surface angle. Assign **Mesh
   Surface** to use rendered geometry such as a mattress when its collider
   differs from the visible surface.
   **Snap Hierarchy Selection** seats existing objects using the same
   placement rules. **Resize Selection** preserves the base height as objects
   grow or shrink.

The first placement of an imported model, a regular project prefab, or a package
prefab creates a game-owned prefab variant under `Assets/Generated/Props`. Later
placements of the same source reuse that variant. Project prefab variants can be
placed directly. Package variants inherit their meshes, materials, and textures
from the package asset. Variants of models imported under `Assets` get editable
material and texture copies beside the variant.
Undo removes the scene instance and keeps the variant available for reuse.

### Prop Placement Mode

Enable **Quiet Static > Authoring > Props > Prop Placement Mode**, or start from an asset
in **Prop Management > Assets**. Select a prefab or model and hover over a
surface. Each click places a linked instance and leaves the preview ready for the
next placement. Undo removes one placement at a time. Drag the panel's title bar
to move it within the Scene view.

- Set **Rotation** in X, Y, and Z degrees, or choose an axis and press **Q** or
  **E** for a 90° turn. Hold **Shift** for 15° turns. The default axis is **Y**.
  The turn axes stay fixed to the placement frame as you rotate the prop. **Y**
  turns around the frame's up axis and **Z** turns around its forward axis.
- Press right bracket `]` to grow the preview and left bracket `[` to shrink it
  in 1.1× steps. The **Larger** and **Smaller** buttons do the same. Enter an
  exact multiplier in **Scale ×**.
- Press **K** to lock or unlock the surface under the cursor. **Align to Surface**
  starts checked and aligns the placement frame to the surface. Clear it to use
  an upright placement frame.
- Press **Esc** to exit or toggle the mode off from the menu.

### Prop Selection Mode

Enable **Quiet Static > Authoring > Props > Prop Selection Mode** and hover over props to
outline the current target. Press **Page Down** or **Page Up** to cycle through
objects under the cursor, then click to select the outlined target. Press right
bracket `]` to grow the selection and left bracket `[` to shrink it in 1.1× steps
with Undo. Drag the panel's title bar to move it. Press **Esc** to exit.

## Shader & Materials

Open **Quiet Static > Utilities > Shader & Materials**. Choose **Active Scene** to
find materials used by the active scene, or **Entire Project** to browse project
materials. Search by material name or asset path, or filter by shader. Select
materials individually or use **Select Filtered** to select all matches. You can
keep your selection while switching shader filters to build a mixed-shader batch.

- Choose a replacement shader and apply it to the selected editable materials.
  The replacement shares one Undo step. Material edits apply wherever the assets
  are used, including outside the active scene.
- Use the material inspector to edit properties such as colors, textures, and
  shader settings. Unity can edit the properties of selected materials together
  when they share a shader. For a mixed-shader selection, you can set compatible
  numeric properties such as Color Depth across the selected materials. Editable
  materials are standalone project assets.
- To unpack embedded textures from supported sources, select their materials,
  choose an output folder under `Assets`, and use **Unpack Textures**. The
  unpacked textures are standalone assets in the chosen folder.
- To make embedded model materials editable, select their rows or select the
  imported model assets in the Project window. Use **Extract Embedded Materials…**
  to queue those models and review the extraction in the existing extractor.

## Clutter Interactables

Choose **Scene Tools > Clutter Interactables** in the Workspace to open the clutter authoring tool. It
indexes `FlavorTextInteraction` components separately from story and gameplay
interactables. Select scene objects and choose **Set Up Selected Objects as Clutter
Interactables** to add or repair the standard interaction, highlight, trigger-collider,
layer, UI-channel, and flavor-text setup.

Use clutter interactions for optional one-message observations. They intentionally do
not own dialogue nodes, flags, objectives, or story state. Existing non-flavor targets
are detection results only unless the author explicitly chooses **Convert**.

## Dialogue catalog

Open **Story > Dialogue** in the Content Workspace or the **Browse** tab in the Dialogue
Workspace.

The browser provides a read-only, project-wide view of every `DialogueTree`. Search
matches asset names, dialogue text, speaker names, choice text, and flags. Separate
speaker and flag fields narrow results, while **Issues only** shows assets and nodes
that need attention.

Each node reports empty dialogue or choice text, missing speakers, broken transition
indexes, unreachable nodes, null entries, and unknown flags. Missing speakers are
warnings because narrator-only nodes can be intentional. The references section uses
Unity's Asset Database dependency information to list definite references from scenes,
prefabs, and ScriptableObjects without opening closed scenes.

Edit node **Presentation Tags** in the Dialogue catalog or Graph tab. The tags are
stored on the node and travel with it through Dialogue JSON import and export.

## Objective catalog

Open **Game Logic > Objectives** in the Content Workspace, or select an `ObjectiveDatabase`
asset and click **Open in Content Workspace** in its Inspector.

The explorer searches objective asset names, stable IDs, titles, and descriptions. Each
database row edits its referenced `ObjectiveDefinition` asset directly, including its
flag-based completion requirement. Summary and inline messages identify missing definitions,
empty or duplicate IDs, and objectives without player-facing text.

Use **Create Asset** to create databases or definition assets. Database membership remains
an ordinary serialized list in the Inspector. **Actions > Find Asset References** scans direct serialized
dependencies and displays matching assets inline; runtime-created references cannot be
detected.

Use **Export JSON** to migrate the selected database, its ordered definitions, and both
activation and completion requirements to the narrative authorer. Original Unity asset
paths are recorded so importing the edited JSON updates the same assets and preserves GUIDs.

## Narrative authoring migration

Export selected flags, objectives, readables, and dialogue trees using the matching
**Assets > Quiet Static > Export JSON** commands. The Dialogue Workspace exposes **JSON > Export JSON for In-place Migration…**. The contextual
Flags and Objectives tab actions also expose **Export JSON**. Dialogue export preserves both its linear fallback and
conditional choices; missing legacy node IDs receive deterministic authoring IDs without
changing the source asset.

Choose **Narrative JSON > Export Project Snapshot…** in the Content Workspace
to gather the project's narrative assets into one folder. Existing JSON is preserved by
default to protect authorer-side edits. The public bulk API and command-line entry point can
explicitly overwrite existing files when refreshing from Unity is intentional.

Migration metadata may target only canonical `.asset` paths below `Assets`. Import preflight
rejects traversal, wrong existing asset types, duplicate targets, and cross-document target
collisions before changing assets. JSON without metadata continues to import below the
normal generated folders. Batch import is available through **Narrative JSON > Preview Batch Import…** in the Content
Workspace. The command opens a read-only preview grouped by
source document. Review every asset that will be created, updated in place, regenerated, or
deleted, then explicitly confirm the import. Regenerated and deleted objective definitions
are highlighted because their GUIDs can change. Confirmation runs preflight again; if a
source or affected Unity asset changed while the window was open, the preview refreshes and
must be reviewed again.

## Interactable Explorer

Choose **Scene Tools > Interaction Explorer** in the Content Workspace.

The explorer indexes one-shot, hold, and autonomous-progress interaction targets without
creating a runtime database or duplicating scene state. Choose loaded scenes, project
prefabs, or both; search by object, hierarchy, prompt, requirement flags, completion flags,
or conditional message text. Results show their location and any completion flags.
Edit the prompt, progress label, and flag requirements inline. Use **Add Success Message**
or **Add Failure Message** for constant channel-backed text, or the conditional buttons
for ordered flag-driven messages. Choose an existing **Interaction UI Channel** with a
receiver configured in the UI scene. Conditional rules use the first matching non-empty
message, then the fallback. Removing a message callback preserves the other callbacks.

**Issues only** finds targets without a collider or without the project's usual
`InteractionHighlighter`. Select a result to ping the real scene or prefab object, which
remains the source of truth.

## Dialogue Workspace

Open **Story > Dialogue** in the Content Workspace, or select a
`DialogueTree` and use **Assets > Quiet Static > Open Graph > Dialogue**.

Use **Add Node**, the node picker, **Set as Entry Node**, and **Save Tree** in the catalog
for inline authoring. Choose **Open Graph** for visual layout, edge editing, duplication,
delete-impact previews, and export. In either editor you can edit the speaker, line,
presentation tags, and flags, and add or remove choices with named destinations.
Choose **End Dialogue** to finish the conversation, and use **Next Node / Fallback**
for the path taken when no choice is available. In the graph you can also connect outputs
to a node's **In** port. **Path Preview** accepts simulated flags and typed values and
shows which choices are available without modifying runtime state. Generated JSON trees
support node browsing and path preview. Use **Editable Copy** to author a separate native tree.

The graph and Browse tab share validation for missing or duplicate IDs, unreachable
nodes, invalid targets, malformed choice conditions, and unknown IDs in flag effects
and conditions. Flag ID checks use the project's `FlagDatabase` assets when any are available.

The **JSON** menu works from Unity with files on disk. **Import Dialogue JSON…**
opens a version-one file from any folder and selects the resulting `DialogueTree`.
The default destination is `Assets/Generated/Dialogue/<treeId>.asset`. Imports with
an explicit `unityAssetPath` update that destination in place. Use **Reimport Source**
to update the selected generated tree from its recorded source path while retaining
its asset GUID. If the source is missing, locate it before reimporting. If the source
names a different Unity asset, update its `unityAssetPath` before reimporting.

Use **Export Portable JSON…** for exchange with another project or tool. Use **Export JSON
for In-place Migration…** to include the saved Unity asset path. The exported JSON
preserves ordered nodes and choices, speakers, lines, presentation tags, flags,
Boolean requirements, typed comparisons, and linear fallback. Project-specific
scene cues, UnityEvents, and visual layout stay in their owning assets. The Unity
workspace creates and edits native `DialogueTree` assets without an external application.

The **Browse** tab searches all dialogue assets by text, speaker, and flags. It can
filter to assets with validation issues and shows their reference counts.

## Scene setup validation

Open **Quiet Static > Validation > Validate Project**, then select **Problems**.

The scan checks missing scripts, duplicate Quiet Static manager types, AudioListener
count, EventSystem presence, game-state database duplicates and references, required
command receivers, readable/fade capability, cross-scene manager references, package
serialization and paths, and enabled build-scene GUIDs that no longer resolve.
An absent EventSystem is informational because persistent UI may be loaded additively.

Fields marked with `[GameStateId]` use the same searchable, string-preserving
Inspector workflow as flag IDs. Unlike flag catalogs, the game-state selector uses the first database by deterministic
asset GUID when more than one exists; projects should keep one authoritative
`GameStateDatabase`.

## Existing Play Mode debugging

The toolkit does not add another story-state source of truth. The consuming project
can use its existing Debug Dashboard to inspect and mutate `FlagManager` state and
view the chronological narrative trace.

## Build separation

These tools are in `QuietStatic.Core.Editor`, restricted to the Editor platform.
Runtime components can use `FlagIdAttribute` on serialized fields. Its property drawer
and the flag database asset postprocessor live in the editor assembly.
