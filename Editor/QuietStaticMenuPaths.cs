namespace QuietStatic.Toolkit.Editor
{
    /// <summary>Centralized paths for Quiet Static Unity Editor commands.</summary>
    internal static class QuietStaticMenuPaths
    {
        internal const string Root = "Quiet Static/";
        private const string Authoring = Root + "Authoring/";
        private const string Props = Authoring + "Props/";
        private const string Setup = Root + "Setup/";
        private const string Utilities = Root + "Utilities/";
        internal const string Workspace = Authoring + "Workspace";
        internal const string CinematicTrees = Authoring + "Cinematic Trees";
        internal const string ValidateProject = Root + "Validation/Validate Project";
        internal const string ProjectSetup = Setup + "Project Setup";
        internal const string ExecutableSample = Setup + "Import and Open Executable Example";
        internal const string CreateDebugDashboard = Root + "Debugging/Create Debug Dashboard";
        internal const string PropManagementTitle = "Prop Management";
        internal const string ShaderAndMaterialsTitle = "Shader & Materials";
        internal const string PropPlacementTitle = "Prop Placement Mode";
        internal const string PropSelectionTitle = "Prop Selection Mode";
        internal const string PropManagement = Props + PropManagementTitle;
        internal const string PropPlacementMode = Props + PropPlacementTitle;
        internal const string PropSelectionMode = Props + PropSelectionTitle;
        internal const string ImportDialogue = Utilities + "Import Dialogue JSON...";
        internal const string ShaderAndMaterials = Utilities + ShaderAndMaterialsTitle;
        internal const string MaterialUtilities = Utilities + "Materials/";
        internal const string AssetImport = "Assets/Quiet Static/Import JSON/";
        internal const string AssetExport = "Assets/Quiet Static/Export JSON/";
        internal const string AssetOpen = "Assets/Quiet Static/Open Graph/";
    }
}
