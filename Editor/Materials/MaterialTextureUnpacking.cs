using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using SourceAssetIdentifier = UnityEditor.AssetImporter.SourceAssetIdentifier;

namespace QuietStatic.Toolkit.Editor.Materials
{
    /// <summary>Extracts embedded model textures and reconnects their editable material references.</summary>
    internal static class MaterialTextureUnpacking
    {
        private const string UndoName = "Link Unpacked Textures";

        internal static string[] GetModelPaths(IEnumerable<Material> materials)
        {
            var paths = new HashSet<string>(StringComparer.Ordinal);
            foreach (Material material in materials.Where(material => material != null))
            {
                paths.Add(AssetDatabase.GetAssetPath(material));
                foreach (string property in material.GetTexturePropertyNames())
                {
                    Texture texture = material.GetTexture(property);
                    if (texture != null)
                        paths.Add(AssetDatabase.GetAssetPath(texture));
                }
            }

            return paths.Where(path => IsProjectAsset(path) && AssetImporter.GetAtPath(path) is ModelImporter)
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToArray();
        }

        internal static TextureUnpackResult Unpack(
            IEnumerable<Material> materials, IEnumerable<string> modelPaths, string destinationFolder)
        {
            if ((!IsProjectAsset(destinationFolder) && destinationFolder != "Assets") ||
                !AssetDatabase.IsValidFolder(destinationFolder))
                throw new ArgumentException("Choose an existing destination folder under Assets.", nameof(destinationFolder));

            var result = new TextureUnpackResult();
            var jobs = new List<(string ModelPath, string Folder)>();
            var paths = new HashSet<string>(modelPaths, StringComparer.Ordinal);
            var slots = CaptureSlots(materials, paths);
            foreach (string modelPath in paths)
            {
                if (!IsProjectAsset(modelPath) || AssetImporter.GetAtPath(modelPath) is not ModelImporter ||
                    !AssetDatabase.IsOpenForEdit(modelPath) || new FileInfo(modelPath + ".meta").IsReadOnly)
                {
                    result.SkippedModels++;
                    result.Warn($"Skipped model that cannot be edited: {modelPath}");
                    continue;
                }

                string folderPath = AssetDatabase.GenerateUniqueAssetPath(
                    $"{destinationFolder}/{Path.GetFileNameWithoutExtension(modelPath)} Textures");
                string folderGuid = AssetDatabase.CreateFolder(destinationFolder, Path.GetFileName(folderPath));
                if (string.IsNullOrEmpty(folderGuid))
                {
                    result.SkippedModels++;
                    result.Warn($"Could not create a texture folder for {modelPath}.");
                    continue;
                }

                jobs.Add((modelPath, AssetDatabase.GUIDToAssetPath(folderGuid)));
            }

            if (jobs.Count == 0)
                return result;

            var extracted = new HashSet<string>(StringComparer.Ordinal);
            using (new AssetDatabase.AssetEditingScope())
            {
                foreach (var job in jobs)
                {
                    try
                    {
                        if (AssetImporter.GetAtPath(job.ModelPath) is ModelImporter importer &&
                            importer.ExtractTextures(job.Folder))
                            extracted.Add(job.ModelPath);
                    }
                    catch (Exception error)
                    {
                        result.Warn($"Could not unpack {job.ModelPath}: {error.Message}");
                    }
                }
            }
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            var texturesByModel = new Dictionary<string, Dictionary<SourceAssetIdentifier, Texture>>(StringComparer.Ordinal);
            foreach (var job in jobs)
            {
                try
                {
                    if (AssetImporter.GetAtPath(job.ModelPath) is not ModelImporter importer)
                    {
                        result.SkippedModels++;
                        result.Warn($"Model importer is unavailable for {job.ModelPath}.");
                        continue;
                    }

                    var textures = ResolveModelTextures(importer, job.Folder, extracted.Contains(job.ModelPath), result);
                    texturesByModel.Add(job.ModelPath, textures);
                }
                catch (Exception error)
                {
                    result.SkippedModels++;
                    result.Warn($"Could not reconnect {job.ModelPath}: {error.Message}");
                }
                finally
                {
                    if (Directory.Exists(job.Folder) && !Directory.EnumerateFileSystemEntries(job.Folder).Any())
                        AssetDatabase.DeleteAsset(job.Folder);
                }
            }

            result.MaterialsUpdated = LinkMaterialTextures(slots, texturesByModel);
            return result;
        }

