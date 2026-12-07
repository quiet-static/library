using UnityEditor;

namespace QuietStatic.Toolkit.Editor.Interactions
{
    /// <summary>Opens Prop Management and toggles the Scene view prop tools.</summary>
    internal static class ClutterMenu
    {
        [MenuItem(QuietStaticMenuPaths.PropManagement, false, 20)]
        private static void OpenBuilder() => ClutterBuilderWindow.Open();

        [MenuItem(QuietStaticMenuPaths.PropPlacementMode, false, 21)]
        private static void TogglePlacement()
        {
            if (ClutterPlacementMode.IsActive)
                ClutterPlacementMode.Disable();
            else
                ClutterPlacementMode.Enable();

            Menu.SetChecked(QuietStaticMenuPaths.PropPlacementMode, ClutterPlacementMode.IsActive);
        }

        [MenuItem(QuietStaticMenuPaths.PropPlacementMode, true, 21)]
        private static bool ValidatePlacement()
        {
            Menu.SetChecked(QuietStaticMenuPaths.PropPlacementMode, ClutterPlacementMode.IsActive);
            return ClutterPlacementMode.IsActive || ClutterPlacementMode.CanEnable;
        }

        [MenuItem(QuietStaticMenuPaths.PropSelectionMode, false, 22)]
        private static void ToggleSelection()
        {
            if (ClutterScenePicker.IsActive)
                ClutterScenePicker.Disable();
            else
                ClutterScenePicker.Enable();

            Menu.SetChecked(QuietStaticMenuPaths.PropSelectionMode, ClutterScenePicker.IsActive);
        }

        [MenuItem(QuietStaticMenuPaths.PropSelectionMode, true, 22)]
        private static bool ValidateSelection()
        {
            Menu.SetChecked(QuietStaticMenuPaths.PropSelectionMode, ClutterScenePicker.IsActive);
            return ClutterScenePicker.IsActive || ClutterScenePicker.CanEnable;
        }
    }
}
