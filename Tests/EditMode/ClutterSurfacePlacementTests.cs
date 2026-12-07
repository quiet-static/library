using System;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using QuietStatic.Toolkit.Editor.Interactions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace QuietStatic.Tests.EditMode
{
    public sealed class ClutterSurfacePlacementTests
    {
        private Scene testScene;
        private Mesh customSurface;

        [SetUp]
        public void SetUp()
        {
            testScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        [TearDown]
        public void TearDown()
        {
            ClutterSurfacePlacement.Cancel();
            if (testScene.IsValid()) EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            if (customSurface != null) Object.DestroyImmediate(customSurface);
        }

        [Test]
        public void SnapUsesVisibleGeometryPreservingHeadingAndChildLayoutAndSupportsUndo()
        {
            GameObject table = Cube("Table", new Vector3(0f, -0.5f, 0f), new Vector3(10f, 1f, 10f));
            GameObject trigger = Cube("Overlapping interaction trigger", Vector3.up, new Vector3(10f, 0.1f, 10f));
            trigger.GetComponent<BoxCollider>().isTrigger = true;
            var group = new GameObject("Group");
            Vector3 originalPosition = new(0.2f, 2f, 0.4f);
            Quaternion originalRotation = Quaternion.Euler(23f, 36f, -16f);
            group.transform.SetPositionAndRotation(originalPosition, originalRotation);
            GameObject prop = Cube("Off-center prop", Vector3.zero, new Vector3(0.8f, 0.6f, 0.5f));
            prop.transform.SetParent(group.transform, false);
            prop.transform.localPosition = new Vector3(0.45f, 0.7f, 0.25f);
            Vector3 localPosition = prop.transform.localPosition;
            Vector3 heading = Vector3.ProjectOnPlane(originalRotation * Vector3.forward, Vector3.up).normalized;
            const float offset = 0.03f;
            Selection.activeGameObject = group;

            ClutterSurfacePlacement.SnapSelection(false, offset);

            Assert.That(prop.GetComponent<Renderer>().bounds.min.y,
                Is.EqualTo(table.GetComponent<BoxCollider>().bounds.max.y + offset).Within(0.001f));
            Assert.That(Vector3.Dot(group.transform.up, Vector3.up), Is.GreaterThan(0.9999f));
            Assert.That(Vector3.Dot(group.transform.forward, heading), Is.GreaterThan(0.9999f));
            Assert.That(prop.transform.localPosition, Is.EqualTo(localPosition));

            Undo.FlushUndoRecordObjects();
            Undo.PerformUndo();
            Assert.That(group.transform.position, Is.EqualTo(originalPosition));
            Assert.That(Quaternion.Angle(group.transform.rotation, originalRotation), Is.LessThan(0.001f));
        }

        [Test]
        public void SnapUsesExplicitRenderOnlySurfaceAndAlignsToItsNormal()
        {
            GameObject surface = Cube("Render-only shelf", Vector3.zero, new Vector3(5f, 0.2f, 5f));
            surface.transform.rotation = Quaternion.Euler(19f, 0f, -13f);
            Object.DestroyImmediate(surface.GetComponent<Collider>());
            Cube("Unrelated closer collider", new Vector3(0f, 0.5f, 0f), new Vector3(5f, 0.1f, 5f));

            GameObject group = Cube("Clutter", Vector3.up * 2f, new Vector3(0.9f, 0.8f, 0.4f));
            Selection.activeGameObject = group;
            const float offset = 0.025f;

            ClutterSurfacePlacement.SnapSelection(true, offset, surface);

            Vector3 up = surface.transform.up;
            Vector3 planePoint = surface.transform.TransformPoint(Vector3.up * 0.5f);
            float lowest = group.GetComponent<MeshFilter>().sharedMesh.vertices
                .Min(vertex => Vector3.Dot(up, group.transform.TransformPoint(vertex) - planePoint));
            Assert.That(Vector3.Dot(group.transform.up, up), Is.GreaterThan(0.9999f));
            Assert.That(lowest, Is.EqualTo(offset).Within(0.001f));
            Assert.That(surface.GetComponents<Collider>(), Is.Empty);
        }

        [Test]
        public void SnapRaisesTheWholeGroupToClearTheHighestSampledSupport()
        {
            var surface = new GameObject("Uneven render-only shelf");
            customSurface = new Mesh { name = "Stepped test support" };
            customSurface.vertices = new[]
            {
                new Vector3(-3f, 0f, -3f), new Vector3(0.2f, 0f, -3f),
                new Vector3(0.2f, 0f, 3f), new Vector3(-3f, 0f, 3f),
                new Vector3(0.2f, 0.16f, -3f), new Vector3(3f, 0.16f, -3f),
                new Vector3(3f, 0.16f, 3f), new Vector3(0.2f, 0.16f, 3f)
            };
            customSurface.triangles = new[] { 0, 2, 1, 0, 3, 2, 4, 6, 5, 4, 7, 6 };
            customSurface.RecalculateBounds();
            surface.AddComponent<MeshFilter>().sharedMesh = customSurface;
            surface.AddComponent<MeshRenderer>();

            GameObject group = Cube("Clutter", Vector3.up * 2, new Vector3(2f, 0.2f, 1.4f));
            Selection.activeGameObject = group;
            LogAssert.Expect(LogType.Warning, new Regex("uneven support", RegexOptions.IgnoreCase));

            ClutterSurfacePlacement.SnapSelection(false, 0f, surface);

            Assert.That(group.GetComponent<Renderer>().bounds.min.y, Is.EqualTo(0.16f).Within(0.001f));
            Assert.That(Vector3.Dot(group.transform.up, Vector3.up), Is.GreaterThan(0.9999f));
        }

        [Test]
        public void SnapUsesTinyImportedTrianglesOnALargeScaleRenderOnlySurface()
        {
            var surface = new GameObject("Scaled render-only shelf");
            surface.transform.localScale = Vector3.one * 100f;
            customSurface = new Mesh { name = "Small local triangles" };
            customSurface.vertices = new[]
            {
                new Vector3(-0.003f, 0f, -0.003f), new Vector3(0.003f, 0f, -0.003f),
                new Vector3(0.003f, 0f, 0.003f), new Vector3(-0.003f, 0f, 0.003f)
            };
            customSurface.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            customSurface.RecalculateBounds();
            surface.AddComponent<MeshFilter>().sharedMesh = customSurface;
            surface.AddComponent<MeshRenderer>();

            GameObject group = Cube("Clutter", Vector3.up, Vector3.one * 0.2f);
            Selection.activeGameObject = group;

            ClutterSurfacePlacement.SnapSelection(false, 0.02f, surface);

            Assert.That(group.GetComponent<Renderer>().bounds.min.y, Is.EqualTo(0.02f).Within(0.001f));
        }

        [Test]
        public void AutomaticPlacementUsesVisibleShelfAndClutterInsteadOfOversizedCollider()
        {
            GameObject shelf = Cube("Shelf", Vector3.zero, new Vector3(5f, 0.2f, 5f));
            BoxCollider proxy = shelf.GetComponent<BoxCollider>();
            proxy.center = Vector3.up * 2f;
            proxy.size = new Vector3(1f, 6f, 1f);
            GameObject books = Cube("Render-only books", Vector3.up * 0.3f, new Vector3(1f, 0.4f, 1f));
            Object.DestroyImmediate(books.GetComponent<Collider>());
            Physics.SyncTransforms();
            var surface = new ClutterPlacementSurface(testScene, null, Array.Empty<Transform>(), automaticMeshes: true);

            Assert.That(surface.Raycast(new Ray(Vector3.up * 4f, Vector3.down), 10f, out var stackHit), Is.True);
            Assert.That(stackHit.SurfaceObject, Is.EqualTo(books));
            Assert.That(stackHit.Point.y, Is.EqualTo(0.5f).Within(0.001f));

            var shelfRay = new Ray(new Vector3(1.5f, 4f, 0f), Vector3.down);
            Assert.That(surface.Raycast(shelfRay, 10f, out var shelfHit), Is.True);
            Assert.That(shelfHit.SurfaceObject, Is.EqualTo(shelf));
            Assert.That(shelfHit.Point.y, Is.EqualTo(0.1f).Within(0.001f));
        }

        [Test]
        public void AutomaticPlacementRefreshesForNewPropsAndCanLockToColliderOnlySurface()
        {
            var shelf = new GameObject("Collider-only shelf");
            shelf.AddComponent<BoxCollider>().size = new Vector3(5f, 0.2f, 5f);
            var surface = new ClutterPlacementSurface(testScene, null, Array.Empty<Transform>(), automaticMeshes: true);
            var ray = new Ray(Vector3.up * 4f, Vector3.down);
            Physics.SyncTransforms();

            Assert.That(surface.Raycast(ray, 10f, out var initialHit), Is.True);
            Assert.That(initialHit.SurfaceObject, Is.EqualTo(shelf));

            GameObject books = Cube("New render-only books", Vector3.up * 0.3f, new Vector3(1f, 0.4f, 1f));
            Object.DestroyImmediate(books.GetComponent<Collider>());
            surface.RefreshAutomaticMeshes();

            Assert.That(surface.Raycast(ray, 10f, out var refreshedHit), Is.True);
            Assert.That(refreshedHit.SurfaceObject, Is.EqualTo(books));

            var locked = new ClutterPlacementSurface(testScene, shelf, Array.Empty<Transform>(), automaticMeshes: true);
            Assert.That(locked.Raycast(ray, 10f, out var lockedHit), Is.True);
            Assert.That(lockedHit.SurfaceObject, Is.EqualTo(shelf));
            Assert.That(lockedHit.Point.y, Is.EqualTo(0.1f).Within(0.001f));
        }

        [Test]
        public void ScaledPlacementSeatsTheResizedFootprintAtTheRequestedOffset()
        {
            GameObject shelf = Cube("Shelf", Vector3.zero, new Vector3(5f, 0.2f, 5f));
            GameObject prop = Cube("Prop", Vector3.up * 3f, Vector3.one);
            var surface = new ClutterPlacementSurface(testScene, shelf, Array.Empty<Transform>());
            var geometry = new ClutterPlacementGeometry(prop, prop.transform.localScale);
            Assert.That(surface.Raycast(new Ray(Vector3.up * 4f, Vector3.down), 10f, out var hit), Is.True);

            Assert.That(geometry.TryPlace(surface, hit, Quaternion.identity, false, 0.05f, out var pose, out _, scale: 2f), Is.True);
            prop.transform.localScale *= 2f;
            prop.transform.SetPositionAndRotation(pose.position, pose.rotation);

            Assert.That(prop.GetComponent<Renderer>().bounds.min.y, Is.EqualTo(0.15f).Within(0.001f));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ThreeAxisPlacementKeepsTheTiltedPropSeated(bool alignToSurface)
        {
            GameObject shelf = Cube("Shelf", Vector3.zero, new Vector3(5f, 0.2f, 5f));
            shelf.transform.rotation = Quaternion.Euler(alignToSurface ? 25f : 0f, 0f, 0f);
            Vector3 normal = shelf.transform.up;
            Vector3 planePoint = shelf.transform.TransformPoint(Vector3.up * 0.5f);
            GameObject prop = Cube("Prop", Vector3.up * 3f, new Vector3(0.55f, 0.75f, 1.2f));
            var surface = new ClutterPlacementSurface(testScene, shelf, Array.Empty<Transform>());
            var geometry = new ClutterPlacementGeometry(prop, prop.transform.localScale);
            Quaternion heading = shelf.transform.rotation * Quaternion.AngleAxis(37f, Vector3.up);
            Quaternion rotationOffset = Quaternion.Euler(29f, 47f, -31f);
            const float scale = 1.35f;
            const float surfaceOffset = 0.035f;
            Assert.That(surface.Raycast(new Ray(planePoint + normal * 4f, -normal), 10f, out var hit), Is.True);

            Assert.That(geometry.TryPlace(surface, hit, heading, alignToSurface, surfaceOffset,
                out var pose, out string warning, scale, rotationOffset), Is.True);
            Assert.That(warning, Is.Empty);
            prop.transform.localScale *= scale;
            prop.transform.SetPositionAndRotation(pose.position, pose.rotation);

            Quaternion expectedRotation = heading * rotationOffset;
            Assert.That(Quaternion.Angle(prop.transform.rotation, expectedRotation), Is.LessThan(0.1f));
            float lowest = prop.GetComponent<MeshFilter>().sharedMesh.vertices
                .Min(vertex => Vector3.Dot(normal, prop.transform.TransformPoint(vertex) - planePoint));
            Assert.That(lowest, Is.EqualTo(surfaceOffset).Within(0.001f));
        }

        [Test]
        public void PlacementYAxisAndZAxisRemainDistinctAfterNinetyDegreePitch()
        {
            GameObject shelf = Cube("Sloped shelf", Vector3.zero, new Vector3(5f, 0.2f, 5f));
            Quaternion surfaceFrame = Quaternion.AngleAxis(25f, Vector3.right);
            shelf.transform.rotation = surfaceFrame;
            Vector3 normal = shelf.transform.up;
            GameObject prop = Cube("Prop", Vector3.up * 3f, new Vector3(0.55f, 0.75f, 1.2f));
            var surface = new ClutterPlacementSurface(testScene, shelf, Array.Empty<Transform>());
            var geometry = new ClutterPlacementGeometry(prop, prop.transform.localScale);
            Assert.That(surface.Raycast(new Ray(normal * 4f, -normal), 10f, out var hit), Is.True);

            Quaternion pitched = ClutterPlacementGeometry.TurnAroundPlacementAxis(Quaternion.identity, 0, 90f);
            Quaternion turnedY = ClutterPlacementGeometry.TurnAroundPlacementAxis(pitched, 1, 90f);
            Quaternion turnedZ = ClutterPlacementGeometry.TurnAroundPlacementAxis(pitched, 2, 90f);

            Assert.That(geometry.TryPlace(surface, hit, surfaceFrame, true, 0f, out var poseY, out _,
                rotationOffset: turnedY), Is.True);
            Assert.That(geometry.TryPlace(surface, hit, surfaceFrame, true, 0f, out var poseZ, out _,
                rotationOffset: turnedZ), Is.True);

            Vector3 localUpAfterY = Quaternion.Inverse(surfaceFrame) * (poseY.rotation * Vector3.up);
            Vector3 localUpAfterZ = Quaternion.Inverse(surfaceFrame) * (poseZ.rotation * Vector3.up);
            Assert.That(Vector3.Dot(localUpAfterY, Vector3.right), Is.GreaterThan(0.9999f));
            Assert.That(Vector3.Dot(localUpAfterZ, Vector3.forward), Is.GreaterThan(0.9999f));
        }

        [Test]
        public void ResizeSelectionPreservesTheBaseAndUndoesAsOneChange()
        {
            var group = new GameObject("Group");
            group.transform.position = Vector3.up * 2f;
            GameObject prop = Cube("Prop", Vector3.up, Vector3.one);
            prop.transform.SetParent(group.transform, true);
            Selection.objects = new Object[] { group, prop };
            Renderer renderer = prop.GetComponent<Renderer>();
            float bottom = renderer.bounds.min.y;

            ClutterSurfacePlacement.ResizeSelection(2f);

            Assert.That(group.transform.localScale, Is.EqualTo(Vector3.one * 2f));
            Assert.That(prop.transform.localScale, Is.EqualTo(Vector3.one));
            Assert.That(renderer.bounds.min.y, Is.EqualTo(bottom).Within(0.001f));
            Undo.FlushUndoRecordObjects();
            Undo.PerformUndo();
            Assert.That(group.transform.localScale, Is.EqualTo(Vector3.one));
            Assert.That(group.transform.position, Is.EqualTo(Vector3.up * 2f));
        }

        private static GameObject Cube(string name, Vector3 position, Vector3 scale)
        {
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = name;
            cube.transform.position = position;
            cube.transform.localScale = scale;
            return cube;
        }
    }
}