        private static Dictionary<SourceAssetIdentifier, Texture> ResolveModelTextures(
            ModelImporter importer, string folder, bool extracted, TextureUnpackResult result)
        {
            var textures = importer.GetExternalObjectMap()
                .Where(entry => entry.Value is Texture)
                .ToDictionary(entry => entry.Key, entry => (Texture)entry.Value);
            Texture[] imported = AssetDatabase.FindAssets("t:Texture", new[] { folder })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Select(AssetDatabase.LoadAssetAtPath<Texture>)
                .Where(texture => texture != null)
                .ToArray();

            if (!extracted || imported.Length == 0)
            {
                result.SkippedModels++;
                result.TexturesCreated += imported.Length;
                if (imported.Length > 0)
                    result.Warn($"Unity did not finish unpacking {importer.assetPath}. Review the textures in {folder}.");
                return textures;
            }

            bool remapped = false;
            foreach (var group in imported.GroupBy(texture => new SourceAssetIdentifier(texture)))
            {
                if (textures.ContainsKey(group.Key))
                {
                    foreach (Texture duplicate in group)
                    {
                        string path = AssetDatabase.GetAssetPath(duplicate);
                        if (!AssetDatabase.DeleteAsset(path))
                        {
                            result.TexturesCreated++;
                            result.Warn($"Kept duplicate output at {path}; the previous remap is still in use.");
                        }
                    }
                    continue;
                }

                if (group.Count() > 1)
                {
                    result.TexturesCreated += group.Count();
                    result.Warn($"Multiple textures named {group.Key.name} were unpacked from {importer.assetPath}. Assign them manually.");
                    continue;
                }

                Texture texture = group.Single();
                result.TexturesCreated++;
                importer.AddRemap(group.Key, texture);
                textures.Add(group.Key, texture);
                remapped = true;
            }

            if (remapped)
            {
                importer.SaveAndReimport();
                result.ModelsRemapped++;
            }
            else
            {
                result.SkippedModels++;
            }

            return textures;
        }

        // Keep identifiers rather than imported Unity objects, which can be replaced during the model reimport.
        private static IEnumerable<(string MaterialPath, string Property, string ModelPath, SourceAssetIdentifier Source)> CaptureSlots(
            IEnumerable<Material> materials, HashSet<string> modelPaths)
        {
            var slots = new List<(string, string, string, SourceAssetIdentifier)>();
            foreach (Material material in materials.Where(MaterialBatchEditing.IsEditable).Distinct())
            {
                string materialPath = AssetDatabase.GetAssetPath(material);
                foreach (string property in material.GetTexturePropertyNames())
                {
                    Texture texture = material.GetTexture(property);
                    if (texture == null)
                        continue;

                    string modelPath = AssetDatabase.GetAssetPath(texture);
                    if (modelPaths.Contains(modelPath))
                        slots.Add((materialPath, property, modelPath, new SourceAssetIdentifier(texture)));
                }
            }

            return slots;
        }

        private static int LinkMaterialTextures(
            IEnumerable<(string MaterialPath, string Property, string ModelPath, SourceAssetIdentifier Source)> slots,
            Dictionary<string, Dictionary<SourceAssetIdentifier, Texture>> texturesByModel)
        {
            var updated = new HashSet<Material>();
            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(UndoName);
            foreach (var materialSlots in slots.GroupBy(slot => slot.MaterialPath))
            {
                Material material = AssetDatabase.LoadAssetAtPath<Material>(materialSlots.Key);
                if (!MaterialBatchEditing.IsEditable(material))
                    continue;

                foreach (var slot in materialSlots)
                {
                    if (!texturesByModel.TryGetValue(slot.ModelPath, out var textures) ||
                        !textures.TryGetValue(slot.Source, out Texture replacement) || replacement == null ||
                        !material.HasProperty(slot.Property) || material.IsPropertyLockedByAncestor(slot.Property) ||
                        material.GetTexture(slot.Property) == replacement)
                        continue;

                    if (updated.Add(material))
                        Undo.RecordObject(material, UndoName);
                    material.SetTexture(slot.Property, replacement);
                }
            }

            foreach (Material material in updated)
            {
                EditorUtility.SetDirty(material);
                AssetDatabase.SaveAssetIfDirty(material);
            }
            Undo.CollapseUndoOperations(undoGroup);
            return updated.Count;
        }

        private static bool IsProjectAsset(string path) =>
            path?.StartsWith("Assets/", StringComparison.Ordinal) == true;
    }

    internal sealed class TextureUnpackResult
    {
        private readonly List<string> warnings = new();

        internal int TexturesCreated { get; set; }
        internal int ModelsRemapped { get; set; }
        internal int MaterialsUpdated { get; set; }
        internal int SkippedModels { get; set; }
        internal IReadOnlyList<string> Warnings => warnings;

        internal void Warn(string message) => warnings.Add(message);
    }
}
