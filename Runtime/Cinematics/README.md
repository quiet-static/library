# Cinematics

See [`CinematicsAndReadablesSetup.md`](../../docs/Guides/Runtime/CinematicsAndReadablesSetup.md)
for complete component setup and generated example-prefab instructions.

`CutsceneSequenceRunner` provides an ordered, scene-authored cutscene made from camera,
dialogue/wait-source, timing, and UnityEvent beats. Existing Lab Partners-style step arrays
remain supported. At runtime, `Play`, `Stop`, and `PlayStep` support normal playback and
isolated beat previews; `Steps` and `CurrentStepIndex` expose read-only debug state.
The runner also implements `ICinematicWaitSource`, so a definition-based
`CinematicScenePlayer` can select and await a complete scene-authored runner as one
activity. Keep the runner's **Play On Start** disabled when the scene player owns startup.

Use **Scene Tools > Cutscene Explorer** in **Quiet Static > Authoring > Workspace** to create a starter runner, browse all
cutscenes in loaded scenes, inspect their steps, select their objects, and preview a whole
sequence or individual step in Play Mode. Scene references remain on the runner so camera
poses, dialogue runners, and character controllers are explicit and safe to serialize.

The Cutscenes editor also adds, duplicates, reorders, deletes, and edits steps with Undo.
Each step can assign a **Character Controller** and actions for character placement, visibility,
facing, and animation. Actions run after start callbacks and before the camera shot. Animation
playback does not delay progression; use the step timing or a wait source for its duration.
**Find Character** searches the assigned controller's IDs. **Find Animation / Trigger in Project**
searches Animator states (including nested states and override clips), trigger parameters, and
project animation clips, including clips embedded in imported models. Clips outside the selected
character's Animator are listed as unavailable; add them to that Animator Controller before use.
Selecting a state stores its full path and layer, without changing the character's controller.
**Find Shot in Scenes / Project Prefabs** searches named shots. Scene shots can be assigned from
the same scene. Prefab shots copy their current framing and lens into the assigned scene director
with an independent marker and ID; prefab focus targets are baked into the copied framing.
Use **Edit Camera Shots** to reframe a shot or create another one.

Use **Scene Tools > Camera Shot Editor** in the Workspace to open the **Camera Shots** editor (also available
through **Open Shot Editor** on a camera director). Choose a cinematic camera from the loaded
scenes, then create a named shot from the perspective Scene View or the current camera.
New markers go in a shared **Shots** group beside the camera, so they do not move with it.
Select an existing shot to edit its name, world position, focus target, framing offset, and
field of view. **Preview on Cinematic Camera** applies the shot; **Save Scene** persists it.
Creation, capture, field edits, and preview support Undo.

**Duplicate** creates an independent marker and unique Shot ID while preserving the original
focus and lens. **Capture Scene View** and **Capture Camera** replace a selected shot's framing
and clear its focus target to match the captured view exactly. Existing Shot IDs stay unchanged,
so renaming or reframing a shot preserves cutscene references. Capturing a shared marker creates
an independent marker rather than changing another shot. Authoring is disabled in Play Mode;
existing shots can still be previewed.

For director-owned camera shots, give every shot a stable **Shot ID** and a friendly
**Shot Name**. Sequence steps and dialogue-node cues show **Camera Shot** as a dropdown
after their **Camera Director** is assigned, and store the stable ID rather than the
shot's list index. Use the adjacent **Move** button, or the director's **Editor Shot
Preview** section, to move the cutscene camera to that shot in Edit Mode; the transform
and optional field-of-view change are undoable. For arbitrary UnityEvents, configure a
`CutsceneCameraShotTrigger` and invoke its parameterless `Run()` method. Dialogue cues
and sequence steps reference shots exclusively through explicit stable Shot IDs.

For scene-to-cutscene launches, add `CutsceneTransitionPlayer` to the persistent Systems
scene. Configure a destination scene and runner GameObject name, then call
`PlayConfigured()`, or call `TransitionAndPlay(sceneName, cutsceneName)` from code. The
coordinator uses `SceneFlowManager`, waits until the destination is active and cleanup has
finished, and only then starts the matching runner in that scene.

The cinematic components coordinate screen fades, camera poses, character steps, and
ordered UnityEvent sequences without embedding game-specific story logic.

```text
Cutscene
├── CutsceneSequenceRunner
├── CinematicCutsceneCameraDirector
├── CutsceneCharacterController (optional)
├── ScreenFader
└── FadeToClearOnStart
```

