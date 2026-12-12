# Quiet Static Toolkit

A reusable Unity 6.3 toolkit for narrative, horror, and exploration games. The package
provides focused components for player control, interactions, flags, objectives,
dialogue, cameras, audio, cutscenes, additive scene flow, and common UI.

## Installation

In Unity, open **Window > Package Management > Package Manager**, choose
**Install package from git URL**, and enter:

`https://github.com/quiet-static/library.git`

The minimum supported editor is Unity 6.3 (6000.3). The package installs its
Input System, URP, UGUI, and built-in module dependencies through Package Manager.
Enable the Input System under **Edit > Project Settings > Player > Active Input
Handling** when using the toolkit's input components or executable sample.
For projects using the TextMesh Pro UI prefabs, choose
**Window > TextMeshPro > Import TMP Essential Resources** once per project.

## Workspace development

The canonical package source in the Quiet Static workspace is
`libraries/library`. Do not copy the package into a project's `Assets`
directory; Unity would compile a second set of assemblies and asset GUIDs.

Workspace projects consume this checkout through a local Package Manager dependency.
Keep each project's `Packages/manifest.json` and `packages-lock.json` entries together.
For a standalone release, replace the local path with an immutable Git revision.

## Recommended project structure

The toolkit is designed around persistent system scenes and replaceable content scenes:

```text
Bootstrapper
└── SceneBootstrapper (profile)

System (loaded once, persistent)
├── SystemManagers
│   ├── SettingsManager
│   └── PauseManager
├── GameplayManagers
│   ├── GameStateManager
│   ├── FlagManager
│   ├── DialogueManager
│   └── CutsceneManager
├── SceneFlowManager
└── SceneModeManager

UI (persistent)
├── UIControllers
├── dialogue_ui
├── interaction_ui
└── hud

Player (persistent when appropriate)
└── Player

Content scene (replaceable)
├── SceneModeDefinition
├── Environment
├── Interactables
├── SpawnPoints
└── SceneTransitionTriggers
```

Managers own shared runtime state. Scene objects should communicate through handlers,
events, or small service-facing components rather than directly finding managers.
Inspector-facing IDs should come from the provided databases.

## Getting started

1. Choose **Quiet Static > Setup > Import and Open Executable Example** to
   import the complete Bootstrap -> persistent Systems/UI -> Content sample, configure
   its three Build Settings scenes, and open its bootstrap scene.
2. Import **Composition References (Non-Runnable)** from this package's Samples tab
   only when you want diagram-like narrative, horror, and prefab composition examples.
3. Add the manager prefabs from `Runtime/Managers/Prefabs` to a persistent System scene.
4. Assign flag and game-state databases before wiring scene behavior.
5. Add a player prefab and matching camera rig.
6. Load content scenes additively through the Scene Flow components.
7. Use the neutral TextMeshPro title, pause, and settings prefabs under
   `Runtime/UI/Prefabs`, then create prefab variants for game-specific presentation.
8. Open **Quiet Static > Authoring > Workspace** to browse project content. Use **Scene
   Content** to narrow interactions and dialogue to a loaded scene or GameObject subtree,
   and use **Clutter** to author optional flavor-text inspections.

The [runtime module index](Runtime/README.md) links to setup and integration notes.
See [architecture and development](docs/Guides/ArchitectureAndDevelopment.md)
for state ownership, assembly boundaries, migration, and test commands.

Open the [offline Quiet Static Library reference](docs/index.html) in your browser.
The Code tab searches public APIs, Assets catalogs bundled Unity assets and samples,
and Guides contains the rendered setup and authoring documentation. Build instructions
are in the [guide index](docs/Guides/README.md).

For step-by-step scene recipes, see
[`docs/Guides/Runtime/CommonComponentRecipes.md`](docs/Guides/Runtime/CommonComponentRecipes.md). It covers
basic and flag-gated interactions, hold and autonomous progress, dialogue, staged behavior,
object states, reusable prefabs, and troubleshooting.
