using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using QuietStatic.Toolkit.Dialogue;
using QuietStatic.Toolkit.Flags;
using UnityEditor;
using UnityEngine;

namespace QuietStatic.Toolkit.Editor.Dialogue
{
    /// <summary>Imports validated, ID-linked JSON into the existing index-linked DialogueTree asset.</summary>
    public static class DialogueJsonImporter
    {
        private const int SupportedSchemaVersion = 1;
        private const string DefaultOutputFolder = "Assets/Generated/Dialogue";
        private const string MissingNext = "\u0001missing\u0001";

        [Serializable]
        private sealed class Document
        {
            public int schemaVersion;
            public string treeId;
            public string unityAssetPath;
            public string flagCatalog;
            public string startNode;
            public Node[] nodes;
        }

        [Serializable]
        private sealed class Node
        {
            public string id;
            public string speaker;
            public string text;
            public string[] presentationTags;
            public string next = MissingNext;
            public string[] flagsToSetOnEnter;
            public Choice[] choices;
        }

        [Serializable]
        private sealed class Choice
        {
            public string text;
            public string next = MissingNext;
            public string[] flagsToSet;
            public Condition condition;
        }

        [Serializable]
        private sealed class Condition
        {
            public string mode;
            public string[] flags;
            public FlagComparison[] comparisons;
        }

        /// <summary>Returns whether the current selection is an importable JSON text asset.</summary>
        [MenuItem(QuietStaticMenuPaths.AssetImport + "Dialogue", true)]
        private static bool CanImportSelected() =>
            Selection.activeObject is TextAsset && AssetDatabase.GetAssetPath(Selection.activeObject)
                .EndsWith(".json", StringComparison.OrdinalIgnoreCase);

        /// <summary>Imports the selected JSON into the default generated asset folder.</summary>
        [MenuItem(QuietStaticMenuPaths.AssetImport + "Dialogue")]
        private static void ImportSelected()
        {
            try
            {
                DialogueTree tree = Import((TextAsset)Selection.activeObject, DefaultOutputFolder);
                Selection.activeObject = tree;
                EditorGUIUtility.PingObject(tree);
                GameLogger.Log(nameof(DialogueJsonImporter), tree,
                    $"Imported dialogue JSON to {AssetDatabase.GetAssetPath(tree)}.");
            }
            catch (Exception exception)
            {
                GameLogger.Error(nameof(DialogueJsonImporter), Selection.activeObject,
                    $"Dialogue import failed: {exception.Message}");
            }
        }

        /// <summary>Chooses and imports one dialogue JSON, including sources outside Assets.</summary>
        [MenuItem(QuietStaticMenuPaths.ImportDialogue, false, 60)]
        public static void ImportWithFilePanel()
        {
            try
            {
                DialogueTree tree = ChooseAndImport();
                if (tree == null) return;
                Selection.activeObject = tree;
                EditorGUIUtility.PingObject(tree);
            }
            catch (Exception exception)
            {
                Debug.LogError($"Dialogue import failed: {exception.Message}");
            }
        }

        internal static DialogueTree ChooseAndImport()
        {
            string path = EditorUtility.OpenFilePanel("Import Dialogue JSON", "", "json");
            return string.IsNullOrEmpty(path) ? null : ImportFile(path);
        }

        /// <summary>
        /// Imports one saved JSON file directly. Explicit unityAssetPath takes precedence
        /// over the output folder. Reimport preserves the existing asset identity.
        /// Linked flag catalogs are not imported; use the batch importer for catalog changes.
        /// </summary>
        public static DialogueTree ImportFile(string path, string outputFolder = DefaultOutputFolder)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("A dialogue JSON path is required.", nameof(path));
            string fullPath = Path.GetFullPath(path);
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string sourcePath = Path.GetRelativePath(projectRoot, fullPath).Replace('\\', '/');
            return ImportJson(File.ReadAllText(fullPath), sourcePath, outputFolder);
        }

