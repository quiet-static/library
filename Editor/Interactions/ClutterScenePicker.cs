using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.ShortcutManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace QuietStatic.Toolkit.Editor.Interactions
{
    /// <summary>Highlights and selects scene objects through overlapping props in the Scene view.</summary>
    internal static class ClutterScenePicker
    {
        private const string CycleNextCommand = "QuietStatic.ClutterSelection.Next";
        private const string CyclePreviousCommand = "QuietStatic.ClutterSelection.Previous";
        private const string ShortcutIdPrefix = "Quiet Static/Clutter Selection/";
        private const string ShortcutDisplayPrefix = "Quiet Static/Prop Selection/";
        private static readonly int PickControlHint = "QuietStatic.ClutterSelection".GetHashCode();
        private static readonly Color HighlightColor = new(0.2f, 0.85f, 0.75f);
        private static readonly PickerShortcutContext Shortcuts = new();
        private static PickSession session;

        internal static bool IsActive => session != null;
        internal static bool CanEnable => !EditorApplication.isPlayingOrWillChangePlaymode &&
            PrefabStageUtility.GetCurrentPrefabStage() == null && SceneManager.GetActiveScene().isLoaded;

        internal static void Enable()
        {
            if (IsActive || !CanEnable) return;
            ClutterSurfacePlacement.Cancel();
            session = new PickSession { RestoreViewTool = Tools.current == Tool.View };
            if (session.RestoreViewTool) Tools.current = Tool.Move;

            SceneView.duringSceneGui += Draw;
            EditorApplication.playModeStateChanged += HandlePlayModeChange;
            EditorApplication.hierarchyChanged += InvalidateCandidates;
            PrefabStage.prefabStageOpened += HandlePrefabStageOpened;
            ShortcutManager.RegisterContext(Shortcuts);
            EditorApplication.delayCall += FocusSceneView;
            SceneView.RepaintAll();
        }

        internal static void Disable()
        {
            if (!IsActive) return;
            ClutterScenePanel.EndDrag();
            bool restoreViewTool = session.RestoreViewTool && Tools.current == Tool.Move;
            ShortcutManager.UnregisterContext(Shortcuts);
            session = null;
            SceneView.duringSceneGui -= Draw;
            EditorApplication.playModeStateChanged -= HandlePlayModeChange;
            EditorApplication.hierarchyChanged -= InvalidateCandidates;
            PrefabStage.prefabStageOpened -= HandlePrefabStageOpened;
            EditorApplication.delayCall -= FocusSceneView;
            if (restoreViewTool) Tools.current = Tool.View;
            SceneView.RepaintAll();
        }

        private static void FocusSceneView()
        {
            if (!IsActive) return;
            SceneView view = SceneView.lastActiveSceneView ?? EditorWindow.GetWindow<SceneView>();
            view.Focus();
        }

        private static void HandlePlayModeChange(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode) Disable();
        }

        private static void HandlePrefabStageOpened(PrefabStage stage) => Disable();

        private static void InvalidateCandidates()
        {
            if (!IsActive) return;
            session.Clear();
            SceneView.RepaintAll();
        }

        private static void Draw(SceneView view)
        {
            PickSession current = session;
            if (current == null) return;
            if (!CanEnable)
            {
                Disable();
                return;
            }

            Event input = Event.current;
            Rect panel = ClutterScenePanel.GetRect(view, 245f, 435f, 80f);
            bool inViewport = EditorWindow.mouseOverWindow == view && !panel.Contains(input.mousePosition);
            bool navigating = input.alt || Tools.viewToolActive;

            if (input.type == EventType.KeyDown && input.keyCode == KeyCode.Escape)
            {
                input.Use();
                Disable();
                return;
            }

            if (input.type == EventType.MouseLeaveWindow && current.View == view)
            {
                current.Clear();
                view.Repaint();
            }

            if (input.type == EventType.Layout && inViewport && !navigating)
            {
                HandleUtility.AddDefaultControl(GUIUtility.GetControlID(PickControlHint, FocusType.Passive));
            }
            else if ((input.type == EventType.MouseMove || (input.type == EventType.MouseUp && input.button == 0)) &&
                EditorWindow.mouseOverWindow == view)
            {
                if (inViewport && !navigating && GUIUtility.hotControl == 0) current.UpdateHover(view, input.mousePosition);
                else current.Clear();
                view.Repaint();
            }
            else if (input.type == EventType.ExecuteCommand && current.View == view &&
                (input.commandName == CycleNextCommand || input.commandName == CyclePreviousCommand))
            {
                current.Cycle(input.commandName == CycleNextCommand ? 1 : -1);
                input.Use();
                view.Repaint();
            }
            else if (input.type == EventType.MouseDown && input.button == 0 && !navigating &&
                !input.shift && !input.control && !input.command && GUIUtility.hotControl == 0)
            {
                if (panel.Contains(input.mousePosition))
                {
                    input.Use();
                }
                else if (inViewport)
                {
                    current.UpdateHover(view, input.mousePosition);
                    if (current.Target != null) Selection.activeGameObject = current.Target;
                    input.Use();
                    view.Repaint();
                }
            }

            if (input.type != EventType.Repaint) return;
            bool showTarget = current.View == view && inViewport && !navigating && current.Target != null;
            if (showTarget) current.DrawHighlight();
            DrawControls(panel, showTarget ? current : null);
        }

        private static void DrawControls(Rect rect, PickSession current)
        {
            Handles.BeginGUI();
            EditorGUI.DrawRect(rect, EditorGUIUtility.isProSkin ? new Color(0.17f, 0.17f, 0.17f, 0.97f) :
                new Color(0.9f, 0.9f, 0.9f, 0.97f));
            GUI.Box(rect, GUIContent.none, EditorStyles.helpBox);
            float x = rect.x + 8f;
            float y = rect.y + 6f;
            float width = rect.width - 16f;
            GUI.Label(new Rect(x, y, width, 18f), new GUIContent(QuietStaticMenuPaths.PropSelectionTitle, "Drag the title bar to move this panel."),
                EditorStyles.boldLabel);
            var target = current?.Target;
            string label = target == null ? "Point at an object to highlight it." : target.name;
            if (current?.HasStack == true) label += $"  ({current.Index + 1}/{current.Count})";
            GUI.Label(new Rect(x, y + 19f, width, 18f), label);
            GUI.Label(new Rect(x, y + 39f, width, 14f), "Click to select   ·   PgDn / PgUp to cycle   ·   Esc to exit",
                EditorStyles.miniLabel);
            GUI.Label(new Rect(x, y + 55f, width, 14f), "[ Shrink selection   ·   ] Grow selection", EditorStyles.miniLabel);
            Handles.EndGUI();
        }

        [Shortcut(ShortcutIdPrefix + "Next Overlapping Object", typeof(PickerShortcutContext), KeyCode.PageDown,
            displayName = ShortcutDisplayPrefix + "Next Overlapping Object")]
        private static void NextObject() => SendCycleCommand(CycleNextCommand);

        [Shortcut(ShortcutIdPrefix + "Previous Overlapping Object", typeof(PickerShortcutContext), KeyCode.PageUp,
            displayName = ShortcutDisplayPrefix + "Previous Overlapping Object")]
        private static void PreviousObject() => SendCycleCommand(CyclePreviousCommand);

        private static void SendCycleCommand(string command)
        {
            if (session?.View is SceneView view && view == EditorWindow.mouseOverWindow)
                view.SendEvent(EditorGUIUtility.CommandEvent(command));
        }

        [Shortcut(ShortcutIdPrefix + "Shrink", typeof(PickerShortcutContext), KeyCode.LeftBracket,
            displayName = ShortcutDisplayPrefix + "Shrink")]
        private static void Shrink() => ResizeSelection(1f / ClutterSurfacePlacement.ResizeStep);

        [Shortcut(ShortcutIdPrefix + "Grow", typeof(PickerShortcutContext), KeyCode.RightBracket,
            displayName = ShortcutDisplayPrefix + "Grow")]
        private static void Grow() => ResizeSelection(ClutterSurfacePlacement.ResizeStep);

        private static void ResizeSelection(float factor)
        {
            ClutterSurfacePlacement.ResizeSelection(factor);
            InvalidateCandidates();
        }

        private sealed class PickerShortcutContext : IShortcutContext
        {
            public bool active => IsActive && EditorWindow.focusedWindow is SceneView &&
                !Tools.viewToolActive && !EditorGUIUtility.editingTextField;
        }

        private sealed class PickSession
        {
            private const float CursorToleranceSquared = 4f;
            private readonly List<Object> rawHits = new();
            private readonly List<GameObject> candidates = new();
            private readonly HashSet<GameObject> uniqueCandidates = new();
            private Vector2 cursor;
            private Matrix4x4 viewMatrix;
            private Matrix4x4 projectionMatrix;
            private Bounds? targetBounds;

            internal bool RestoreViewTool;
            internal SceneView View { get; private set; }
            internal int Index { get; private set; }
            internal int Count => candidates.Count;
            internal bool HasStack { get; private set; }
            internal GameObject Target => Index < candidates.Count && IsPickable(candidates[Index]) ? candidates[Index] : null;

            internal void Clear()
            {
                View = null;
                candidates.Clear();
                rawHits.Clear();
                uniqueCandidates.Clear();
                Index = 0;
                HasStack = false;
                targetBounds = null;
            }

            internal void UpdateHover(SceneView view, Vector2 position)
            {
                Camera camera = view.camera;
                if (camera == null) return;
                Matrix4x4 viewForPick = camera.worldToCameraMatrix;
                Matrix4x4 projectionForPick = camera.projectionMatrix;
                if (View == view && (position - cursor).sqrMagnitude <= CursorToleranceSquared &&
                    viewForPick == viewMatrix && projectionForPick == projectionMatrix) return;

                Clear();
                View = view;
                viewMatrix = viewForPick;
                projectionMatrix = projectionForPick;
                cursor = position;
                GameObject hit = HandleUtility.PickGameObject(position, false);
                AddCandidate(ResolveTarget(hit));
            }

            internal void Cycle(int step)
            {
                if (!HasStack)
                {
                    GameObject hovered = Target;
                    HandleUtility.GetOverlappingObjects(cursor, rawHits);
                    candidates.Clear();
                    uniqueCandidates.Clear();
                    foreach (Object hit in rawHits)
                        AddCandidate(ResolveTarget(ToGameObject(hit)));
                    foreach (Object hit in rawHits)
                        AddCandidate(ToGameObject(hit));

                    Index = Mathf.Max(0, candidates.IndexOf(hovered));
                    HasStack = true;
                }

                if (Count > 0) Index = (Index + step + Count) % Count;
                targetBounds = null;
            }

            internal void DrawHighlight()
            {
                // Keep the highlight visible through the objects in front of the target.
                targetBounds ??= GetBounds(Target);
                Bounds bounds = targetBounds.Value;
                CompareFunction oldDepthTest = Handles.zTest;
                try
                {
                    Handles.zTest = CompareFunction.Always;
                    using var scope = new Handles.DrawingScope(HighlightColor);
                    Handles.DrawWireCube(bounds.center, bounds.size);
                }
                finally
                {
                    Handles.zTest = oldDepthTest;
                }
            }

            private void AddCandidate(GameObject target)
            {
                if (IsPickable(target) && uniqueCandidates.Add(target)) candidates.Add(target);
            }

            private static GameObject ResolveTarget(GameObject target)
            {
                if (!IsPickable(target)) return null;
                GameObject root = PrefabUtility.GetNearestPrefabInstanceRoot(target);
                return IsPickable(root) ? root : target;
            }

            private static GameObject ToGameObject(Object hit) =>
                hit is Component component ? component.gameObject : hit as GameObject;

            private static bool IsPickable(GameObject target) =>
                target != null && target.activeInHierarchy && target.scene.isLoaded &&
                (Tools.visibleLayers & (1 << target.layer)) != 0 &&
                !SceneVisibilityManager.instance.IsHidden(target) &&
                !SceneVisibilityManager.instance.IsPickingDisabled(target, false);

            private static Bounds GetBounds(GameObject target)
            {
                Bounds? bounds = null;
                foreach (Renderer renderer in target.GetComponentsInChildren<Renderer>())
                {
                    if (!renderer.enabled || renderer.forceRenderingOff || !IsPickable(renderer.gameObject)) continue;
                    Bounds combined = bounds ?? renderer.bounds;
                    combined.Encapsulate(renderer.bounds);
                    bounds = combined;
                }

                return bounds ?? new Bounds(target.transform.position, Vector3.one * HandleUtility.GetHandleSize(target.transform.position) * 0.1f);
            }
        }
    }
}
