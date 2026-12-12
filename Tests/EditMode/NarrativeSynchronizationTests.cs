using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using QuietStatic.Toolkit.Editor;
using QuietStatic.Toolkit.Editor.Validation;

namespace QuietStatic.Tests.EditMode
{
    public sealed class NarrativeSynchronizationTests
    {
        private string projectRoot;

        [SetUp]
        public void MakeProjectFolder() =>
            projectRoot = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;

        [TearDown]
        public void RemoveProjectFolder() => Directory.Delete(projectRoot, recursive: true);

        [Test]
        public void ScanProject_WithoutSettings_SkipsMirrorChecks()
        {
            Assert.That(NarrativeSynchronization.ScanProject(projectRoot), Is.Empty);
        }

        [Test]
        public void ScanProject_WithProjectRelativeFolders_ReportsStaleSource()
        {
            Write(NarrativeSynchronization.SettingsPath,
                "{\"authoringFolder\":\"Story\",\"generatedFolder\":\"Assets/StoryImport\"}");
            Write("Assets/StoryImport/" + NarrativeBatchJsonImporter.ManifestFileName,
                "{\"schemaVersion\":1,\"documents\":[{\"kind\":\"dialogue\",\"path\":\"greeting.json\"}]}");
            const string greeting = "{\"schemaVersion\":1,\"treeId\":\"greeting\",\"startNode\":\"start\",\"nodes\":[{\"id\":\"start\",\"speaker\":\"Narrator\",\"text\":\"Hello\",\"choices\":[]}]}";
            Write("Assets/StoryImport/greeting.json", greeting);
            Write("Story/greeting.json", greeting.Replace("Hello", "Goodbye"));

            Assert.That(NarrativeSynchronization.ScanProject(projectRoot).Select(issue => issue.Code),
                Is.EqualTo(new[] { NarrativeSynchronization.StaleGeneratedSourceCode }));
        }

        [Test]
        public void ScanProject_WithFolderOutsideProject_ReportsInvalidConfiguration()
        {
            Write(NarrativeSynchronization.SettingsPath,
                "{\"authoringFolder\":\"../OtherProject\",\"generatedFolder\":\"Assets/StoryImport\"}");

            Assert.That(NarrativeSynchronization.ScanProject(projectRoot).Select(issue => issue.Code),
                Is.EqualTo(new[] { NarrativeSynchronization.InvalidSourceConfigurationCode }));
        }

        private void Write(string relativePath, string content)
        {
            string path = Path.Combine(projectRoot, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, content);
        }

        [Test]
        public void SemanticJsonEquals_IgnoresFormatting()
        {
            Assert.That(
                NarrativeSynchronization.SemanticJsonEquals(
                    "{\n  \"id\": \"a b\", \"value\": 2\n}",
                    "{\"id\":\"a b\",\"value\":2}"),
                Is.True);
        }

        [Test]
        public void SemanticJsonEquals_DetectsContentChange()
        {
            Assert.That(
                NarrativeSynchronization.SemanticJsonEquals(
                    "{\"value\":2}",
                    "{\"value\":3}"),
                Is.False);
        }
    }
}
