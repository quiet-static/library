using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.ShortcutManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace QuietStatic.Toolkit.Editor.Interactions
{
    /// <summary>Previews and commits rigid clutter group placement in an open scene.</summary>
    internal static class ClutterSurfacePlacement
    {
        private const float MaximumRayDistance = 2000f;
        private const string PlaceUndoName = "Place Prop";
        private const string SnapUndoName = "Level and Snap Props";
        private const string ResizeUndoName = "Resize Props";
        private const string ShortcutIdPrefix = "Quiet Static/Clutter Placement/";
        private const string ShortcutDisplayPrefix = "Quiet Static/Prop Placement/";
        internal const float ResizeStep = 1.1f;
        private static readonly string[] RotationAxes = { "X", "Y", "Z" };
        private static readonly PlacementShortcutContext ModeShortcuts = new();
        private static PlacementSession session;

        internal static bool IsPlacing => session != null && !session.Repeat;
        internal static bool IsModeActive => session?.Repeat == true;
        internal static bool CanEnableMode => CanPlace(out _) && SceneManager.GetActiveScene().isLoaded;

        internal static void Begin(
            GameObject prefab, bool alignToSurface, float offset, Transform parent = null, GameObject meshSurface = null,
            float scale = 1f, Vector3 rotationOffset = default)
        {
            Cancel();
            if (!CanPlace(out string error) || !IsFinite(offset))
            {
                Debug.LogWarning(error ?? "Prop placement requires a finite surface offset.");
                return;
            }

            if (!IsPrefabAsset(prefab))
            {
                Debug.LogWarning("Choose a prefab asset root to place a prop.");
                return;
            }

            Scene scene = parent != null ? parent.gameObject.scene : SceneManager.GetActiveScene();
            if (!scene.IsValid() || !scene.isLoaded || !TryGetParentScale(parent, out float parentScale))
            {
                Debug.LogWarning("Use an open scene and a uniformly scaled, non-mirrored placement parent.");
                return;
            }

            GameObject previewPrefab = ClutterPlacementPrefab.GetPreviewPrefab(prefab);
            var geometry = new ClutterPlacementGeometry(previewPrefab, previewPrefab.transform.localScale * parentScale);
            if (!geometry.HasGeometry)
            {
                Debug.LogWarning("The prefab needs an enabled mesh renderer for surface placement.", prefab);
                return;
            }

            var surface = new ClutterPlacementSurface(scene, meshSurface, Array.Empty<Transform>());
            if (!surface.IsValid)
            {
                Debug.LogWarning("Choose an enabled triangle mesh in the placement scene as the mesh surface.", meshSurface);
                return;
            }

            ClutterScenePicker.Disable();
            var placement = new PlacementSession(prefab, previewPrefab, parent, scene, geometry, surface, alignToSurface, offset, parentScale);
            placement.SetScale(scale);
            placement.SetRotation(rotationOffset);
            Start(placement);
        }

        internal static void EnableMode(GameObject prefab = null)
        {
            if (!CanEnableMode) return;
            ClutterScenePicker.Disable();
            if (IsModeActive)
            {
                if (IsPrefabAsset(prefab)) session.SetModePrefab(prefab);
                ScheduleModeFocus();
                SceneView.RepaintAll();
                return;
            }

            Cancel();
            var placement = new PlacementSession();
            placement.SetModePrefab(prefab != null ? prefab : Selection.activeGameObject);
            Start(placement);
            Selection.selectionChanged += UpdateModePrefab;
            EditorApplication.hierarchyChanged += RefreshModeSurfaces;
            EditorApplication.projectChanged += RefreshModeAssets;
            EditorSceneManager.activeSceneChangedInEditMode += HandleActiveSceneChange;
            ScheduleModeFocus();
        }

        private static void Start(PlacementSession placement)
        {
            session = placement;
            placement.RestoreViewTool = Tools.current == Tool.View;
            if (placement.RestoreViewTool) Tools.current = Tool.Move;
            ShortcutManager.RegisterContext(ModeShortcuts);
            SceneView.duringSceneGui += DrawScenePlacement;
            EditorApplication.playModeStateChanged += HandlePlayModeChange;
            PrefabStage.prefabStageOpened += HandlePrefabStageOpened;
            SceneView view = SceneView.lastActiveSceneView;
            if (view == null) view = EditorWindow.GetWindow<SceneView>();
            view.Focus();
            SceneView.RepaintAll();
        }

        internal static void Cancel()
        {
            if (session == null) return;

            ClutterScenePanel.EndDrag();
            bool restoreViewTool = session.RestoreViewTool && Tools.current == Tool.Move;
            ShortcutManager.UnregisterContext(ModeShortcuts);
            session = null;
            if (restoreViewTool) Tools.current = Tool.View;
            SceneView.duringSceneGui -= DrawScenePlacement;
            EditorApplication.playModeStateChanged -= HandlePlayModeChange;
            PrefabStage.prefabStageOpened -= HandlePrefabStageOpened;
            Selection.selectionChanged -= UpdateModePrefab;
            EditorApplication.hierarchyChanged -= RefreshModeSurfaces;
            EditorApplication.projectChanged -= RefreshModeAssets;
            EditorSceneManager.activeSceneChangedInEditMode -= HandleActiveSceneChange;
            EditorApplication.delayCall -= FocusModeView;
            SceneView.RepaintAll();
        }

        private static void UpdateModePrefab()
        {
            GameObject prefab = Selection.activeGameObject;
            if (session?.Repeat != true || prefab == session.Prefab || !IsPrefabAsset(prefab)) return;
            session.SetModePrefab(prefab);
            ScheduleModeFocus();
            SceneView.RepaintAll();
        }

        private static void ScheduleModeFocus()
        {
            EditorApplication.delayCall -= FocusModeView;
            EditorApplication.delayCall += FocusModeView;
        }

        private static void FocusModeView()
        {
            if (IsModeActive) SceneView.lastActiveSceneView?.Focus();
        }

        private static void RefreshModeSurfaces()
        {
            session?.RefreshModeSurfaces();
        }

        private static void RefreshModeAssets()
        {
            if (session?.Repeat != true) return;
            session.SetModePrefab(session.Prefab, refresh: true);
            session.RefreshModeSurfaces(meshAssetsChanged: true);
        }

        private static void HandleActiveSceneChange(Scene previous, Scene next) => SceneView.RepaintAll();

        private static void HandlePrefabStageOpened(PrefabStage stage) => Cancel();

        private static bool IsPrefabAsset(GameObject prefab) => prefab != null &&
            EditorUtility.IsPersistent(prefab) && PrefabUtility.IsPartOfPrefabAsset(prefab) && prefab.transform.parent == null;

        [Shortcut(ShortcutIdPrefix + "Turn Left", typeof(PlacementShortcutContext), KeyCode.Q,
            displayName = ShortcutDisplayPrefix + "Turn Left")]
        private static void TurnLeft() => RotatePreview(session.Repeat ? -90f : -15f);

        [Shortcut(ShortcutIdPrefix + "Turn Right", typeof(PlacementShortcutContext), KeyCode.E,
            displayName = ShortcutDisplayPrefix + "Turn Right")]
        private static void TurnRight() => RotatePreview(session.Repeat ? 90f : 15f);

        [Shortcut(ShortcutIdPrefix + "Turn Left 15 Degrees", typeof(PlacementShortcutContext), KeyCode.Q, ShortcutModifiers.Shift,
            displayName = ShortcutDisplayPrefix + "Turn Left 15 Degrees")]
        private static void TurnLeftFine() => RotatePreview(-15f);

        [Shortcut(ShortcutIdPrefix + "Turn Right 15 Degrees", typeof(PlacementShortcutContext), KeyCode.E, ShortcutModifiers.Shift,
            displayName = ShortcutDisplayPrefix + "Turn Right 15 Degrees")]
        private static void TurnRightFine() => RotatePreview(15f);

        private static void RotatePreview(float degrees)
        {
            session.Rotate(degrees);
            SceneView.RepaintAll();
        }

        [Shortcut(ShortcutIdPrefix + "Shrink Preview", typeof(PlacementShortcutContext), KeyCode.LeftBracket,
            displayName = ShortcutDisplayPrefix + "Shrink Preview")]
        private static void ShrinkPreview() => ScalePreview(1f / ResizeStep);

        [Shortcut(ShortcutIdPrefix + "Grow Preview", typeof(PlacementShortcutContext), KeyCode.RightBracket,
            displayName = ShortcutDisplayPrefix + "Grow Preview")]
        private static void GrowPreview() => ScalePreview(ResizeStep);

        private static void ScalePreview(float factor)
        {
            session.SetScale(session.Scale * factor);
            SceneView.RepaintAll();
        }

        [Shortcut(ShortcutIdPrefix + "Toggle Surface Lock", typeof(PlacementShortcutContext), KeyCode.K,
            displayName = ShortcutDisplayPrefix + "Toggle Surface Lock")]
        private static void ToggleSurfaceLock()
        {
            if (!session.Repeat) return;
            if (session.LockedObject != null) session.SetSurfaceLock(null);
            else if (EditorWindow.mouseOverWindow is SceneView) session.SetSurfaceLock(session.HoveredSurface);
            SceneView.RepaintAll();
        }

        private sealed class PlacementShortcutContext : IShortcutContext
        {
            public bool active => session?.Geometry != null && EditorWindow.focusedWindow is SceneView &&
                !Tools.viewToolActive && !EditorGUIUtility.editingTextField;
        }

        internal static void SnapSelection(bool alignToSurface, float offset, GameObject meshSurface = null)
        {
            Cancel();
            if (!CanPlace(out string error) || !IsFinite(offset))
            {
                Debug.LogWarning(error ?? "Prop placement requires a finite surface offset.");
                return;
            }

            Transform[] roots = SelectedSceneRoots();
            if (roots.Length == 0)
            {
                Debug.LogWarning("Select one or more props in the scene to level and snap.");
                return;
            }

            Physics.SyncTransforms();
            var surfaces = new Dictionary<Scene, ClutterPlacementSurface>();
            var placements = new List<(Transform Target, Pose Pose)>();
            foreach (Transform root in roots)
            {
                Scene scene = root.gameObject.scene;
                if (!surfaces.TryGetValue(scene, out ClutterPlacementSurface surface))
                {
                    surface = new ClutterPlacementSurface(scene, meshSurface, roots);
                    surfaces.Add(scene, surface);
                }

                if (TrySnap(root, surface, alignToSurface, offset, out Pose pose, out string detail))
                    placements.Add((root, pose));

                if (detail.Length != 0)
                    Debug.LogWarning($"Prop placement for '{root.name}': {detail}", root);
            }

            if (placements.Count == 0) return;

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(SnapUndoName);
            foreach (var placement in placements)
            {
                Undo.RecordObject(placement.Target, SnapUndoName);
                ApplyPose(placement.Target, placement.Pose);
            }

            Undo.CollapseUndoOperations(undoGroup);
            SceneView.RepaintAll();
        }

        internal static void ResizeSelection(float factor)
        {
            if (!CanPlace(out _) || !IsFinite(factor) || factor <= 0f || factor == 1f) return;

            Transform[] targets = SelectedSceneRoots().Where(target =>
                IsFinite(target.localScale.x * factor) && IsFinite(target.localScale.y * factor) &&
                IsFinite(target.localScale.z * factor)).ToArray();
            if (targets.Length == 0) return;

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(ResizeUndoName);
            Undo.RecordObjects(targets, ResizeUndoName);
            foreach (Transform target in targets)
            {
                Vector3 position = target.position;
                float bottom = target.GetComponentsInChildren<Renderer>()
                    .Where(renderer => renderer.enabled && !renderer.forceRenderingOff)
                    .Select(renderer => renderer.bounds.min.y).DefaultIfEmpty(position.y).Min();
                position.y += (position.y - bottom) * (factor - 1f);
                target.localScale *= factor;
                ApplyPose(target, new Pose(position, target.rotation));
            }

            Undo.CollapseUndoOperations(undoGroup);
            SceneView.RepaintAll();
        }

        private static Transform[] SelectedSceneRoots()
        {
            Transform[] selection = Selection.transforms.Where(item => item != null &&
                !EditorUtility.IsPersistent(item) && item.gameObject.scene.IsValid() && item.gameObject.scene.isLoaded).ToArray();
            return selection.Where(item => !selection.Any(other => other != item && item.IsChildOf(other))).ToArray();
        }

        private static bool TrySnap(
            Transform root, ClutterPlacementSurface surface, bool alignToSurface, float offset, out Pose pose, out string detail)
        {
            pose = default;
            if (!surface.IsValid)
            {
                detail = "Choose an enabled triangle mesh in the same scene, outside the selected groups.";
                return false;
            }

            if (!TryGetParentScale(root.parent, out float parentScale))
            {
                detail = "The group needs a uniformly scaled, non-mirrored parent.";
                return false;
            }

            Vector3 worldScale = root.localScale * parentScale;
            var geometry = new ClutterPlacementGeometry(root.gameObject, worldScale);
            if (!geometry.HasGeometry)
            {
                detail = "The group needs an enabled mesh renderer.";
                return false;
            }

            Vector3 anchor = root.position + root.rotation * geometry.Anchor;
            Vector3 start = anchor + Vector3.up * Mathf.Max(0.25f, geometry.Height);
            if (!surface.Raycast(new Ray(start, Vector3.down), MaximumRayDistance, out ClutterPlacementSurface.Hit hit))
            {
                detail = "No placement surface was found below the group.";
                return false;
            }

            return geometry.TryPlace(surface, hit, root.rotation, alignToSurface, offset, out pose, out detail);
        }

        private static void DrawScenePlacement(SceneView view)
        {
            PlacementSession current = session;
            if (current == null) return;
            if (!CanPlace(out _) || (!current.Repeat && (current.Prefab == null || current.PreviewPrefab == null || !current.Scene.isLoaded)))
            {
                Cancel();
                return;
            }

            if (current.HasParent && (current.Parent == null || current.Parent.gameObject.scene != current.Scene ||
                !TryGetParentScale(current.Parent, out float parentScale) || !Mathf.Approximately(parentScale, current.ParentScale)))
            {
                Debug.LogWarning("The placement parent or its scale changed. Start placement again with the updated parent.");
                Cancel();
                return;
            }

            Event input = Event.current;
            Rect controls = ClutterScenePanel.GetRect(view, 250f, 440f, 180f);
            bool overControls = controls.Contains(input.mousePosition);
            if (input.type == EventType.KeyDown && input.keyCode == KeyCode.Escape)
            {
                input.Use();
                Cancel();
                return;
            }

            if (input.type != EventType.Repaint)
            {
                DrawControls(current, controls, string.Empty);
                if (overControls && (input.type == EventType.MouseDown || input.type == EventType.MouseUp)) input.Use();
            }

            if (input.type == EventType.Layout && !overControls && current.Geometry != null && !input.alt && !Tools.viewToolActive)
            {
                HandleUtility.AddDefaultControl(GUIUtility.GetControlID(FocusType.Passive));
                return;
            }

            if (input.type == EventType.MouseMove || input.type == EventType.MouseLeaveWindow)
            {
                if (input.type == EventType.MouseLeaveWindow) current.HoveredSurface = null;
                view.Repaint();
                return;
            }

            bool commit = !overControls && current.Geometry != null && current.PreviewPrefab != null &&
                input.type == EventType.MouseDown && input.button == 0 && !input.alt && !input.control && !input.command &&
                !Tools.viewToolActive && GUIUtility.hotControl == 0;
            if (input.type != EventType.Repaint && !commit) return;

            string message = current.Repeat ? "Point at a visible surface." : "Point at a collider or the assigned mesh surface.";
            if (current.Repeat && EditorWindow.mouseOverWindow == view) current.HoveredSurface = null;
            if (current.Repeat && current.LockedObject != null) message = "Point at the locked surface.";
            if (current.Geometry == null || current.PreviewPrefab == null)
                message = current.PreviewPrefab == null ? "Choose a prop in Project or use the picker above." : "This prop needs an enabled mesh renderer.";
            else if (!overControls && (!current.Repeat || commit || EditorWindow.mouseOverWindow == view) &&
                TryGetHit(current, input.mousePosition, out ClutterPlacementSurface surface, out var hit, out Scene scene))
            {
                if (current.Repeat) current.HoveredSurface = hit.SurfaceObject;
                if (current.Geometry.TryPlace(surface, hit, current.PreviewPrefab.transform.rotation, current.Align, current.Offset,
                    out Pose pose, out message, current.Scale, current.RotationOffset))
                {
                    if (commit)
                    {
                        input.Use();
                        Commit(current, scene, pose);
                        return;
                    }

                    DrawPreview(current.Geometry, pose, hit, current.Scale, message.Length != 0);
                }
            }

            if (commit) input.Use();
            else DrawControls(current, controls, message);
        }

        private static bool TryGetHit(PlacementSession current, Vector2 pointer, out ClutterPlacementSurface surface,
            out ClutterPlacementSurface.Hit hit, out Scene scene)
        {
            Physics.SyncTransforms();
            Ray ray = HandleUtility.GUIPointToWorldRay(pointer);
            if (!current.Repeat)
            {
                surface = current.Surface;
                scene = current.Scene;
                return surface.Raycast(ray, MaximumRayDistance, out hit);
            }

            return current.RaycastMode(ray, out surface, out hit, out scene);
        }

        private static void DrawPreview(ClutterPlacementGeometry geometry, Pose pose, ClutterPlacementSurface.Hit hit,
            float scale, bool warning)
        {
            Color color = warning ? new Color(1f, 0.67f, 0.22f) : new Color(0.2f, 0.85f, 0.65f);
            var matrix = Matrix4x4.TRS(pose.position, pose.rotation, Vector3.one * scale);
            using (new Handles.DrawingScope(color, matrix))
            {
                foreach (Bounds part in geometry.Parts) Handles.DrawWireCube(part.center, part.size);
            }

            using (new Handles.DrawingScope(color))
            {
                Handles.DrawWireDisc(hit.Point, hit.Normal, HandleUtility.GetHandleSize(hit.Point) * 0.06f);
            }
        }

        private static void DrawControls(PlacementSession current, Rect region, string message)
        {
            Handles.BeginGUI();
            EditorGUI.DrawRect(region, EditorGUIUtility.isProSkin ? new Color(0.17f, 0.17f, 0.17f, 0.97f) :
                new Color(0.9f, 0.9f, 0.9f, 0.97f));
            GUI.Box(region, GUIContent.none, EditorStyles.helpBox);
            float x = region.x + 8f;
            float y = region.y + 6f;
            float width = region.width - 16f;
            string title = current.Repeat ? QuietStaticMenuPaths.PropPlacementTitle : PlaceUndoName;
            GUI.Label(new Rect(x, y, width, 18f), new GUIContent(title, "Drag the title bar to move this panel."), EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(!current.Repeat))
            using (var change = new EditorGUI.ChangeCheckScope())
            {
                var prefab = (GameObject)EditorGUI.ObjectField(new Rect(x, y + 20f, width, 18f), "Prop", current.Prefab,
                    typeof(GameObject), false);
                if (change.changed) current.SetModePrefab(prefab);
            }

            current.Align = EditorGUI.ToggleLeft(new Rect(x, y + 40f, 117f, 18f), "Align to Surface", current.Align);
            if (current.Repeat)
            {
                GameObject lockedObject = current.LockedObject;
                var label = lockedObject == null ? new GUIContent("K to lock surface") :
                    new GUIContent($"Locked: {lockedObject.name}", "Press K to unlock the surface.");
                GUI.Label(new Rect(x + 119f, y + 40f, width - 119f, 18f), label, EditorStyles.miniLabel);
            }
            using (new EditorGUI.DisabledScope(current.Geometry == null))
            {
                const float labelWidth = 64f;
                GUI.Label(new Rect(x, y + 60f, labelWidth, 18f), "Rotation °");
                using (var change = new EditorGUI.ChangeCheckScope())
                {
                    Vector3 angles = EditorGUI.Vector3Field(new Rect(x + labelWidth, y + 60f, width - labelWidth, 18f),
                        GUIContent.none, current.Rotation);
                    if (change.changed) current.SetRotation(angles);
                }

                GUI.Label(new Rect(x, y + 80f, labelWidth, 18f), new GUIContent("Q / E axis",
                    "Turn around a placement axis. Y is up and Z is forward in the upright or surface-aligned frame."));
                current.RotationAxis = GUI.Toolbar(new Rect(x + labelWidth, y + 80f, 105f, 18f), current.RotationAxis, RotationAxes);

                float scaleY = y + 100f;
                GUI.Label(new Rect(x, scaleY, labelWidth, 18f), "Scale ×");
                current.SetScale(EditorGUI.DelayedFloatField(new Rect(x + labelWidth, scaleY, 46f, 18f), current.Scale));
                if (GUI.Button(new Rect(x + 114f, scaleY, 58f, 18f), "[ Smaller")) current.SetScale(current.Scale / ResizeStep);
                if (GUI.Button(new Rect(x + 176f, scaleY, 58f, 18f), "] Larger")) current.SetScale(current.Scale * ResizeStep);
            }
            string actions = current.Repeat ? "Click to place  ·  Q/E 90°  ·  Shift 15°  ·  Esc exits" :
                "Click to place  ·  Q/E 15°  ·  Esc exits";
            GUI.Label(new Rect(x, y + 120f, width, 18f), actions, EditorStyles.miniLabel);
            GUI.Label(new Rect(x, y + 138f, width, 32f), message, EditorStyles.wordWrappedMiniLabel);
            Handles.EndGUI();
        }

        private static void Commit(PlacementSession request, Scene scene, Pose pose)
        {
            GameObject instance;
            try
            {
                instance = PlacePrefab(request.PreviewPrefab, scene, pose, request.Parent, request.Scale);
            }
            catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or IOException or UnityException)
            {
                Debug.LogError($"Could not place {request.Prefab.name}: {exception.Message}", request.Prefab);
                return;
            }

            Selection.activeGameObject = instance;
            if (request.Repeat)
            {
                if (PrefabUtility.GetCorrespondingObjectFromSource(instance) != request.PreviewPrefab)
                    request.SetModePrefab(request.Prefab, refresh: true);
                request.RefreshModeSurfaces();
            }
            else Cancel();
        }

        internal static GameObject PlacePrefab(GameObject prefab, Scene scene, Pose pose, Transform parent, float scale)
        {
            GameObject asset = ClutterPlacementPrefab.GetOrCreate(prefab);
            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(PlaceUndoName);
            try
            {
                if (PrefabUtility.InstantiatePrefab(asset, scene) is not GameObject instance)
                    throw new InvalidOperationException($"Unity could not instantiate {asset.name}.");

                Undo.RegisterCreatedObjectUndo(instance, PlaceUndoName);
                Transform target = instance.transform;
                if (parent != null) Undo.SetTransformParent(target, parent, PlaceUndoName);
                Undo.RecordObject(target, PlaceUndoName);
                target.localScale = asset.transform.localScale * scale;
                ApplyPose(target, pose);
                Undo.CollapseUndoOperations(undoGroup);
                return instance;
            }
            catch
            {
                Undo.RevertAllDownToGroup(undoGroup);
                throw;
            }
        }

        private static void ApplyPose(Transform target, Pose pose)
        {
            target.SetPositionAndRotation(pose.position, pose.rotation);
            if (PrefabUtility.IsPartOfPrefabInstance(target))
                PrefabUtility.RecordPrefabInstancePropertyModifications(target);
            EditorSceneManager.MarkSceneDirty(target.gameObject.scene);
        }

        private static bool CanPlace(out string error)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                error = "Leave Play Mode to place props.";
                return false;
            }

            if (PrefabStageUtility.GetCurrentPrefabStage() != null)
            {
                error = "Leave Prefab Mode to place props in a scene.";
                return false;
            }

            error = null;
            return true;
        }

        private static bool TryGetParentScale(Transform parent, out float scale)
        {
            scale = 1f;
            if (parent == null) return true;

            Matrix4x4 matrix = parent.localToWorldMatrix;
            Quaternion unrotate = Quaternion.Inverse(parent.rotation);
            Vector3 right = unrotate * matrix.MultiplyVector(Vector3.right);
            Vector3 up = unrotate * matrix.MultiplyVector(Vector3.up);
            Vector3 forward = unrotate * matrix.MultiplyVector(Vector3.forward);
            scale = right.x;
            float tolerance = Mathf.Max(0.00001f, scale * 0.0001f);
            return scale > 0.00001f &&
                (right - Vector3.right * scale).sqrMagnitude < tolerance * tolerance &&
                (up - Vector3.up * scale).sqrMagnitude < tolerance * tolerance &&
                (forward - Vector3.forward * scale).sqrMagnitude < tolerance * tolerance;
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        internal static float NormalizeScale(float scale, float fallback = 1f) =>
            IsFinite(scale) ? Mathf.Clamp(scale, 0.01f, 100f) : fallback;

        internal static Vector3 NormalizeRotation(Vector3 rotation, Vector3 fallback) => new(
            NormalizeAngle(rotation.x, fallback.x), NormalizeAngle(rotation.y, fallback.y), NormalizeAngle(rotation.z, fallback.z));

        private static float NormalizeAngle(float angle, float fallback) =>
            IsFinite(angle) ? Mathf.DeltaAngle(0f, angle % 360f) : fallback;

        private static void HandlePlayModeChange(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode) Cancel();
        }

        private sealed class PlacementSession
        {
            internal GameObject Prefab { get; private set; }
            internal GameObject PreviewPrefab { get; private set; }
            internal readonly Transform Parent;
            internal readonly Scene Scene;
            internal ClutterPlacementGeometry Geometry { get; private set; }
            internal readonly ClutterPlacementSurface Surface;
            internal bool Align = true;
            internal readonly float Offset;
            internal readonly bool HasParent;
            internal readonly float ParentScale;
            internal readonly bool Repeat;
            internal Vector3 Rotation { get; private set; }
            internal Quaternion RotationOffset { get; private set; } = Quaternion.identity;
            internal int RotationAxis = 1;
            internal float Scale { get; private set; } = 1f;
            internal bool RestoreViewTool;
            internal GameObject HoveredSurface;
            internal GameObject LockedObject { get; private set; }

            private readonly Dictionary<Scene, ClutterPlacementSurface> surfaces;
            private ClutterPlacementSurface lockedSurface;

            internal PlacementSession()
            {
                Repeat = true;
                surfaces = new Dictionary<Scene, ClutterPlacementSurface>();
            }

            internal PlacementSession(GameObject prefab, GameObject previewPrefab, Transform parent, Scene scene, ClutterPlacementGeometry geometry,
                ClutterPlacementSurface surface, bool align, float offset, float parentScale)
            {
                Prefab = prefab;
                PreviewPrefab = previewPrefab;
                Parent = parent;
                Scene = scene;
                Geometry = geometry;
                Surface = surface;
                Align = align;
                Offset = offset;
                HasParent = parent != null;
                ParentScale = parentScale;
            }

            internal void SetModePrefab(GameObject prefab, bool refresh = false)
            {
                if (!refresh && prefab == Prefab) return;
                if (prefab == null)
                {
                    Prefab = null;
                    PreviewPrefab = null;
                    Geometry = null;
                    SetRotation(Vector3.zero);
                    Scale = 1f;
                    return;
                }

                if (!IsPrefabAsset(prefab)) return;
                GameObject preview = ClutterPlacementPrefab.GetPreviewPrefab(prefab);
                var geometry = new ClutterPlacementGeometry(preview, preview.transform.localScale);
                if (!refresh)
                {
                    SetRotation(Vector3.zero);
                    Scale = 1f;
                }
                Prefab = prefab;
                PreviewPrefab = preview;
                Geometry = geometry.HasGeometry ? geometry : null;
            }

            internal void SetSurfaceLock(GameObject target)
            {
                LockedObject = target;
                lockedSurface = target == null ? null : new ClutterPlacementSurface(
                    target.scene, target, Array.Empty<Transform>(), automaticMeshes: true);
            }

            internal void Rotate(float degrees)
            {
                RotationOffset = ClutterPlacementGeometry.TurnAroundPlacementAxis(RotationOffset, RotationAxis, degrees);
                Rotation = NormalizeRotation(RotationOffset.eulerAngles, Rotation);
            }

            internal void SetRotation(Vector3 angles)
            {
                Rotation = NormalizeRotation(angles, Rotation);
                RotationOffset = Quaternion.Euler(Rotation);
            }

            internal void SetScale(float scale) => Scale = NormalizeScale(scale, Scale);

            internal bool RaycastMode(Ray ray, out ClutterPlacementSurface surface, out ClutterPlacementSurface.Hit hit, out Scene scene)
            {
                if (LockedObject != null)
                {
                    surface = lockedSurface;
                    scene = LockedObject.scene;
                    return surface.Raycast(ray, MaximumRayDistance, out hit);
                }

                surface = null;
                hit = default;
                scene = default;
                float nearest = MaximumRayDistance;
                for (int index = 0; index < SceneManager.sceneCount; index++)
                {
                    Scene candidateScene = SceneManager.GetSceneAt(index);
                    if (!candidateScene.isLoaded || EditorSceneManager.IsPreviewScene(candidateScene)) continue;
                    if (!surfaces.TryGetValue(candidateScene, out ClutterPlacementSurface candidateSurface))
                    {
                        candidateSurface = new ClutterPlacementSurface(candidateScene, null, Array.Empty<Transform>(), automaticMeshes: true);
                        surfaces.Add(candidateScene, candidateSurface);
                    }

                    if (!candidateSurface.Raycast(ray, nearest, out var candidate)) continue;
                    surface = candidateSurface;
                    hit = candidate;
                    scene = candidateScene;
                    nearest = Vector3.Distance(ray.origin, hit.Point);
                }

                return surface != null;
            }

            internal void RefreshModeSurfaces(bool meshAssetsChanged = false)
            {
                if (!Repeat) return;
                if (LockedObject == null) lockedSurface = null;
                lockedSurface?.RefreshAutomaticMeshes(meshAssetsChanged);
                foreach (Scene cachedScene in surfaces.Keys.Where(value => !value.isLoaded).ToArray())
                    surfaces.Remove(cachedScene);
                foreach (ClutterPlacementSurface surface in surfaces.Values)
                    surface.RefreshAutomaticMeshes(meshAssetsChanged);
                SceneView.RepaintAll();
            }
        }
    }

    /// <summary>Controls the editor's repeatable Scene view mode for placing clutter prefabs and models.</summary>
    public static class ClutterPlacementMode
    {
        /// <summary>Whether the Scene view is currently in clutter placement mode.</summary>
        public static bool IsActive => ClutterSurfacePlacement.IsModeActive;

        /// <summary>Whether placement can start in the current editor context.</summary>
        public static bool CanEnable => ClutterSurfacePlacement.CanEnableMode;

        /// <summary>Starts the mode, using the current Project prefab or model selection when available.</summary>
        public static void Enable() => ClutterSurfacePlacement.EnableMode();

        /// <summary>Starts placement with a prefab or model asset, or changes the prop in an active placement session.</summary>
        public static void Enable(GameObject prefab) => ClutterSurfacePlacement.EnableMode(prefab);

        /// <summary>Ends the mode, leaving placed instances available through Unity's Undo history.</summary>
        public static void Disable()
        {
            if (IsActive) ClutterSurfacePlacement.Cancel();
        }
    }
}
