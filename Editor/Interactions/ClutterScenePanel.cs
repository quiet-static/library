using UnityEditor;
using UnityEngine;

namespace QuietStatic.Toolkit.Editor.Interactions
{
    /// <summary>Moves the clutter controls as a panel within the Scene view.</summary>
    internal static class ClutterScenePanel
    {
        private const float EdgeMargin = 8f;
        private const float TitleHeight = 24f;
        private static readonly int DragHint = "QuietStatic.ClutterScenePanelDrag".GetHashCode();
        private static Vector2 position = new(56f, 46f);
        private static SceneView dragView;
        private static Vector2 grabOffset;
        private static int capturedControl;

        internal static Rect GetRect(SceneView view, float minimumWidth, float maximumWidth, float height)
        {
            float width = Mathf.Clamp(view.position.width - 68f, minimumWidth, maximumWidth);
            var size = new Vector2(width, height);
            var panel = new Rect(ClampPosition(view, position, size), size);
            var title = new Rect(panel.x, panel.y, panel.width, TitleHeight);
            int control = GUIUtility.GetControlID(DragHint, FocusType.Passive);
            EditorGUIUtility.AddCursorRect(title, MouseCursor.Pan, control);

            Event input = Event.current;
            bool overTitle = title.Contains(input.mousePosition) && !input.alt && !Tools.viewToolActive;
            if (input.type == EventType.Layout && overTitle) HandleUtility.AddDefaultControl(control);

            if (dragView == view && GUIUtility.hotControl != capturedControl) EndDrag();
            EventType type = input.GetTypeForControl(control);
            if (type == EventType.MouseDown && input.button == 0 && overTitle && GUIUtility.hotControl == 0)
            {
                dragView = view;
                capturedControl = control;
                grabOffset = input.mousePosition - panel.position;
                GUIUtility.hotControl = control;
                input.Use();
            }
            else if (dragView == view && capturedControl == control)
            {
                if (type == EventType.MouseDrag)
                {
                    position = ClampPosition(view, input.mousePosition - grabOffset, size);
                    panel.position = position;
                    input.Use();
                    SceneView.RepaintAll();
                }
                else if (input.rawType == EventType.MouseUp && input.button == 0)
                {
                    EndDrag();
                    if (input.type != EventType.Used) input.Use();
                }
            }

            return panel;
        }

        internal static void EndDrag()
        {
            if (capturedControl != 0 && GUIUtility.hotControl == capturedControl) GUIUtility.hotControl = 0;
            dragView = null;
            capturedControl = 0;
        }

        private static Vector2 ClampPosition(SceneView view, Vector2 point, Vector2 size)
        {
            // The Scene view camera rect excludes the window's own tabs and toolbar.
            float viewportHeight = view.camera.pixelHeight / EditorGUIUtility.pixelsPerPoint;
            float maxX = Mathf.Max(EdgeMargin, view.position.width - size.x - EdgeMargin);
            float maxY = Mathf.Max(EdgeMargin, viewportHeight - size.y - EdgeMargin);
            return new Vector2(Mathf.Clamp(point.x, EdgeMargin, maxX), Mathf.Clamp(point.y, EdgeMargin, maxY));
        }
    }
}
