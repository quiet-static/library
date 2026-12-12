using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using QuietStatic.Toolkit.Editor;
using UnityEngine;

namespace QuietStatic.Toolkit.Editor.Validation
{
    /// <summary>Read-only semantic synchronization checks for authoring and generated JSON.</summary>
    public static class NarrativeSynchronization
    {
        internal const string SettingsPath = "ProjectSettings/QuietStaticNarrativeSources.json";
        internal const string InvalidSourceConfigurationCode = "QS1105";

        /// <summary>Diagnostic emitted when a generated source has no authoring counterpart.</summary>
        public const string MissingAuthoringSourceCode = "QS1101";
        /// <summary>Diagnostic emitted when the two copies have different content.</summary>
        public const string StaleGeneratedSourceCode = "QS1102";
        /// <summary>Diagnostic emitted when an authoring source is absent from the generated manifest.</summary>
        public const string MissingGeneratedSourceCode = "QS1103";
        /// <summary>Diagnostic emitted when the generated folder has an undeclared source.</summary>
        public const string OrphanGeneratedSourceCode = "QS1104";

        /// <summary>Checks the configured source mirror. Projects without mirror settings skip this check.</summary>
        public static IReadOnlyList<ValidationIssue> ScanProject() =>
            ScanProject(Path.GetFullPath(Path.Combine(Application.dataPath, "..")));

        internal static IReadOnlyList<ValidationIssue> ScanProject(string projectRoot)
        {
            string settingsFile = Path.Combine(projectRoot, SettingsPath);
            if (!File.Exists(settingsFile))
                return Array.Empty<ValidationIssue>();

            try
            {
                SourceSettings settings = JsonUtility.FromJson<SourceSettings>(File.ReadAllText(settingsFile));
                string authoringRoot = ResolveProjectFolder(projectRoot, settings?.authoringFolder);
                string generatedRoot = ResolveProjectFolder(projectRoot, settings?.generatedFolder);
                if (!Directory.Exists(authoringRoot))
                    throw new DirectoryNotFoundException($"Authoring folder '{settings.authoringFolder}' does not exist.");
                if (Path.GetRelativePath(authoringRoot, generatedRoot) == ".")
                    throw new ArgumentException("The authoring and generated folders must be distinct.");

                return ScanSources(authoringRoot, generatedRoot);
            }
            catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException)
            {
                return new[] { Issue(InvalidSourceConfigurationCode, exception.Message, SettingsPath) };
            }
        }

        private static string ResolveProjectFolder(string projectRoot, string configuredPath)
        {
            if (string.IsNullOrWhiteSpace(configuredPath) || Path.IsPathRooted(configuredPath))
                throw new ArgumentException("Set authoringFolder and generatedFolder to folders relative to the project root.");
            string folder = Path.GetFullPath(Path.Combine(projectRoot, configuredPath));
            string relative = Normalize(Path.GetRelativePath(projectRoot, folder));
            if (relative is "." or ".." || relative.StartsWith("../", StringComparison.Ordinal) || Path.IsPathRooted(relative))
                throw new ArgumentException($"Narrative source folder '{configuredPath}' must be inside the project.");
            return folder;
        }

        private static IReadOnlyList<ValidationIssue> ScanSources(string authoringRoot, string generatedRoot)
        {
            string manifestPath = Path.Combine(
                generatedRoot,
                NarrativeBatchJsonImporter.ManifestFileName);
            var issues = new List<ValidationIssue>();
            NarrativeBatchJsonImporter.Plan plan = NarrativeBatchJsonImporter.Preflight(manifestPath);
            var expected = new HashSet<string>(
                plan.Documents.Select(document => Normalize(document.RelativePath)),
                StringComparer.OrdinalIgnoreCase);
            foreach (NarrativeBatchJsonImporter.Document document in plan.Documents)
            {
                string relative = Normalize(document.RelativePath);
                string authoringPath = Path.Combine(authoringRoot, relative.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(authoringPath))
                {
                    issues.Add(Issue(
                        MissingAuthoringSourceCode,
                        $"Generated narrative source has no authoring counterpart: {relative}",
                        relative));
                    continue;
                }

                if (!SemanticJsonEquals(File.ReadAllText(authoringPath), File.ReadAllText(document.SourcePath)))
                {
                    issues.Add(Issue(
                        StaleGeneratedSourceCode,
                        $"Generated narrative source differs from authoring: {relative}",
                        relative));
                }
            }

            foreach (string sourcePath in Directory.GetFiles(authoringRoot, "*.json", SearchOption.AllDirectories))
            {
                string relative = Normalize(Path.GetRelativePath(authoringRoot, sourcePath));
                if (relative == "narrative-project.json" || expected.Contains(relative)) continue;
                issues.Add(Issue(
                    MissingGeneratedSourceCode,
                    $"Authoring narrative source is absent from the generated manifest: {relative}",
                    relative));
            }

            foreach (string generatedPath in Directory.GetFiles(generatedRoot, "*.json", SearchOption.AllDirectories))
            {
                string relative = Normalize(Path.GetRelativePath(generatedRoot, generatedPath));
                if (relative == NarrativeBatchJsonImporter.ManifestFileName || expected.Contains(relative)) continue;
                issues.Add(Issue(
                    OrphanGeneratedSourceCode,
                    $"Generated narrative source is not declared by the manifest: {relative}",
                    relative));
            }

            return ValidationIssueOrdering.Sort(issues);
        }

        /// <summary>Compares JSON while ignoring whitespace outside quoted strings.</summary>
        public static bool SemanticJsonEquals(string left, string right) =>
            string.Equals(Compact(left), Compact(right), StringComparison.Ordinal);

        private static string Compact(string json)
        {
            var result = new StringBuilder(json?.Length ?? 0);
            bool inString = false;
            bool escaped = false;
            foreach (char character in json ?? string.Empty)
            {
                if (inString)
                {
                    result.Append(character);
                    if (escaped) escaped = false;
                    else if (character == '\\') escaped = true;
                    else if (character == '"') inString = false;
                }
                else if (character == '"')
                {
                    inString = true;
                    result.Append(character);
                }
                else if (!char.IsWhiteSpace(character))
                {
                    result.Append(character);
                }
            }
            return result.ToString();
        }

        private static string Normalize(string path) => path.Replace('\\', '/');

        private static ValidationIssue Issue(string code, string message, string path) =>
            new(ValidationSeverity.Error, "Narrative Synchronization", message, null, path, code);

        [Serializable]
        private sealed class SourceSettings
        {
            public string authoringFolder = string.Empty;
            public string generatedFolder = string.Empty;
        }
    }
}