        /// <summary>Validates and imports a JSON TextAsset, updating an existing generated asset in place.</summary>
        /// <param name="source">JSON source asset.</param>
        /// <param name="outputFolder">Project-relative Assets folder for generated DialogueTree assets.</param>
        /// <returns>The created or updated DialogueTree.</returns>
        /// <exception cref="ArgumentException">Thrown when input, output, or dialogue data is invalid.</exception>
        public static DialogueTree Import(TextAsset source, string outputFolder = DefaultOutputFolder)
        {
            if (source == null)
                throw new ArgumentNullException(nameof(source));
            return ImportJson(source.text, AssetDatabase.GetAssetPath(source), outputFolder);
        }

        /// <summary>Reimports the recorded source into the same generated asset, including after an asset move.</summary>
        /// <param name="tree">A saved tree created by a JSON import.</param>
        /// <returns>The updated tree with its existing asset GUID.</returns>
        /// <exception cref="ArgumentException">Thrown when the tree or source is invalid or the source targets a different asset.</exception>
        /// <exception cref="FileNotFoundException">Thrown when the recorded source cannot be found.</exception>
        public static DialogueTree ReimportSource(DialogueTree tree)
        {
            string assetPath = NarrativeJsonPathUtility.GetUnityAssetPath(tree);
            if (string.IsNullOrEmpty(assetPath) || !tree.GeneratedFromJson ||
                AssetDatabase.LoadMainAssetAtPath(assetPath) != tree || string.IsNullOrWhiteSpace(tree.SourceJsonPath))
                throw new ArgumentException("A saved, generated DialogueTree with a recorded source is required.", nameof(tree));

            string sourcePath = tree.SourceJsonPath;
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string fullPath = Path.GetFullPath(sourcePath, projectRoot);
            // Package-relative TextAsset paths can be virtual. Resolve those through Unity if they have no file at the project path.
            string json = File.Exists(fullPath) ? File.ReadAllText(fullPath) : null;
            if (json == null && sourcePath.StartsWith("Packages/", StringComparison.Ordinal))
                json = AssetDatabase.LoadAssetAtPath<TextAsset>(sourcePath)?.text;
            if (json == null)
                throw new FileNotFoundException($"The dialogue source could not be found: {sourcePath}", fullPath);
            return ImportJson(json, sourcePath, DefaultOutputFolder, assetPath);
        }

