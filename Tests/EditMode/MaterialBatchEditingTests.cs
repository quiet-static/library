using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using QuietStatic.Toolkit.Editor.Materials;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace QuietStatic.Tests.EditMode
{
    public sealed class MaterialBatchEditingTests
    {
        private string folder;
        private SceneSetup[] previousScenes;

        [SetUp]
        public void SetUp()
        {
            previousScenes = null;
            folder = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder(
                "Assets", "__MaterialBatchTests_" + Guid.NewGuid().ToString("N")));
        }

        [TearDown]
        public void TearDown()
        {
            if (previousScenes != null)
            {
                if (previousScenes.Length > 0 && previousScenes.All(scene => !string.IsNullOrEmpty(scene.path)))
                    EditorSceneManager.RestoreSceneManagerSetup(previousScenes);
                else
                    EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
            if (!string.IsNullOrEmpty(folder)) AssetDatabase.DeleteAsset(folder);
        }

        [Test]
        public void ShaderAndMaterialsAndPropManagementHaveDedicatedMenuEntries()
        {
            string[] paths = TypeCache.GetMethodsWithAttribute<MenuItem>()
                .Where(method => method.DeclaringType?.Assembly == typeof(MaterialBatchEditing).Assembly)
                .SelectMany(method => method.GetCustomAttributes<MenuItem>())
                .Where(menu => !menu.validate)
                .Select(menu => menu.menuItem)
                .ToArray();

            CollectionAssert.IsSubsetOf(new[]
            {
                "Quiet Static/Authoring/Props/Prop Management",
                "Quiet Static/Utilities/Shader & Materials",
            }, paths);
        }

        [Test]
        public void ActiveSceneIncludesInactiveHierarchyAndSkyboxWithoutPullingOtherScenes()
        {
            Shader shader = Shader.Find("Unlit/Color");
            Material inScene = CreateMaterial(shader, "Shared");
            Material inOtherScene = CreateMaterial(shader, "Other scene");
            Material unused = CreateMaterial(shader, "Unused project material");
            Material skybox = CreateMaterial(Shader.Find("Skybox/Procedural"), "Scene skybox");

            previousScenes = EditorSceneManager.GetSceneManagerSetup();
            Scene otherScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AddRenderer(otherScene, inOtherScene, true);
            Assert.That(EditorSceneManager.SaveScene(otherScene, folder + "/Other.unity"), Is.True);
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            AddRenderer(scene, inScene, false);
            AddRenderer(scene, inScene, true);
            RenderSettings.skybox = skybox;

            Material[] sceneMaterials = MaterialBatchEditing.CollectSceneMaterials(scene);
            Assert.That(sceneMaterials, Is.Unique);
            Assert.That(sceneMaterials, Has.Member(inScene));
            Assert.That(sceneMaterials, Has.Member(skybox));
            Assert.That(sceneMaterials, Has.No.Member(inOtherScene));
            Assert.That(sceneMaterials, Has.No.Member(unused));
            Assert.That(MaterialBatchEditing.CollectSceneMaterials(otherScene), Has.No.Member(skybox));
            CollectionAssert.IsSubsetOf(new[] { unused, inOtherScene }, MaterialBatchEditing.CollectProjectMaterials());
        }

        [Test]
        public void SceneScopeUsesTheMaterialAssignedOnThePrefabInstance()
        {
            Shader shader = Shader.Find("Unlit/Color");
            Material sourceMaterial = CreateMaterial(shader, "Prefab source");
            Material overrideMaterial = CreateMaterial(shader, "Scene override");
            previousScenes = EditorSceneManager.GetSceneManagerSetup();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            SceneManager.SetActiveScene(scene);

            var source = new GameObject("Prefab template");
            source.AddComponent<MeshRenderer>().sharedMaterial = sourceMaterial;
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(source, folder + "/Template.prefab");
            Object.DestroyImmediate(source);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            MeshRenderer renderer = instance.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = overrideMaterial;
            PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);

            Material[] sceneMaterials = MaterialBatchEditing.CollectSceneMaterials(scene);
            Assert.That(sceneMaterials, Has.Member(overrideMaterial));
            Assert.That(sceneMaterials, Has.No.Member(sourceMaterial));
        }

        [Test]
        public void ShaderReplacementSkipsInstancesAndVariantsAndUndoesAsOneOperation()
        {
            Shader original = Shader.Find("Unlit/Color");
            Shader replacement = Shader.Find("Unlit/Texture");
            Material first = CreateMaterial(original, "First");
            Material second = CreateMaterial(original, "Second");
            Material parent = CreateMaterial(original, "Independent parent");
            Material variant = new(original) { parent = parent };
            AssetDatabase.CreateAsset(variant, folder + "/Variant.mat");
            Material temporary = new(original);
            try
            {
                Assert.That(MaterialBatchEditing.IsEditable(variant), Is.True);
                Assert.That(MaterialBatchEditing.CanReplaceShader(variant), Is.False);
                Assert.That(MaterialBatchEditing.IsEditable(temporary), Is.False);
                int changed = MaterialBatchEditing.ReplaceShader(
                    new[] { first, second, variant, temporary, first, null }, replacement);
                Assert.That(changed, Is.EqualTo(2));
                Assert.That(first.shader, Is.EqualTo(replacement));
                Assert.That(second.shader, Is.EqualTo(replacement));
                Assert.That(variant.shader, Is.EqualTo(original));
                Assert.That(temporary.shader, Is.EqualTo(original));
                Assert.That(MaterialBatchEditing.ReplaceShader(new[] { first, second }, replacement), Is.Zero);

                Undo.FlushUndoRecordObjects();
                Undo.PerformUndo();
                Assert.That(first.shader, Is.EqualTo(original));
                Assert.That(second.shader, Is.EqualTo(original));
            }
            finally
            {
                Object.DestroyImmediate(temporary);
            }
        }

        private Material CreateMaterial(Shader shader, string name)
        {
            Assert.That(shader, Is.Not.Null);
            var material = new Material(shader);
            AssetDatabase.CreateAsset(material, $"{folder}/{name}.mat");
            return material;
        }

        private static void AddRenderer(Scene target, Material material, bool isActive)
        {
            var root = new GameObject("Root");
            SceneManager.MoveGameObjectToScene(root, target);
            var child = new GameObject("Renderer");
            SceneManager.MoveGameObjectToScene(child, target);
            child.transform.SetParent(root.transform);
            child.AddComponent<MeshRenderer>().sharedMaterial = material;
            root.SetActive(isActive);
        }
    }
}