Keep progression, scene loading, and objectives in handlers invoked by sequence events.
Use `EndCutsceneWhenDialogueEnds` when dialogue determines sequence completion.

`CutsceneCameraIdle` provides independently configurable position and rotation
noise, runtime enable/disable, and base-pose refresh after a shot change.

`ScreenFader` owns the reusable overlay mechanics. Assign its `CanvasGroup`,
choose its default black/clear durations, and set the startup state. Add
`FadeToClearOnStart` to destination scenes that should reveal themselves after
an additive transition. It can use an explicitly assigned fader or discover
the active persistent fader after waiting one frame and an optional unscaled
delay.

When the fader lives in a separate UI scene, create a **Screen Fade Channel** asset and
assign it to both `SceneFlowManager`/`CutsceneSequenceRunner` and a
`ScreenFadeChannelHandler` beside the `ScreenFader`. Fade requests carry completion state,
so callers still wait until the screen is fully black or clear before continuing. Direct
fader references remain supported as a fallback. `FadeRequested` is observational:
observers cannot complete a request, and a failing observer is logged without interrupting
the handler or other observers. Disabling the active handler cancels its request and leaves
the overlay fully clear and nonblocking.

Upgrade note for projects that serialized the earlier combined `ScreenFader.cs` types:
`ScreenFadeChannel` and `ScreenFadeChannelHandler` now have their own Unity script assets.
Unity cannot preserve the one former script GUID for all three separated types. Existing
`ScreenFader` components keep their original script reference; recreate any old fade-channel
asset and replace any old channel-handler component, then reassign the shared channel and
scene-local fader. The Stolen consumer composition has already been migrated.

For a project-specific activity, implement `ICinematicWaitSource` and assign
the component to a sequence step's **Wait Source** field. The sequence calls
`Play()` and waits for `IsRunning` to become false. This keeps custom dialogue,
animation, and presentation systems outside the toolkit assembly. Step waits
use unscaled time by default and can be switched to scaled time on the runner.

For presentation changes on individual dialogue lines, add
`DialogueNodeCinematicCue` beside the sequence. Assign the sequence's `DialogueRunner`,
or assign a scene-local `DialogueEventPlayer` to **Dialogue Player** when the persistent
manager owns traversal (the player takes precedence). Player cues observe only that
player's session, including its first node and later replays. Add one cue per stable
`DialogueTree.Node.id`. Consecutive cues selecting the current shot hold its composition.
Each cue can select a camera-director
shot by stable ID, run a `CutsceneCharacterStepTrigger`, and invoke extra scene-local
events. This keeps reusable dialogue assets free of scene camera and character references.

Use `QuietStatic.Toolkit.UI.CreditsScroller` for credits presentation.

## Definition-based cinematics

For new scenes, create a `CinematicDefinition` asset and add it to a project-level
`CinematicDatabase`. Each definition contains ordered beats, and each beat keeps camera,
character animation, activity/dialogue, and timing data in independent tracks.

Add one `CinematicScenePlayer` to the content scene. Its bindings map the stable IDs in the
asset to scene-specific shot markers, camera rigs, Animators, and playable activities. The
player is the convergence point: sequence events, typed beat-ID events, and optional
per-beat UnityEvents are all configured there. This keeps reusable content out of scene
objects while allowing local props, audio, lighting, and gameplay handlers to remain wired
with UnityEvents.

Use the **Cinematics** tab in **Quiet Static > Authoring > Workspace** to create and search
definitions, select assets, and preview stable ID changes. Play definitions through the
configured scene player. Existing
`CutsceneSequenceRunner` scenes remain supported and can be migrated incrementally.

### Several cinematics at one location

Give the location's `CinematicScenePlayer` a Location ID, a `CinematicDatabase`, and a
shared `CinematicLaunchChannel`. All definitions in that database can reuse the player's
scene bindings. To enter the scene through a specific cinematic, configure a persistent
`CinematicSceneLauncher` with the destination scene, matching Location ID, cinematic ID,
launch channel, and scene-flow channel, then call `LaunchConfigured()`. `Launch(string)`
allows a UnityEvent or code path to choose the cinematic dynamically.

The launcher records the selection before requesting the transition. On load, only the
player with the matching Location ID consumes it and resolves the cinematic by stable ID.
For normal scene entry with no request, the player can either play its default definition
or remain idle using `Play Default On Start`.