        private static DialogueTree ImportJson(string json, string sourcePath, string outputFolder, string reimportPath = null)
        {
            if (!NarrativeJsonPathUtility.IsCanonicalAssetFolder(outputFolder))
                throw new ArgumentException("Output folder must be a project-relative path under Assets.", nameof(outputFolder));

            Document document = ParseAndValidate(json, sourcePath);

            Dictionary<string, int> indexes = document.nodes
                .Select((node, index) => new { node.id, index })
                .ToDictionary(pair => pair.id, pair => pair.index, StringComparer.Ordinal);
            DialogueTree.Node[] nodes = document.nodes.Select(node => new DialogueTree.Node
            {
                id = node.id,
                speaker = node.speaker,
                line = node.text,
                presentationTags = node.presentationTags ?? Array.Empty<string>(),
                nextNodeIndex = ResolveNextIndex(node.next, indexes),
                flagsToSetOnEnter = node.flagsToSetOnEnter ?? Array.Empty<string>(),
                choices = (node.choices ?? Array.Empty<Choice>()).Select(choice => new DialogueTree.Choice
                {
                    text = choice.text,
                    nextNodeIndex = string.IsNullOrEmpty(choice.next) ? -1 : indexes[choice.next],
                    flagsToSet = choice.flagsToSet ?? Array.Empty<string>(),
                    availabilityRequirement = CreateRequirement(choice.condition)
                }).ToArray()
            }).ToArray();

            string safeName = MakeSafeFileName(document.treeId);
            if (reimportPath != null && document.unityAssetPath != null &&
                !string.Equals(reimportPath, document.unityAssetPath, StringComparison.Ordinal))
                throw new ArgumentException($"Source '{sourcePath}' targets '{document.unityAssetPath}', not this tree at '{reimportPath}'.");
            string assetPath = reimportPath ?? document.unityAssetPath ??
                               $"{outputFolder.TrimEnd('/')}/{safeName}.asset";
            var targetErrors = new List<string>();
            NarrativeJsonPathUtility.ValidateUnityAssetPath(
                assetPath,
                typeof(DialogueTree),
                "Dialogue import target",
                targetErrors);
            if (targetErrors.Count > 0)
                throw new ArgumentException(string.Join(Environment.NewLine, targetErrors));
            NarrativeJsonPathUtility.EnsureAssetFolderForPath(assetPath);
            UnityEngine.Object existing = AssetDatabase.LoadMainAssetAtPath(assetPath);
            if (existing != null && existing is not DialogueTree)
                throw new ArgumentException(
                    $"Cannot import DialogueTree to '{assetPath}' because it contains {existing.GetType().Name}.");
            DialogueTree tree = AssetDatabase.LoadAssetAtPath<DialogueTree>(assetPath);
            bool created = tree == null;
            if (created)
            {
                tree = ScriptableObject.CreateInstance<DialogueTree>();
                AssetDatabase.CreateAsset(tree, assetPath);
            }
            else
            {
                Undo.RegisterCompleteObjectUndo(tree, "Import Dialogue JSON");
            }

            try
            {
                using var serialized = new SerializedObject(tree);
                serialized.FindProperty("nodes").arraySize = nodes.Length;
                for (int i = 0; i < nodes.Length; i++)
                    WriteNode(serialized.FindProperty("nodes").GetArrayElementAtIndex(i), nodes[i]);
                serialized.FindProperty("startNodeIndex").intValue = indexes[document.startNode];
                serialized.FindProperty("generatedFromJson").boolValue = true;
                serialized.FindProperty("sourceJsonPath").stringValue = sourcePath;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(tree);
                AssetDatabase.SaveAssets();
                return tree;
            }
            catch
            {
                if (created)
                    AssetDatabase.DeleteAsset(assetPath);
                throw;
            }
        }

        /// <summary>Fully validates dialogue JSON without creating or changing assets.</summary>
        /// <param name="json">Dialogue authoring JSON.</param>
        /// <param name="sourcePath">Path or label included in validation messages.</param>
        public static void ValidateJson(string json, string sourcePath = "<input>") =>
            ParseAndValidate(json, sourcePath);

        private static Document ParseAndValidate(string json, string sourcePath)
        {
            if (json == null)
                throw new ArgumentNullException(nameof(json));
            sourcePath = string.IsNullOrWhiteSpace(sourcePath) ? "<input>" : sourcePath;
            Document document;
            try
            {
                document = JsonUtility.FromJson<Document>(json);
            }
            catch (Exception exception)
            {
                throw new ArgumentException(
                    $"{sourcePath}: invalid JSON: {exception.Message}",
                    exception);
            }

            List<string> errors = Validate(document, sourcePath);
            if (errors.Count > 0)
                throw new ArgumentException(string.Join(Environment.NewLine, errors));
            return document;
        }

