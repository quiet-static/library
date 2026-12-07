using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using QuietStatic.Toolkit.Editor.Interactions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace QuietStatic.Tests.EditMode
{
    public sealed class ClutterPlacementPrefabTests
    {
        private const string GeneratedFolder = "Assets/Generated";
        private const string PropsFolder = GeneratedFolder + "/Props";
        private const string MaterialName = "FixtureMaterial";

        private Scene scene;
        private string folder;
        private string modelName;
        private bool hadGeneratedFolder;
        private bool hadPropsFolder;

        [SetUp]
        public void SetUp()
        {
            scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            string id = Guid.NewGuid().ToString("N");
            folder = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder("Assets", $"__PlacementTest_{id}"));
            modelName = $"TestProp_{id}";
            hadGeneratedFolder = AssetDatabase.IsValidFolder(GeneratedFolder);
            hadPropsFolder = AssetDatabase.IsValidFolder(PropsFolder);
        }

        [TearDown]
        public void TearDown()
        {
            if (scene.IsValid()) EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            if (AssetDatabase.IsValidFolder(PropsFolder))
            {
                foreach (string propFolder in AssetDatabase.GetSubFolders(PropsFolder))
                    if (Path.GetFileName(propFolder).StartsWith(modelName, StringComparison.Ordinal))
                        AssetDatabase.DeleteAsset(propFolder);
            }

            DeleteNewEmptyFolder(PropsFolder, hadPropsFolder);
            DeleteNewEmptyFolder(GeneratedFolder, hadGeneratedFolder);
            if (!string.IsNullOrEmpty(folder)) AssetDatabase.DeleteAsset(folder);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void PlacingModelCreatesVariantWithLocalMaterialAndTextureAndReusesEdits(bool usesMaterialVariant)
        {
            GameObject source = CreateModel(usesMaterialVariant);
            Material sourceMaterial = GetMaterial(source);
            Texture sourceTexture = sourceMaterial.mainTexture;
            Assert.That(sourceTexture, Is.Not.Null);
            Color sourceColor = sourceMaterial.color;
            Assert.That(ClutterPlacementPrefab.GetPreviewPrefab(source), Is.EqualTo(source));

            var parent = new GameObject("Prop parent");
            parent.transform.SetPositionAndRotation(new Vector3(4f, 0f, 2f), Quaternion.Euler(0f, 50f, 0f));
            parent.transform.localScale = Vector3.one * 2f;
            var pose = new Pose(new Vector3(1f, 2f, 3f), Quaternion.Euler(15f, 40f, 0f));
            const float scale = 1.25f;
            GameObject first = ClutterSurfacePlacement.PlacePrefab(source, scene, pose, parent.transform, scale);
            Assert.That(first, Is.Not.Null);

            string variantPath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(first);
            Assert.That(variantPath, Does.StartWith(PropsFolder + "/"));
            GameObject variant = AssetDatabase.LoadAssetAtPath<GameObject>(variantPath);
            Assert.That(PrefabUtility.GetPrefabAssetType(variant), Is.EqualTo(PrefabAssetType.Variant));
            Assert.That(PrefabUtility.GetCorrespondingObjectFromSource(variant), Is.EqualTo(source));
            Assert.That(ClutterPlacementPrefab.GetPreviewPrefab(source), Is.EqualTo(variant));
            Assert.That(first.transform.parent, Is.EqualTo(parent.transform));
            Assert.That(Vector3.Distance(first.transform.position, pose.position), Is.LessThan(0.001f));
            Assert.That(Quaternion.Angle(first.transform.rotation, pose.rotation), Is.LessThan(0.01f));
            Assert.That(first.transform.localScale, Is.EqualTo(source.transform.localScale * scale));

            string variantFolder = Path.GetDirectoryName(variantPath)?.Replace('\\', '/');
            Material localMaterial = GetMaterial(variant);
            Texture localTexture = localMaterial.mainTexture;
            Assert.That(localMaterial, Is.Not.EqualTo(sourceMaterial));
            Assert.That(localMaterial.isVariant, Is.False);
            Assert.That(localMaterial.color, Is.EqualTo(sourceColor));
            Assert.That(localTexture, Is.Not.Null.And.Not.EqualTo(sourceTexture));
            Assert.That(AssetDatabase.GetAssetPath(localMaterial), Does.StartWith(variantFolder + "/"));
            Assert.That(AssetDatabase.GetAssetPath(localTexture), Does.StartWith(variantFolder + "/"));
            Assert.That(localTexture.filterMode, Is.EqualTo(FilterMode.Point));
            Assert.That(GetMaterial(first), Is.EqualTo(localMaterial));

            localMaterial.color = Color.magenta;
            localMaterial.mainTexture = null;
            EditorUtility.SetDirty(localMaterial);
            AssetDatabase.SaveAssetIfDirty(localMaterial);

            GameObject second = ClutterSurfacePlacement.PlacePrefab(source, scene, Pose.identity, null, 1f);
            Assert.That(second, Is.Not.Null);
            Assert.That(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(second), Is.EqualTo(variantPath));
            Assert.That(GetMaterial(second).color, Is.EqualTo(Color.magenta));
            Assert.That(GetMaterial(second).mainTexture, Is.Null);
            Assert.That(GetMaterial(source), Is.EqualTo(sourceMaterial));
            Assert.That(sourceMaterial.color, Is.EqualTo(sourceColor));
            Assert.That(sourceMaterial.mainTexture, Is.EqualTo(sourceTexture));

            Undo.FlushUndoRecordObjects();
            Undo.PerformUndo();
            Assert.That(second == null, Is.True);
            Assert.That(first, Is.Not.Null);
            Assert.That(AssetDatabase.LoadAssetAtPath<GameObject>(variantPath), Is.EqualTo(variant));
        }

        [Test]
        public void PlacingProjectPrefabCreatesAndReusesAProjectVariant()
        {
            string path = $"{folder}/{modelName}.prefab";
            GameObject staging = GameObject.CreatePrimitive(PrimitiveType.Cube);
            GameObject source;
            try { source = PrefabUtility.SaveAsPrefabAsset(staging, path); }
            finally { Object.DestroyImmediate(staging); }

            GameObject placed = ClutterSurfacePlacement.PlacePrefab(source, scene, Pose.identity, null, 1f);

            Assert.That(placed, Is.Not.Null);
            string variantPath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(placed);
            Assert.That(variantPath, Does.StartWith(PropsFolder + "/"));
            GameObject variant = AssetDatabase.LoadAssetAtPath<GameObject>(variantPath);
            Assert.That(PrefabUtility.GetPrefabAssetType(variant), Is.EqualTo(PrefabAssetType.Variant));
            Assert.That(PrefabUtility.GetCorrespondingObjectFromSource(variant), Is.EqualTo(source));
            Assert.That(ClutterPlacementPrefab.GetOrCreate(source), Is.EqualTo(variant));
            Assert.That(ClutterPlacementPrefab.GetOrCreate(variant), Is.EqualTo(variant));
        }

        private GameObject CreateModel(bool usesMaterialVariant)
        {
            const ImportAssetOptions synchronous = ImportAssetOptions.ForceSynchronousImport;
            string texturePath = $"{folder}/PropTexture.png";
            var pixels = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try { File.WriteAllBytes(texturePath, pixels.EncodeToPNG()); }
            finally { Object.DestroyImmediate(pixels); }
            AssetDatabase.ImportAsset(texturePath, synchronous);
            var textureImporter = (TextureImporter)AssetImporter.GetAtPath(texturePath);
            textureImporter.filterMode = FilterMode.Point;
            textureImporter.SaveAndReimport();

            var material = new Material(Shader.Find("Standard"))
            {
                color = Color.blue,
                mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath)
            };
            AssetDatabase.CreateAsset(material, $"{folder}/PropSource.mat");
            if (usesMaterialVariant)
            {
                material = new Material(material) { parent = material, color = Color.cyan };
                AssetDatabase.CreateAsset(material, $"{folder}/PropSourceVariant.mat");
                Assert.That(material.isVariant, Is.True);
            }

            string modelPath = $"{folder}/{modelName}.obj";
            File.WriteAllText($"{folder}/{modelName}.mtl", $"newmtl {MaterialName}\nKd 1 1 1\n");
            File.WriteAllText(modelPath, $@"mtllib {modelName}.mtl
o TestProp
v 0 0 0
v 1 0 0
v 0 1 0
vt 0 0
vt 1 0
vt 0 1
usemtl {MaterialName}
f 1/1 2/2 3/3
");
            AssetDatabase.ImportAsset(modelPath, synchronous);
            var importer = (ModelImporter)AssetImporter.GetAtPath(modelPath);
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), MaterialName), material);
            importer.SaveAndReimport();

            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            Assert.That(PrefabUtility.GetPrefabAssetType(model), Is.EqualTo(PrefabAssetType.Model));
            Assert.That(GetMaterial(model), Is.EqualTo(material), "The model fixture must use the remapped material.");
            return model;
        }

        private static Material GetMaterial(GameObject prefab) => prefab.GetComponentInChildren<MeshRenderer>().sharedMaterial;

        private static void DeleteNewEmptyFolder(string path, bool alreadyExisted)
        {
            if (!alreadyExisted && Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any())
                AssetDatabase.DeleteAsset(path);
        }
    }
}
