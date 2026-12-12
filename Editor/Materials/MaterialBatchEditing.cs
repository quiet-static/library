using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace QuietStatic.Toolkit.Editor.Materials
{
    /// <summary>Finds the materials in an authoring scope and applies shader replacements.</summary>
    internal static class MaterialBatchEditing
    {
        private const string ReplaceShaderUndo = "Replace Material Shaders";
        private static readonly string[] ProjectFolders = { "Assets" };

        internal static Material[] CollectSceneMaterials(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded) return Array.Empty<Material>();

            var materials = new HashSet<Material>();
            var referencedAssets = new HashSet<Object>();
            foreach (GameObject root in scene.GetRootGameObjects())
            foreach (Component component in root.GetComponentsInChildren<Component>(true))
            {
                if (component != null && component is not Transform)
                    CollectComponentReferences(component, materials, referencedAssets);
            }

            if (scene == SceneManager.GetActiveScene() && RenderSettings.skybox != null)
                materials.Add(RenderSettings.skybox);
            if (referencedAssets.Count > 0)
                materials.UnionWith(EditorUtility.CollectDependencies(referencedAssets.ToArray()).OfType<Material>());

            return SortMaterials(materials);
        }

        private static void CollectComponentReferences(
            Component component,
            HashSet<Material> materials,
            HashSet<Object> referencedAssets)
        {
            // An instance's implicit prefab source links also reach materials it has overridden.
            // Start with effective component properties and follow only explicit project references.
            using var serialized = new SerializedObject(component);
            using SerializedProperty property = serialized.GetIterator();
            var visited = new HashSet<long>();
            bool enterChildren = true;
            while (property.Next(enterChildren))
            {
                enterChildren = property.propertyType != SerializedPropertyType.ManagedReference ||
                    visited.Add(property.managedReferenceId);
                if (property.propertyType != SerializedPropertyType.ObjectReference ||
                    property.propertyPath is "m_CorrespondingSourceObject" or "m_PrefabInstance" or "m_PrefabAsset" or "m_Script")
                    continue;

                Object reference = property.objectReferenceValue;
                if (reference is Material material && material != null)
                    materials.Add(material);
                else if (reference != null && EditorUtility.IsPersistent(reference))
                    referencedAssets.Add(reference);
            }
        }

        internal static Material[] CollectProjectMaterials()
        {
            string[] paths = AssetDatabase.FindAssets("t:Material", ProjectFolders)
                .Concat(AssetDatabase.FindAssets("t:Model", ProjectFolders))
                .Distinct()
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(path => !string.IsNullOrEmpty(path))
                .ToArray();

            return SortMaterials(paths.SelectMany(AssetDatabase.LoadAllAssetsAtPath).OfType<Material>());
        }

        internal static bool IsEditable(Material material)
        {
            if (material == null || !AssetDatabase.IsMainAsset(material)) return false;

            string path = AssetDatabase.GetAssetPath(material);
            return path.StartsWith("Assets/", StringComparison.Ordinal) &&
                path.EndsWith(".mat", StringComparison.OrdinalIgnoreCase) &&
                File.Exists(path) && !new FileInfo(path).IsReadOnly &&
                AssetDatabase.IsOpenForEdit(path);
        }

        internal static bool CanReplaceShader(Material material) =>
            material != null && !material.isVariant && IsEditable(material);

        internal static int ReplaceShader(IEnumerable<Material> materials, Shader shader)
        {
            if (shader == null) throw new ArgumentNullException(nameof(shader));

            Material[] targets = materials?.Where(material => CanReplaceShader(material) && material.shader != shader)
                .Distinct().ToArray() ?? Array.Empty<Material>();
            if (targets.Length == 0) return 0;

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(ReplaceShaderUndo);
            Undo.RegisterCompleteObjectUndo(targets, ReplaceShaderUndo);
            var saved = new List<Material>();
            try
            {
                foreach (IGrouping<Shader, Material> shaderGroup in targets.GroupBy(material => material.shader))
                {
                    var editor = (MaterialEditor)UnityEditor.Editor.CreateEditor(shaderGroup.ToArray(), typeof(MaterialEditor));
                    try { editor.SetShader(shader, false); }
                    finally { Object.DestroyImmediate(editor); }
                }
                if (targets.Any(material => material.shader != shader))
                    throw new InvalidOperationException($"Unity could not assign {shader.name} to all selected materials.");

                foreach (Material material in targets)
                {
                    EditorUtility.SetDirty(material);
                    saved.Add(material);
                    AssetDatabase.SaveAssetIfDirty(material);
                }

                Undo.CollapseUndoOperations(group);
                return targets.Length;
            }
            catch
            {
                Undo.RevertAllDownToGroup(group);
                foreach (Material material in saved)
                {
                    try { AssetDatabase.SaveAssetIfDirty(material); }
                    catch (Exception error) { Debug.LogException(error, material); }
                }
                throw;
            }
        }

        private static Material[] SortMaterials(IEnumerable<Material> materials) => materials
            .Where(material => material != null)
            .Distinct()
            .OrderBy(material => material.name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(AssetDatabase.GetAssetPath, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}
