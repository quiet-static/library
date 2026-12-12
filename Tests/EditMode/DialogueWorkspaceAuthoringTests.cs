using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using QuietStatic.Toolkit.Dialogue;
using QuietStatic.Toolkit.Editor.Dialogue;
using QuietStatic.Toolkit.Flags;
using UnityEditor;
using UnityEngine;

namespace QuietStatic.Tests.EditMode
{
    public sealed class DialogueWorkspaceAuthoringTests
    {
        private string assetFolder;
        private string sourceFile;

        [SetUp]
        public void SetUp()
        {
            string suffix = Guid.NewGuid().ToString("N");
            string folderName = "DialogueWorkspaceTest-" + suffix;
            AssetDatabase.CreateFolder("Assets", folderName);
            assetFolder = "Assets/" + folderName;
            sourceFile = Path.Combine(Path.GetTempPath(), folderName + ".json");
        }

        [TearDown]
        public void TearDown()
        {
            AssetDatabase.DeleteAsset(assetFolder);
            File.Delete(sourceFile);
        }

        [Test]
        public void ReimportSourceUpdatesMovedAssetInPlace()
        {
            File.WriteAllText(sourceFile, DialogueJson("First line"));
            DialogueTree tree = DialogueJsonImporter.ImportFile(sourceFile, assetFolder);
            string original = AssetDatabase.GetAssetPath(tree);
            string guid = AssetDatabase.AssetPathToGUID(original);
            string moved = assetFolder + "/Renamed.asset";
            Assert.That(AssetDatabase.MoveAsset(original, moved), Is.Empty);

            File.WriteAllText(sourceFile, DialogueJson("Updated line"));
            DialogueTree refreshed = DialogueJsonImporter.ReimportSource(tree);

            Assert.That(refreshed, Is.SameAs(tree));
            Assert.That(refreshed.Nodes[0].line, Is.EqualTo("Updated line"));
            Assert.That(AssetDatabase.AssetPathToGUID(moved), Is.EqualTo(guid));
            Assert.That(AssetDatabase.LoadAssetAtPath<DialogueTree>(original), Is.Null);
        }

        [Test]
        public void ReimportSourceRejectsDifferentExplicitDestinationWithoutWriting()
        {
            File.WriteAllText(sourceFile, DialogueJson("First line"));
            DialogueTree tree = DialogueJsonImporter.ImportFile(sourceFile, assetFolder);
            string other = assetFolder + "/Other.asset";
            File.WriteAllText(sourceFile, DialogueJson("Updated line", other));

            Assert.That(() => DialogueJsonImporter.ReimportSource(tree), Throws.ArgumentException);
            Assert.That(tree.Nodes[0].line, Is.EqualTo("First line"));
            Assert.That(AssetDatabase.LoadAssetAtPath<DialogueTree>(other), Is.Null);
        }

        [Test]
        public void PortableExportOmitsTargetAndCanCreateAnIndependentAsset()
        {
            File.WriteAllText(sourceFile, DialogueJson("Portable line"));
            DialogueTree original = DialogueJsonImporter.ImportFile(sourceFile, assetFolder);
            Assert.That(DialogueJsonExporter.BuildJson(original), Does.Contain("unityAssetPath"));

            string json = DialogueJsonExporter.BuildPortableJson(original, "copy");
            Assert.That(json, Does.Not.Contain("unityAssetPath"));
            File.WriteAllText(sourceFile, json);
            DialogueTree copy = DialogueJsonImporter.ImportFile(sourceFile, assetFolder);

            Assert.That(copy, Is.Not.SameAs(original));
            Assert.That(copy.Nodes[0].line, Is.EqualTo("Portable line"));
            Assert.That(copy.Nodes[0].choices[0].nextNodeIndex, Is.EqualTo(-1));
        }

        [Test]
        public void PortableExportPreservesAuthoredTextAndIdsThatMatchItsJsonMarker()
        {
            const string marker = "__QUIET_STATIC_JSON_NULL_TARGET_C8D7B38E__";
            File.WriteAllText(sourceFile, DialogueJson(marker).Replace("\"start\"", $"\"{marker}\""));
            DialogueTree original = DialogueJsonImporter.ImportFile(sourceFile, assetFolder);
            original.Nodes[0].nextNodeIndex = 0;

            string json = DialogueJsonExporter.BuildPortableJson(original, "copy");
            File.WriteAllText(sourceFile, json);
            DialogueTree copy = DialogueJsonImporter.ImportFile(sourceFile, assetFolder);

            Assert.That(copy.Nodes[0].id, Is.EqualTo(marker));
            Assert.That(copy.Nodes[0].line, Is.EqualTo(marker));
            Assert.That(copy.Nodes[0].nextNodeIndex, Is.Zero);
            Assert.That(copy.Nodes[0].choices[0].nextNodeIndex, Is.EqualTo(-1));
        }

        [Test]
        public void AssetAnalysisIncludesChoiceRequirementsAndReportsInvalidConditions()
        {
            AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<FlagDatabase>(), assetFolder + "/Flags.asset");
            File.WriteAllText(sourceFile, DialogueJson("A question"));
            DialogueTree tree = DialogueJsonImporter.ImportFile(sourceFile, assetFolder);
            DialogueTree.Choice choice = tree.Nodes[0].choices[0];
            choice.availabilityRequirement = new FlagRequirement(FlagRequirementMode.All,
                new[] { "missing-condition-flag" }, new[]
                {
                    new FlagComparison
                    {
                        flagId = "missing-typed-flag",
                        comparison = FlagComparisonOperator.Greater,
                        expected = FlagValue.From("numeric order is invalid for a string")
                    }
                });

            DialogueAssetReport report = DialogueAnalysis.Analyze(tree);
            Assert.That(report.Nodes.Single().Flags, Does.Contain("missing-condition-flag"));
            Assert.That(report.Nodes.Single().Flags, Does.Contain("missing-typed-flag"));
            Assert.That(report.Issues.Select(issue => issue.Message), Has.Some.Contains("missing-condition-flag"));
            Assert.That(report.Issues.Select(issue => issue.Message), Has.Some.Contains("missing-typed-flag"));
            Assert.That(report.Issues.Select(issue => issue.Message), Has.Some.Contains("invalid typed comparison"));
        }

        private static string DialogueJson(string line, string path = null) =>
            "{\"schemaVersion\":1,\"treeId\":\"original\",\"startNode\":\"start\"," +
            (path == null ? string.Empty : $"\"unityAssetPath\":\"{path}\",") +
            $"\"nodes\":[{{\"id\":\"start\",\"speaker\":\"Narrator\",\"text\":\"{line}\"," +
            "\"choices\":[{\"text\":\"Finish\",\"next\":null}]}]}";
    }
}
