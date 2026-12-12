using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace QuietStatic.Toolkit.Editor.Materials
{
    internal sealed partial class ShaderMaterialsWindow
    {
        private const ShaderPropertyFlags UneditablePropertyFlags =
            ShaderPropertyFlags.HideInInspector | ShaderPropertyFlags.PerRendererData;
        private const string EditSharedPropertyUndo = "Edit Shared Material Property";

        internal sealed class SharedNumericProperty
        {
            internal readonly string Name;
            internal readonly string Label;
            internal readonly ShaderPropertyType Type;
            internal readonly Vector2 Bounds;

            internal SharedNumericProperty(string name, string label, ShaderPropertyType type, Vector2 bounds)
            {
                Name = name;
                Label = label;
                Type = type;
                Bounds = bounds;
            }

            internal double Read(Material material) => Type == ShaderPropertyType.Int
                ? (double)material.GetInteger(Name)
                : material.GetFloat(Name);

            internal void Write(Material material, double value)
            {
                if (Type == ShaderPropertyType.Int)
                    material.SetInteger(Name, (int)value);
                else
                    material.SetFloat(Name, (float)value);
            }
        }

        private Material[] sharedPropertySelection;
        private SharedNumericProperty[] sharedProperties = Array.Empty<SharedNumericProperty>();
        private string[] sharedPropertyLabels = Array.Empty<string>();
        private int sharedPropertyIndex;
        private double pendingPropertyValue;
        private bool hasPendingPropertyValue;

        private void DrawSharedProperties()
        {
            if (!ReferenceEquals(sharedPropertySelection, editableMaterials))
            {
                string previousProperty = sharedProperties.Length > 0 ? sharedProperties[sharedPropertyIndex].Name : null;
                sharedPropertySelection = editableMaterials;
                sharedProperties = FindSharedNumericProperties(editableMaterials);
                sharedPropertyLabels = sharedProperties.Select(property => property.Label).ToArray();
                sharedPropertyIndex = Math.Max(0, Array.FindIndex(sharedProperties, property => property.Name == previousProperty));
                hasPendingPropertyValue = false;
            }

            if (sharedProperties.Length == 0)
            {
                EditorGUILayout.HelpBox("The selected shaders share no editable numeric properties.", MessageType.Info);
                return;
            }

            int selectedIndex = EditorGUILayout.Popup("Shared Numeric Property", sharedPropertyIndex, sharedPropertyLabels);
            if (selectedIndex != sharedPropertyIndex)
            {
                sharedPropertyIndex = selectedIndex;
                hasPendingPropertyValue = false;
            }

            SharedNumericProperty property = sharedProperties[sharedPropertyIndex];
            double firstValue = property.Read(editableMaterials[0]);
            double value = hasPendingPropertyValue ? pendingPropertyValue : firstValue;
            bool mixed = !hasPendingPropertyValue && editableMaterials.Any(material => !property.Read(material).Equals(firstValue));
            using (new EditorGUI.MixedValueScope(mixed))
            {
                using var change = new EditorGUI.ChangeCheckScope();
                value = property.Type == ShaderPropertyType.Int
                    ? (double)EditorGUILayout.IntField("Value", (int)value)
                    : EditorGUILayout.FloatField("Value", (float)value);
                if (change.changed)
                {
                    pendingPropertyValue = value;
                    hasPendingPropertyValue = true;
                }
            }

            if (property.Type == ShaderPropertyType.Range)
                EditorGUILayout.LabelField($"Shared range {property.Bounds.x:G} to {property.Bounds.y:G}", EditorStyles.wordWrappedMiniLabel);

            bool canApply = hasPendingPropertyValue && !double.IsNaN(pendingPropertyValue) && !double.IsInfinity(pendingPropertyValue);
            using (new EditorGUI.DisabledScope(!canApply))
            {
                if (GUILayout.Button("Apply Shared Value"))
                    ApplySharedProperty(property);
            }
        }

        internal static SharedNumericProperty[] FindSharedNumericProperties(Material[] materials)
        {
            if (materials.Length == 0 || materials.Any(material => material == null || material.shader == null))
                return Array.Empty<SharedNumericProperty>();

            Shader[] shaders = materials.Select(material => material.shader).Distinct().ToArray();
            Shader first = shaders[0];
            var result = new List<SharedNumericProperty>();
            for (int index = 0; index < first.GetPropertyCount(); index++)
            {
                ShaderPropertyType type = first.GetPropertyType(index);
                if (type != ShaderPropertyType.Int && type != ShaderPropertyType.Float && type != ShaderPropertyType.Range)
                    continue;

                string name = first.GetPropertyName(index);
                SharedNumericProperty property = FindSharedProperty(shaders, name, type);
                if (property != null && !materials.Any(material => material.isVariant && material.IsPropertyLockedByAncestor(name)))
                    result.Add(property);
            }
            return result.OrderBy(property => property.Label, StringComparer.OrdinalIgnoreCase).ToArray();
        }

        private static SharedNumericProperty FindSharedProperty(Shader[] shaders, string name, ShaderPropertyType type)
        {
            var labels = new List<string>();
            var bounds = new Vector2(float.NegativeInfinity, float.PositiveInfinity);
            foreach (Shader shader in shaders)
            {
                int index = shader.FindPropertyIndex(name);
                if (index < 0 || shader.GetPropertyType(index) != type ||
                    (shader.GetPropertyFlags(index) & UneditablePropertyFlags) != 0)
                    return null;

                string description = shader.GetPropertyDescription(index);
                if (!string.IsNullOrEmpty(description) && description != name && !labels.Contains(description))
                    labels.Add(description);

                if (type == ShaderPropertyType.Range)
                {
                    Vector2 shaderBounds = shader.GetPropertyRangeLimits(index);
                    bounds = new Vector2(Mathf.Max(bounds.x, shaderBounds.x), Mathf.Min(bounds.y, shaderBounds.y));
                }
            }

            if (bounds.x > bounds.y)
                return null;

            string label = labels.Count > 0 ? $"{string.Join(" · ", labels)} ({name})" : name;
            return new SharedNumericProperty(name, label, type, bounds);
        }

        private void ApplySharedProperty(SharedNumericProperty property)
        {
            try
            {
                int changed = ApplySharedNumericProperty(editableMaterials, property, pendingPropertyValue);
                hasPendingPropertyValue = false;
                SetStatus(changed > 0 ? $"Updated {property.Name} on {changed} materials."
                    : $"Selected materials already use that value for {property.Name}.");
            }
            catch (Exception error)
            {
                sharedPropertySelection = null;
                SetStatus(error.Message, MessageType.Error);
            }
        }

        internal static int ApplySharedNumericProperty(Material[] materials, SharedNumericProperty property, double requestedValue)
        {
            SharedNumericProperty current = FindSharedNumericProperties(materials)
                .FirstOrDefault(candidate => candidate.Name == property.Name && candidate.Type == property.Type);
            if (current == null || materials.Any(material => !MaterialBatchEditing.IsEditable(material)))
                throw new InvalidOperationException("The selection or shared property changed. Review the materials and try again.");
            double value = current.Type switch
            {
                ShaderPropertyType.Int => (double)checked((int)requestedValue),
                ShaderPropertyType.Range => Mathf.Clamp((float)requestedValue, current.Bounds.x, current.Bounds.y),
                _ => (float)requestedValue
            };
            Material[] targets = materials.Where(material => !current.Read(material).Equals(value)).ToArray();
            if (targets.Length == 0)
                return 0;

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(EditSharedPropertyUndo);
            Undo.RegisterCompleteObjectUndo(targets, EditSharedPropertyUndo);
            var saved = new List<Material>();
            try
            {
                foreach (Material material in targets)
                {
                    current.Write(material, value);
                    int propertyIndex = material.shader.FindPropertyIndex(current.Name);
                    if (material.shader.GetPropertyAttributes(propertyIndex).Length > 0)
                        MaterialEditor.ApplyMaterialPropertyDrawers(material);
                    EditorUtility.SetDirty(material);
                }
                foreach (Material material in targets)
                {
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
                    catch (Exception saveError) { Debug.LogException(saveError, material); }
                }
                throw;
            }
        }
    }
}