        private static List<string> Validate(Document document, string sourcePath)
        {
            var errors = new List<string>();
            if (document == null)
            {
                errors.Add($"{sourcePath}: top-level value must be an object.");
                return errors;
            }
            if (document.schemaVersion != SupportedSchemaVersion)
                errors.Add($"{sourcePath}: schemaVersion must be {SupportedSchemaVersion}.");
            if (string.IsNullOrWhiteSpace(document.treeId))
                errors.Add($"{sourcePath}: treeId must be a non-empty string.");
            else if (!string.Equals(document.treeId, document.treeId.Trim(), StringComparison.Ordinal))
                errors.Add($"{sourcePath}: treeId must not have surrounding whitespace.");
            NarrativeJsonPathUtility.ValidateUnityAssetPath(
                document.unityAssetPath,
                typeof(DialogueTree),
                $"{sourcePath}: unityAssetPath",
                errors);
            if (string.IsNullOrWhiteSpace(document.startNode))
                errors.Add($"{sourcePath}: startNode must be a non-empty string.");
            if (document.nodes == null || document.nodes.Length == 0)
            {
                errors.Add($"{sourcePath}: nodes must be a non-empty array.");
                return errors;
            }

            var ids = new HashSet<string>(StringComparer.Ordinal);
            for (int nodeIndex = 0; nodeIndex < document.nodes.Length; nodeIndex++)
            {
                Node node = document.nodes[nodeIndex];
                string at = $"{sourcePath}: node[{nodeIndex}]";
                if (node == null) { errors.Add($"{at} must be an object."); continue; }
                if (string.IsNullOrWhiteSpace(node.id)) errors.Add($"{at}.id must be non-empty.");
                else
                {
                    if (!string.Equals(node.id, node.id.Trim(), StringComparison.Ordinal)) errors.Add($"{at}.id must not have surrounding whitespace.");
                    if (!ids.Add(node.id.Trim())) errors.Add($"{at}.id duplicates '{node.id.Trim()}'.");
                }
                if (node.speaker == null) errors.Add($"{at}.speaker is required.");
                if (node.text == null) errors.Add($"{at}.text is required.");
                ValidateStrings(node.presentationTags, $"{at}.presentationTags", errors);
                ValidateStrings(node.flagsToSetOnEnter, $"{at}.flagsToSetOnEnter", errors);
                for (int choiceIndex = 0; choiceIndex < (node.choices?.Length ?? 0); choiceIndex++)
                {
                    Choice choice = node.choices[choiceIndex];
                    string choiceAt = $"{at}.choice[{choiceIndex}]";
                    if (choice == null) { errors.Add($"{choiceAt} must be an object."); continue; }
                    if (string.IsNullOrWhiteSpace(choice.text)) errors.Add($"{choiceAt}.text must be non-empty.");
                    if (choice.next == MissingNext) errors.Add($"{choiceAt}.next is required; use null to end.");
                    ValidateStrings(choice.flagsToSet, $"{choiceAt}.flagsToSet", errors);
                    ValidateCondition(choice.condition, $"{choiceAt}.condition", errors);
                }
            }
            if (!string.IsNullOrWhiteSpace(document.startNode) && !ids.Contains(document.startNode))
                errors.Add($"{sourcePath}: startNode references nonexistent node '{document.startNode}'.");
            for (int nodeIndex = 0; nodeIndex < document.nodes.Length; nodeIndex++)
            {
                Node node = document.nodes[nodeIndex];
                if (node == null) continue;
                if (node.next != MissingNext && !string.IsNullOrEmpty(node.next) && !ids.Contains(node.next))
                    errors.Add($"{sourcePath}: node[{nodeIndex}].next references nonexistent node '{node.next}'.");
                for (int choiceIndex = 0; choiceIndex < (node.choices?.Length ?? 0); choiceIndex++)
                {
                    string next = node.choices[choiceIndex]?.next;
                    if (!string.IsNullOrEmpty(next) && next != MissingNext && !ids.Contains(next))
                        errors.Add($"{sourcePath}: node[{nodeIndex}].choice[{choiceIndex}].next references nonexistent node '{next}'.");
                }
            }
            return errors;
        }

        private static void ValidateStrings(string[] values, string at, ICollection<string> errors)
        {
            if (values == null) return;
            if (values.Any(string.IsNullOrWhiteSpace))
                errors.Add($"{at} must contain only non-empty strings.");
            if (values.Any(value => value != null && !string.Equals(value, value.Trim(), StringComparison.Ordinal)))
                errors.Add($"{at} must not contain surrounding whitespace.");
            if (values.Where(value => value != null).Select(value => value.Trim()).Distinct(StringComparer.Ordinal).Count() != values.Length)
                errors.Add($"{at} must not contain duplicate IDs.");
        }

