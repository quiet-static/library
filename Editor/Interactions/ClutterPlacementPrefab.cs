using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace QuietStatic.Toolkit.Editor.Interactions
{
    /// <summary>Creates and finds game-owned variants of prefab and model assets used as props.</summary>
    public static class ClutterPlacementPrefab
    {
        internal const string OutputFolder = "Assets/Generated/Props";
        private static readonly string[] ProjectAssets = { "Assets" };

        internal static GameObject GetPreviewPrefab(GameObject source)
        {
            string path = AssetDatabase.GetAssetPath(source);
            return NeedsVariant(source, path) ? FindVariant(source, SourceLabel(path)) ?? source : source;
        }

        /// <summary>Gets the project variant to place, creating one reusable variant for the source asset when needed.</summary>
        /// <param name="source">The root GameObject of a prefab or model asset.</param>
        public static GameObject GetOrCreate(GameObject source)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            string path = AssetDatabase.GetAssetPath(source);
            if (!PrefabUtility.IsPartOfPrefabAsset(source) || AssetDatabase.LoadMainAssetAtPath(path) != source)
                throw new ArgumentException("Choose the root GameObject of a prefab or model asset.", nameof(source));
            if (!NeedsVariant(source, path)) return source;

            string label = SourceLabel(path);
            GameObject existing = FindVariant(source, label);
            if (existing != null) return existing;

            EnsureFolder("Assets", "Generated");
            EnsureFolder("Assets/Generated", "Props");
            string name = Path.GetFileNameWithoutExtension(path);
            Scene preview = EditorSceneManager.NewPreviewScene();
            string folder = null;
            bool saved = false;
            try
            {
                if (PrefabUtility.InstantiatePrefab(source, preview) is not GameObject instance)
                    throw new InvalidOperationException($"Unity could not instantiate {source.name} to create a prop variant.");

                folder = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder(OutputFolder, name));
                if (string.IsNullOrEmpty(folder))
                    throw new IOException($"Unity could not create a folder for {source.name} in {OutputFolder}.");

                string prefabPath = $"{folder}/{name}.prefab";
                if (!IsPackageAsset(path) && PrefabUtility.GetPrefabAssetType(source) == PrefabAssetType.Model)
                    LocalizeMaterials(instance, folder);
                GameObject variant = PrefabUtility.SaveAsPrefabAsset(instance, prefabPath, out bool success);
                if (!success || variant == null || PrefabUtility.GetPrefabAssetType(variant) != PrefabAssetType.Variant)
                    throw new InvalidOperationException($"Unity could not save the prop variant at {prefabPath}.");

                AssetDatabase.SetLabels(variant, new[] { label });
                saved = true;
                return variant;
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(preview);
                if (!saved && !string.IsNullOrEmpty(folder)) AssetDatabase.DeleteAsset(folder);
            }
        }

        private static bool NeedsVariant(GameObject source, string path) =>
            PrefabUtility.GetPrefabAssetType(source) is PrefabAssetType.Model or PrefabAssetType.Regular ||
            IsPackageAsset(path);

        private static bool IsPackageAsset(string path) => path.StartsWith("Packages/", StringComparison.Ordinal);

        private static string SourceLabel(string path) => "QuietStaticProp_" + AssetDatabase.AssetPathToGUID(path);

        private static GameObject FindVariant(GameObject source, string label)
        {
            foreach (string guid in AssetDatabase.FindAssets($"t:Prefab l:{label}", ProjectAssets))
            {
                var candidate = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                if (candidate != null && PrefabUtility.GetPrefabAssetType(candidate) == PrefabAssetType.Variant &&
                    PrefabUtility.GetCorrespondingObjectFromSource(candidate) == source)
                    return candidate;
            }
            return null;
        }

        private static void EnsureFolder(string parent, string name)
        {
            string path = $"{parent}/{name}";
            if (AssetDatabase.IsValidFolder(path)) return;
            if (AssetDatabase.LoadMainAssetAtPath(path) == null && !File.Exists(path))
                AssetDatabase.CreateFolder(parent, name);
            if (!AssetDatabase.IsValidFolder(path)) throw new IOException($"Unity could not create the prop folder {path}.");
        }

        private static void LocalizeMaterials(GameObject instance, string folder)
        {
            var materials = new Dictionary<Material, Material>();
            var textures = new Dictionary<Texture, Texture>();
            foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>(true))
            {
                Material[] slots = renderer.sharedMaterials;
                bool changed = false;
                for (int index = 0; index < slots.Length; index++)
                {
                    Material source = slots[index];
                    if (source == null) continue;
                    if (!materials.TryGetValue(source, out Material material))
                    {
                        material = CopyMaterial(source, folder, textures);
                        materials.Add(source, material);
                    }
                    slots[index] = material;
                    changed = true;
                }
                if (!changed) continue;

                renderer.sharedMaterials = slots;
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            }
        }

        private static Material CopyMaterial(Material source, string folder, Dictionary<Texture, Texture> textures)
        {
            var material = new Material(source) { name = source.name };
            try
            {
                if (material.isVariant) material.parent = null;
                foreach (string property in material.GetTexturePropertyNames())
                {
                    Texture original = material.GetTexture(property);
                    if (original == null) continue;
                    string path = AssetDatabase.GetAssetPath(original);
                    if (string.IsNullOrEmpty(path) || (!path.StartsWith("Assets/", StringComparison.Ordinal) &&
                        !path.StartsWith("Packages/", StringComparison.Ordinal)))
                        continue;

                    if (!textures.TryGetValue(original, out Texture copy))
                    {
                        copy = CopyTexture(original, path, folder);
                        textures.Add(original, copy);
                    }
                    material.SetTexture(property, copy);
                }

                SaveAsset(material, folder, ".mat");
                return material;
            }
            finally
            {
                if (!EditorUtility.IsPersistent(material)) Object.DestroyImmediate(material);
            }
        }

        private static Texture CopyTexture(Texture source, string sourcePath, string folder)
        {
            if (AssetDatabase.IsMainAsset(source))
            {
                string destination = AssetDatabase.GenerateUniqueAssetPath($"{folder}/{Path.GetFileName(sourcePath)}");
                if (AssetDatabase.CopyAsset(sourcePath, destination) && AssetDatabase.LoadAssetAtPath<Texture>(destination) is Texture copy)
                    return copy;
                throw new IOException($"Unity could not copy the prop texture {sourcePath}.");
            }

            Texture embedded = Object.Instantiate(source);
            embedded.name = source.name;
            try
            {
                SaveAsset(embedded, folder, ".asset");
                return embedded;
            }
            finally
            {
                if (!EditorUtility.IsPersistent(embedded)) Object.DestroyImmediate(embedded);
            }
        }

        private static void SaveAsset(Object asset, string folder, string extension)
        {
            string name = string.Join("_", asset.name.Split(Path.GetInvalidFileNameChars())).Trim();
            if (string.IsNullOrEmpty(name)) name = asset.GetType().Name;
            string path = AssetDatabase.GenerateUniqueAssetPath($"{folder}/{name}{extension}");
            AssetDatabase.CreateAsset(asset, path);
            if (AssetDatabase.GetAssetPath(asset) != path) throw new IOException($"Unity could not save {path}.");
        }
    }
}
