using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace QuietStatic.Toolkit.Editor.Materials
{
    /// <summary>Browses and edits materials in the active scene or across the project.</summary>
    internal sealed partial class ShaderMaterialsWindow : EditorWindow
    {
        private const int PageSize = 40;
        private static readonly string[] ScopeLabels = { "Active Scene", "Entire Project" };

        private enum Scope { ActiveScene, Project }

        private sealed class MaterialRow
        {
            internal readonly Material Material;
            internal readonly string Path;
            internal readonly string ShaderName;

            internal MaterialRow(Material material)
            {
                Material = material;
                Path = AssetDatabase.GetAssetPath(material);
                ShaderName = material.shader != null ? material.shader.name : "Missing Shader";
            }
        }

        [SerializeField] private Scope scope;
        [SerializeField] private Shader replacementShader;
        [SerializeField] private string search = string.Empty;
        [SerializeField] private string textureFolder = "Assets";

        private readonly HashSet<Material> selection = new();
        private MaterialRow[] rows = Array.Empty<MaterialRow>();
        private MaterialRow[] matches = Array.Empty<MaterialRow>();
        private Material[] selectedMaterials = Array.Empty<Material>();
        private Material[] editableMaterials = Array.Empty<Material>();
        private Material[] shaderReplaceableMaterials = Array.Empty<Material>();
        private string[] modelPaths = Array.Empty<string>();
        private string[] shaderNames = Array.Empty<string>();
        private string shaderFilter = string.Empty;
        private int page;
        private int visibleSelectionCount;
        private bool scanRequested;
        private Vector2 listScroll;
        private Vector2 inspectorScroll;
        private UnityEditor.Editor inspector;
        private string status;
        private MessageType statusType;

        [MenuItem(QuietStaticMenuPaths.ShaderAndMaterials, false, 61)]
        internal static void Open() => GetWindow<ShaderMaterialsWindow>(QuietStaticMenuPaths.ShaderAndMaterialsTitle);

        private void OnEnable()
        {
            minSize = new Vector2(760f, 400f);
            EditorSceneManager.activeSceneChangedInEditMode += OnActiveSceneChanged;
            Undo.undoRedoPerformed += RequestScan;
            RequestScan();
        }

        private void OnDisable()
        {
            EditorSceneManager.activeSceneChangedInEditMode -= OnActiveSceneChanged;
            Undo.undoRedoPerformed -= RequestScan;
            if (inspector != null)
                DestroyImmediate(inspector);
        }

        private void OnProjectChange() => RequestScan();

        private void OnHierarchyChange()
        {
            if (scope == Scope.ActiveScene)
                RequestScan();
        }

        private void OnActiveSceneChanged(Scene previous, Scene current)
        {
            if (scope != Scope.ActiveScene)
                return;

            selection.Clear();
            RequestScan();
        }

        private void OnSelectionChange()
        {
            UpdateModelPaths();
            Repaint();
        }

        private void RequestScan()
        {
            scanRequested = true;
            Repaint();
        }

        private void ScanMaterials()
        {
            scanRequested = false;
            var materials = scope == Scope.ActiveScene
                ? MaterialBatchEditing.CollectSceneMaterials(SceneManager.GetActiveScene())
                : MaterialBatchEditing.CollectProjectMaterials();
            rows = materials.Where(material => material != null).Select(material => new MaterialRow(material))
                .OrderBy(row => row.Material.name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(row => row.Path, StringComparer.OrdinalIgnoreCase).ToArray();
            shaderNames = rows.Select(row => row.ShaderName).Distinct().OrderBy(name => name).ToArray();
            if (!shaderNames.Contains(shaderFilter))
                shaderFilter = string.Empty;

            selection.IntersectWith(materials);
            UpdateSelection();
            ApplyFilters(false);
        }

        private void ApplyFilters(bool resetPage)
        {
            string term = search.Trim();
            matches = rows.Where(row => row.Material != null &&
                (shaderFilter.Length == 0 || row.ShaderName == shaderFilter) &&
                (term.Length == 0 || row.Material.name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    row.Path.Contains(term, StringComparison.OrdinalIgnoreCase))).ToArray();
            page = resetPage ? 0 : Mathf.Clamp(page, 0, Mathf.Max(0, (matches.Length - 1) / PageSize));
            if (resetPage)
                listScroll = Vector2.zero;

            UpdateVisibleSelectionCount();
        }

        private void UpdateSelection()
        {
            selectedMaterials = rows.Select(row => row.Material)
                .Where(material => material != null && selection.Contains(material)).ToArray();
            editableMaterials = selectedMaterials.Where(MaterialBatchEditing.IsEditable).ToArray();
            shaderReplaceableMaterials = editableMaterials.Where(material => !material.isVariant).ToArray();
            UpdateVisibleSelectionCount();
            UpdateModelPaths();
        }

        private void UpdateVisibleSelectionCount() =>
            visibleSelectionCount = matches.Count(row => selection.Contains(row.Material));

        private void UpdateModelPaths()
        {
            var selectedModels = Selection.GetFiltered<GameObject>(SelectionMode.Assets)
                .Select(AssetDatabase.GetAssetPath)
                .Where(path => path.StartsWith("Assets/", StringComparison.Ordinal) &&
                    AssetImporter.GetAtPath(path) is ModelImporter);
            modelPaths = MaterialTextureUnpacking.GetModelPaths(selectedMaterials).Concat(selectedModels)
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(path => path).ToArray();
        }

        private void OnGUI()
        {
            if (scanRequested && Event.current.type == EventType.Layout)
                ScanMaterials();

            DrawScope();
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(position.width * 0.42f)))
                    DrawMaterialList();
                using (new EditorGUILayout.VerticalScope())
                    DrawActions();
            }
        }

        private void DrawScope()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                var next = (Scope)GUILayout.Toolbar((int)scope, ScopeLabels, EditorStyles.toolbarButton,
                    GUILayout.Width(200f));
                if (next != scope)
                {
                    scope = next;
                    selection.Clear();
                    UpdateSelection();
                    page = 0;
                    listScroll = Vector2.zero;
                    RequestScan();
                }

                if (scope == Scope.ActiveScene)
                    GUILayout.Label(SceneManager.GetActiveScene().name, EditorStyles.miniLabel);

                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Refresh", EditorStyles.toolbarButton))
                    RequestScan();
            }
        }

        private void DrawMaterialList()
        {
            var nextSearch = EditorGUILayout.TextField(new GUIContent("Search", "Find materials by name or asset path."),
                search, EditorStyles.toolbarSearchField);
            if (nextSearch != search)
            {
                search = nextSearch;
                ApplyFilters(true);
            }

            var filterRect = EditorGUILayout.GetControlRect();
            if (EditorGUI.DropdownButton(filterRect, new GUIContent(shaderFilter.Length == 0 ? "All Shaders" : shaderFilter),
                FocusType.Keyboard))
            {
                var menu = new GenericMenu();
                menu.AddItem(new GUIContent("All Shaders"), shaderFilter.Length == 0, () => SetShaderFilter(string.Empty));
                foreach (var name in shaderNames)
                    menu.AddItem(new GUIContent(name), shaderFilter == name, () => SetShaderFilter(name));
                menu.DropDown(filterRect);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(matches.Length == 0))
                {
                    if (GUILayout.Button("Select Filtered"))
                    {
                        selection.UnionWith(matches.Select(row => row.Material));
                        UpdateSelection();
                    }
                }

                using (new EditorGUI.DisabledScope(selection.Count == 0))
                {
                    if (GUILayout.Button("Clear Selection"))
                    {
                        selection.Clear();
                        UpdateSelection();
                    }
                }
            }

            int start = page * PageSize;
            int end = Mathf.Min(start + PageSize, matches.Length);
            using (new EditorGUILayout.HorizontalScope())
            {
                DrawPageButton("‹", page > 0, -1);
                GUILayout.Label(matches.Length == 0 ? "No matching materials" : $"{start + 1}–{end} of {matches.Length}",
                    EditorStyles.centeredGreyMiniLabel, GUILayout.ExpandWidth(true));
                DrawPageButton("›", end < matches.Length, 1);
            }

            using (var scroll = new EditorGUILayout.ScrollViewScope(listScroll))
            {
                listScroll = scroll.scrollPosition;
                for (int index = start; index < end; index++)
                    DrawMaterialRow(matches[index]);
            }
        }

        private void SetShaderFilter(string value)
        {
            shaderFilter = value;
            ApplyFilters(true);
            Repaint();
        }

        private void DrawPageButton(string label, bool enabled, int direction)
        {
            using (new EditorGUI.DisabledScope(!enabled))
            {
                if (GUILayout.Button(label, GUILayout.Width(30f)))
                {
                    page += direction;
                    listScroll = Vector2.zero;
                }
            }
        }

        private void DrawMaterialRow(MaterialRow row)
        {
            if (row.Material == null)
                return;

            using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
            {
                bool wasSelected = selection.Contains(row.Material);
                bool isSelected = GUILayout.Toggle(wasSelected, GUIContent.none, GUILayout.Width(16f));
                if (isSelected != wasSelected)
                {
                    if (isSelected)
                        selection.Add(row.Material);
                    else
                        selection.Remove(row.Material);
                    UpdateSelection();
                }

                using (new EditorGUILayout.VerticalScope())
                {
                    if (GUILayout.Button(new GUIContent(row.Material.name, row.Path), EditorStyles.label))
                        EditorGUIUtility.PingObject(row.Material);

                    GUILayout.Label(new GUIContent(row.ShaderName, row.Path), EditorStyles.miniLabel);
                }
            }
        }

        private void DrawActions()
        {
            using var scroll = new EditorGUILayout.ScrollViewScope(inspectorScroll);
            inspectorScroll = scroll.scrollPosition;

            int hidden = selectedMaterials.Length - visibleSelectionCount;
            string summary = $"{selectedMaterials.Length} selected · {editableMaterials.Length} editable";
            if (hidden > 0)
                summary += $" · {hidden} outside filter";
            EditorGUILayout.LabelField(summary, EditorStyles.boldLabel);
            if (selectedMaterials.Length > 0)
                EditorGUILayout.LabelField("Material edits apply anywhere the assets are used.", EditorStyles.wordWrappedMiniLabel);

            DrawShaderReplacement();
            DrawExtraction();
            if (!string.IsNullOrEmpty(status))
                EditorGUILayout.HelpBox(status, statusType);

            DrawMaterialInspector();
        }

        private void DrawShaderReplacement()
        {
            replacementShader = (Shader)EditorGUILayout.ObjectField("Replacement Shader", replacementShader,
                typeof(Shader), false);
            int replaceable = replacementShader == null ? 0 : shaderReplaceableMaterials.Count(material =>
                material != null && material.shader != replacementShader);
            using (new EditorGUI.DisabledScope(replaceable == 0))
            {
                if (GUILayout.Button(replaceable > 0 ? $"Replace Shader on {replaceable} Materials" : "Replace Shader"))
                {
                    try
                    {
                        int changed = MaterialBatchEditing.ReplaceShader(shaderReplaceableMaterials, replacementShader);
                        SetStatus($"Replaced the shader on {changed} materials.");
                    }
                    catch (Exception error)
                    {
                        SetStatus(error.Message, MessageType.Error);
                    }
                    RequestScan();
                }
            }
        }

        private void DrawExtraction()
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Embedded Assets", EditorStyles.boldLabel);
            EditorGUILayout.LabelField(modelPaths.Length == 0
                ? "Select materials from imported models or select model assets in the Project window."
                : $"{modelPaths.Length} model assets in the current selection.", EditorStyles.wordWrappedMiniLabel);
            using (new EditorGUI.DisabledScope(modelPaths.Length == 0))
            {
                if (GUILayout.Button("Unpack Textures…"))
                    UnpackTextures();

                if (GUILayout.Button("Extract Embedded Materials…"))
                    OpenMaterialExtraction();
            }
        }

        private void UnpackTextures()
        {
            string directory = EditorUtility.OpenFolderPanel("Unpack Textures into an Assets Folder",
                Path.GetFullPath(textureFolder), string.Empty);
            if (string.IsNullOrEmpty(directory))
                return;

            string path = FileUtil.GetProjectRelativePath(directory);
            if ((path != "Assets" && !path.StartsWith("Assets/", StringComparison.Ordinal)) ||
                !AssetDatabase.IsValidFolder(path))
            {
                SetStatus("Choose an existing folder under Assets.", MessageType.Warning);
                return;
            }

            textureFolder = path;
            try
            {
                var result = MaterialTextureUnpacking.Unpack(selectedMaterials, modelPaths, path);
                string report = $"Unpacked {result.TexturesCreated} textures. Updated {result.ModelsRemapped} models " +
                    $"and {result.MaterialsUpdated} materials. Skipped {result.SkippedModels} models.";
                if (result.Warnings.Count > 0)
                    report += Environment.NewLine + string.Join(Environment.NewLine, result.Warnings);
                SetStatus(report, result.Warnings.Count > 0 ? MessageType.Warning : MessageType.Info);
            }
            catch (Exception error)
            {
                SetStatus(error.Message, MessageType.Error);
            }
            RequestScan();
        }

        private void OpenMaterialExtraction()
        {
            if (!global::BatchExtractMaterials.OpenForModels(modelPaths))
                SetStatus("Finish the open material extraction review, or return to its model list and try again.",
                    MessageType.Info);
        }

        private void DrawMaterialInspector()
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Material Inspector", EditorStyles.boldLabel);
            if (editableMaterials.Length == 0 || editableMaterials.Any(material => material == null))
            {
                EditorGUILayout.HelpBox("Select editable material assets to change their shader properties.", MessageType.Info);
                return;
            }

            Shader shader = editableMaterials[0].shader;
            if (shader == null || editableMaterials.Any(material => material.shader != shader))
            {
                DrawSharedProperties();
                return;
            }

            var previous = inspector;
            UnityEditor.Editor.CreateCachedEditor(editableMaterials, null, ref inspector);
            if (inspector == null)
                return;

            if (previous != inspector)
                InternalEditorUtility.SetIsInspectorExpanded(editableMaterials[0], true);

            using var change = new EditorGUI.ChangeCheckScope();
            inspector.DrawHeader();
            inspector.OnInspectorGUI();
            if (change.changed)
            {
                foreach (var material in editableMaterials)
                    AssetDatabase.SaveAssetIfDirty(material);
                if (editableMaterials.Any(material => material.shader != shader))
                    RequestScan();
            }
        }

        private void SetStatus(string message, MessageType type = MessageType.Info)
        {
            status = message;
            statusType = type;
        }
    }
}
