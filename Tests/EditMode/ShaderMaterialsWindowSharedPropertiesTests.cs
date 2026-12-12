using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using QuietStatic.Toolkit.Editor.Materials;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace QuietStatic.Tests.EditMode
{
    public sealed class ShaderMaterialsWindowSharedPropertiesTests
    {
        [Test]
        public void SharedColorDepthEditsMixedShadersAndPreservesUnsupportedProperties()
        {
            string folder = "Assets/__SharedMaterialProperties_" + Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", Path.GetFileName(folder));
            try
            {
                Shader firstShader = ImportShader(folder, "First", @"
                    _ColorBitDepth (""Bit Depth"", Integer) = 128
                    _ConflictingType (""Conflicting Type"", Integer) = 8
                    _HiddenInSecond (""Visible"", Float) = 2
                    _RendererDataInSecond (""Visible"", Float) = 2
                    _CommonRange (""Range"", Range(0, 5)) = 1
                    _DisjointRange (""Range"", Range(0, 2)) = 1");
                Shader secondShader = ImportShader(folder, "Second", @"
                    _ColorBitDepth (""Color Depth"", Integer) = 16
                    _ConflictingType (""Conflicting Type"", Float) = 8
                    [HideInInspector] _HiddenInSecond (""Hidden"", Float) = 2
                    [PerRendererData] _RendererDataInSecond (""Renderer Data"", Float) = 2
                    _CommonRange (""Range"", Range(2, 7)) = 6
                    _DisjointRange (""Range"", Range(4, 7)) = 6");
                Material first = CreateMaterial(folder, "First", firstShader);
                Material second = CreateMaterial(folder, "Second", secondShader);
                Material[] selection = { first, second };

                var properties = ShaderMaterialsWindow.FindSharedNumericProperties(selection);
                Assert.That(properties.Select(property => property.Name),
                    Is.EquivalentTo(new[] { "_ColorBitDepth", "_CommonRange" }));
                var depth = properties.Single(property => property.Name == "_ColorBitDepth");
                Assert.That(depth.Type, Is.EqualTo(ShaderPropertyType.Int));
                Assert.That(depth.Label, Does.Contain("Bit Depth · Color Depth (_ColorBitDepth)"));
                Assert.That(first.GetInteger(depth.Name), Is.EqualTo(128));
                Assert.That(second.GetInteger(depth.Name), Is.EqualTo(16));

                Assert.That(ShaderMaterialsWindow.ApplySharedNumericProperty(selection, depth, 4), Is.EqualTo(2));
                Assert.That(selection.Select(material => material.GetInteger(depth.Name)), Is.All.EqualTo(4));
                Assert.That(first.GetInteger("_ConflictingType"), Is.EqualTo(8));
                Assert.That(second.GetFloat("_ConflictingType"), Is.EqualTo(8f));

                Undo.FlushUndoRecordObjects();
                Undo.PerformUndo();
                Assert.That(first.GetInteger(depth.Name), Is.EqualTo(128));
                Assert.That(second.GetInteger(depth.Name), Is.EqualTo(16));

                var range = properties.Single(property => property.Name == "_CommonRange");
                Assert.That(range.Bounds, Is.EqualTo(new Vector2(2f, 5f)));
                Assert.That(ShaderMaterialsWindow.ApplySharedNumericProperty(selection, range, 9f), Is.EqualTo(2));
                Assert.That(selection.Select(material => material.GetFloat(range.Name)), Is.All.EqualTo(5f));

                var variant = new Material(firstShader) { parent = first };
                AssetDatabase.CreateAsset(variant, folder + "/Variant.mat");
                first.SetPropertyLock(depth.Name, true);
                Assert.That(ShaderMaterialsWindow.FindSharedNumericProperties(new[] { variant, second })
                    .Select(property => property.Name), Has.None.EqualTo(depth.Name));
            }
            finally
            {
                AssetDatabase.DeleteAsset(folder);
            }
        }

        private static Shader ImportShader(string folder, string name, string properties)
        {
            string path = $"{folder}/{name}.shader";
            File.WriteAllText(path, $@"Shader ""Hidden/QuietStatic/{Path.GetFileName(folder)}/{name}""
            {{
                Properties {{ {properties} }}
                SubShader {{ Pass {{ }} }}
            }}");
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
            Assert.That(shader, Is.Not.Null);
            return shader;
        }

        private static Material CreateMaterial(string folder, string name, Shader shader)
        {
            var material = new Material(shader);
            AssetDatabase.CreateAsset(material, $"{folder}/{name}.mat");
            return material;
        }
    }
}