        private static int ResolveNextIndex(
            string next,
            IReadOnlyDictionary<string, int> indexes) =>
            string.IsNullOrEmpty(next) || next == MissingNext ? -1 : indexes[next];

        private static void WriteNode(SerializedProperty target, DialogueTree.Node node)
        {
            target.FindPropertyRelative("id").stringValue = node.id;
            target.FindPropertyRelative("speaker").stringValue = node.speaker;
            WriteStrings(target.FindPropertyRelative("presentationTags"), node.presentationTags);
            target.FindPropertyRelative("line").stringValue = node.line;
            target.FindPropertyRelative("nextNodeIndex").intValue = node.nextNodeIndex;
            WriteStrings(target.FindPropertyRelative("flagsToSetOnEnter"), node.flagsToSetOnEnter);
            SerializedProperty choices = target.FindPropertyRelative("choices");
            choices.arraySize = node.choices.Length;
            for (int index = 0; index < node.choices.Length; index++)
            {
                SerializedProperty choice = choices.GetArrayElementAtIndex(index);
                choice.FindPropertyRelative("text").stringValue = node.choices[index].text;
                choice.FindPropertyRelative("nextNodeIndex").intValue = node.choices[index].nextNodeIndex;
                WriteStrings(choice.FindPropertyRelative("flagsToSet"), node.choices[index].flagsToSet);
                WriteRequirement(
                    choice.FindPropertyRelative("availabilityRequirement"),
                    node.choices[index].availabilityRequirement);
            }
        }

        private static void WriteStrings(SerializedProperty target, string[] values)
        {
            target.arraySize = values.Length;
            for (int index = 0; index < values.Length; index++)
                target.GetArrayElementAtIndex(index).stringValue = values[index];
        }

        private static FlagRequirement CreateRequirement(Condition condition)
        {
            if (condition == null)
                return new FlagRequirement();
            Enum.TryParse(condition.mode, true, out FlagRequirementMode mode);
            return new FlagRequirement(mode, condition.flags, condition.comparisons);
        }

        private static void ValidateCondition(
            Condition condition,
            string at,
            ICollection<string> errors)
        {
            FlagComparisonSerialization.Validate(condition?.comparisons, at, errors);
            if (condition == null ||
                (string.IsNullOrWhiteSpace(condition.mode) &&
                 (condition.flags == null || condition.flags.Length == 0)))
                return;
            if (string.IsNullOrWhiteSpace(condition.mode) ||
                !Enum.TryParse(condition.mode, true, out FlagRequirementMode mode) ||
                !Enum.IsDefined(typeof(FlagRequirementMode), mode))
            {
                errors.Add($"{at}.mode must be None, All, Any, NotAll, or NotAny.");
                return;
            }
            ValidateStrings(condition.flags, $"{at}.flags", errors);
            if (mode != FlagRequirementMode.None &&
                (condition.flags == null || condition.flags.Length == 0))
                errors.Add($"{at}.flags must contain at least one flag for mode {mode}.");
        }

        private static void WriteRequirement(
            SerializedProperty target,
            FlagRequirement requirement)
        {
            SerializedObjectBox box = new(requirement);
            target.FindPropertyRelative("mode").enumValueIndex = (int)box.Mode;
            WriteStrings(target.FindPropertyRelative("flags"), box.Flags);
            FlagComparisonSerialization.Write(target.FindPropertyRelative("comparisons"), requirement?.Comparisons);
        }

        private readonly struct SerializedObjectBox
        {
            public SerializedObjectBox(FlagRequirement requirement)
            {
                Mode = requirement?.Mode ?? FlagRequirementMode.None;
                Flags = requirement?.Flags.ToArray() ?? Array.Empty<string>();
            }
            public FlagRequirementMode Mode { get; }
            public string[] Flags { get; }
        }

        private static string MakeSafeFileName(string value)
        {
            foreach (char invalid in Path.GetInvalidFileNameChars())
                value = value.Replace(invalid, '_');
            return value.Trim();
        }
    }
}
