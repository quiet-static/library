using UnityEditor;

namespace QuietStatic.Toolkit.DebugTools.Editor
{
    /// <summary>Installs the Play Mode behavior for the runtime quit component.</summary>
    internal static class GameQuitterEditor
    {
        [InitializeOnLoadMethod]
        private static void Register()
        {
            GameQuitter.ExitEditorPlayMode = EditorApplication.ExitPlaymode;
        }
    }
}
