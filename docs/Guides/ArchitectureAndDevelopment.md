# Architecture and development

Quiet Static is a Unity 6.3 package. Install it through Package Manager, then use
**Quiet Static > Setup > Import and Open Executable Example** to see a complete
bootstrap, retained systems scene, and a content interaction that completes an
objective. [Package installation and dependencies](../../README.md)

## Code, state, and communication

| Area | Owner and normal entry points | Lifetime |
| --- | --- | --- |
| Scene flow and spawning | `SceneBootstrapper` starts a scene profile. `SceneFlowManager` handles transition requests and completion. `SpawnManager` places targets at authored spawn points. | Retained systems coordinate additively loaded content scenes. |
| State, input, time, and pause | `GameStateManager` owns the current mode. `InputModeManager` maps modes and temporary blocks to input groups. `GameClockManager` owns game minutes. `PauseManager` coordinates pause presentation. | The systems scene owns shared instances. UI releases its input, time, or cursor claims during teardown. |
| Flags, objectives, and narrative | `FlagManager` owns typed flags. `ObjectiveManager` evaluates configured requirements against the current source. `StorySequenceRunner` owns its own stage and progression. | Definition assets configure initial values and rules. Session state lives in managers or runners. |
| Dialogue | `DialogueTree` and resolver assets define content. `DialogueRunner` advances a session. `DialogueUIManager` presents the active session and relays choices. | Each run has an identity. Presentation and camera recovery follow that run. |
| Cinematics and cameras | `CutsceneManager` and `CutsceneSequenceRunner` start and advance sequences. `ScreenFader` handles fades. `CameraManager` and camera controllers own focus and framing. | The sequence releases presentation control when it finishes or is interrupted. |
| Characters, interaction, and gameplay | Player and NPC components own local movement and behavior. `Interactor` selects and activates targets and owns its held object. `IInteractionTarget` is the entry point for custom targets. | Scene components own per-object state and clean up their subscriptions on disable. |
| Saving | `SaveManager` coordinates restores through scene flow and registered save participants. Slot storage owns disk I/O. | A load has one result and releases its temporary state on failure or completion. |
| Settings, audio, and UI | `SettingsManager` owns persisted settings. Audio managers own playback and mixer routing. Menu views and HUD components bind to their current state sources. | Managers are retained and views can be loaded and unloaded independently. |

Use a direct method for an explicit operation on a known object, an instance event
for state observers, and a ScriptableObject command channel when a scene object
needs to reach a receiver in a retained scene. Keep project-specific flags,
presentation, scene composition, and gameplay policy in the consuming project.
Use the [runtime module index](../../Runtime/README.md) for APIs and setup recipes.

## Repository layout

- `Runtime/` contains reusable systems, assets, and shared manager prefabs.
  Each manager source file lives alongside its system. `Runtime/Managers/Prefabs`
  contains example compositions that combine managers from several systems.
- `Editor/` contains custom inspectors, graphs, setup, import/export, and validation
  under the `QuietStatic.Core.Editor` assembly, which targets the Unity Editor.
  Add a tool there and reuse the workspace or the existing menu categories.
- `Tests/EditMode` covers data, authoring, and architecture. `Tests/PlayMode` uses
  live components and scene transitions.
- `Samples~/` contains the runnable example and separate composition references.
- `docs/` contains Markdown sources and the offline HTML reference.

`QuietStatic.Core.Runtime` is shared by player and Editor builds. The Editor and test
assemblies consume runtime code. The runtime has no dependency on the Editor assembly,
Stolen, or the standalone narrative authorer. Unity resolves package dependencies
from `package.json`.

## Validation and tests

Install Unity Test Framework in the host project and add `com.quietstatic.core` to
the project's `Packages/manifest.json` `testables` array. In **Window > General > Test
Runner**, run **EditMode** and **PlayMode**. Use a graphics-capable Editor for Play
Mode coverage that exercises text, cameras, or rendering. The equivalent batch
commands take the path to the Unity 6.3 executable and an initialized host project.

```powershell
& $unity -batchmode -projectPath $project -runTests -testPlatform EditMode -testResults edit.xml -logFile edit.log
& $unity -batchmode -projectPath $project -runTests -testPlatform PlayMode -testResults play.xml -logFile play.log
& $unity -batchmode -projectPath $project -executeMethod QuietStatic.Toolkit.Editor.Validation.ArchitectureValidationBatch.Run -logFile validation.log
```

To validate a release, use `ArchitectureValidationBatch.RunRelease`. The batch
checks write `Logs/ArchitectureValidationSummary.json` and exit with a failure code
when there are errors. In a clean host project, import the executable sample, play
its Bootstrap scene, interact with the objective target, then build the configured
scenes to an empty output folder. The [Editor tool guide](Editor/WorkspaceAndMenuContract.md)
describes project validation and sample setup.

## Migrating an existing project

- Editor commands moved from **Tools > Quiet Static** to the top-level **Quiet Static**
  menu. Update `EditorApplication.ExecuteMenuItem` callers to the
  [current paths](Editor/WorkspaceAndMenuContract.md). Project and Hierarchy context
  commands still use the **Quiet Static** submenu.
- Manager and Editor script source paths changed. MonoScript GUIDs, public type names,
  and assembly names were preserved for these moves. Update hardcoded paths in
  scripts or docs that point to the old source locations.
- Projects that keep two copies of narrative JSON now opt in to mirror validation.
  Commit `ProjectSettings/QuietStaticNarrativeSources.json` with distinct folder paths
  relative to the project root. Stolen's configuration is shown below. The generated
  folder must contain `quiet-static.narrative-manifest.json`. Unity-native authoring and
  single-file import require no configuration.

```json
{
  "authoringFolder": "Authoring/Narrative",
  "generatedFolder": "Assets/Generated/NarrativeSources"
}
```
