using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace QuietStatic.Toolkit.Editor.Interactions
{
    /// <summary>Visible geometry used to place a rigid group without relying on its pivot.</summary>
    internal sealed class ClutterPlacementGeometry
    {
        private const int FootprintDivisions = 3;
        private readonly List<Vector3> points = new();
        private readonly List<Vector3> footprint = new();
        private readonly List<Bounds> parts = new();

        private Bounds bounds;

        internal bool HasGeometry => points.Count != 0;
        internal IReadOnlyList<Bounds> Parts => parts;
        internal Vector3 Anchor { get; private set; }
        internal float Height => bounds.size.y;

        internal ClutterPlacementGeometry(GameObject target, Vector3 worldScale)
        {
            Transform root = target.transform;
            Matrix4x4 rootSpace = Matrix4x4.Scale(worldScale) * root.worldToLocalMatrix;
            var cachedVertices = new Dictionary<Mesh, Vector3[]>();

            foreach (MeshFilter filter in target.GetComponentsInChildren<MeshFilter>())
            {
                Mesh mesh = filter.sharedMesh;
                if (mesh == null || !filter.TryGetComponent(out MeshRenderer renderer) || !renderer.enabled) continue;

                if (!cachedVertices.TryGetValue(mesh, out Vector3[] vertices))
                {
                    using var data = MeshUtility.AcquireReadOnlyMeshData(mesh);
                    vertices = ReadVertices(data[0]);
                    cachedVertices.Add(mesh, vertices);
                }

                Matrix4x4 transform = rootSpace * filter.transform.localToWorldMatrix;
                Bounds part = default;
                for (int index = 0; index < vertices.Length; index++)
                {
                    Vector3 point = transform.MultiplyPoint3x4(vertices[index]);
                    if (points.Count == 0) bounds = new Bounds(point, Vector3.zero);
                    else bounds.Encapsulate(point);
                    if (index == 0) part = new Bounds(point, Vector3.zero);
                    else part.Encapsulate(point);
                    points.Add(point);
                }

                if (vertices.Length != 0) parts.Add(part);
            }

            if (!HasGeometry) return;

            Transform marker = root.Find("Placement Anchor");
            Anchor = marker != null
                ? rootSpace.MultiplyPoint3x4(marker.position)
                : new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            BuildFootprint();
        }

        private void BuildFootprint()
        {
            int cellCount = FootprintDivisions * FootprintDivisions;
            var cells = new Vector3[cellCount];
            var occupied = new bool[cellCount];
            float tolerance = Mathf.Clamp(bounds.size.y * 0.1f, 0.005f, 0.05f);
            foreach (Vector3 point in points)
            {
                if (point.y > bounds.min.y + tolerance) continue;
                int x = GetCell(point.x, bounds.min.x, bounds.max.x);
                int z = GetCell(point.z, bounds.min.z, bounds.max.z);
                int cell = z * FootprintDivisions + x;
                if (occupied[cell] && point.y >= cells[cell].y) continue;
                cells[cell] = point;
                occupied[cell] = true;
            }

            for (int cell = 0; cell < cellCount; cell++)
            {
                if (occupied[cell]) footprint.Add(cells[cell]);
            }
        }

        private static int GetCell(float value, float min, float max) =>
            Mathf.Min(FootprintDivisions - 1, (int)(Mathf.InverseLerp(min, max, value) * FootprintDivisions));

        internal bool TryPlace(
            ClutterPlacementSurface surface, ClutterPlacementSurface.Hit hit, Quaternion heading,
            bool alignToSurface, float offset, out Pose pose, out string warning, float scale = 1f,
            Quaternion? rotationOffset = null)
        {
            pose = default;
            warning = string.Empty;
            Vector3 up = alignToSurface ? hit.Normal : Vector3.up;
            float alignment = Vector3.Dot(hit.Normal, up);
            if (alignment < 0.1f)
            {
                warning = "Choose a more upward-facing surface or enable Align to Surface.";
                return false;
            }

            Quaternion placementRotation = rotationOffset ?? Quaternion.identity;
            Quaternion rotation = Level(heading, up) * placementRotation;
            Vector3 relativeNormal = Quaternion.Inverse(rotation) * hit.Normal;
            float minimum = float.PositiveInfinity;
            Vector3 contact = default;
            foreach (Vector3 point in points)
            {
                float distance = Vector3.Dot(relativeNormal, point - Anchor);
                if (distance >= minimum) continue;
                minimum = distance;
                contact = point;
            }

            Vector3 pivot = hit.Point - rotation * (Anchor * scale) + up * (offset - minimum * scale / alignment);
            bool tilted = (placementRotation * Vector3.up - Vector3.up).sqrMagnitude > 0.00000001f;
            float probeSpan = tilted ? bounds.size.magnitude / alignment : Height;
            float probeHeight = Mathf.Max(0.25f, probeSpan * scale + Mathf.Abs(offset));
            int supported = 0;
            float highestShift = float.NegativeInfinity;
            float lowestSurface = float.PositiveInfinity;
            float highestSurface = float.NegativeInfinity;
            foreach (Vector3 point in footprint) MeasureSupport(point);
            bool extraContact = !footprint.Contains(contact);
            if (extraContact) MeasureSupport(contact);

            if (supported < footprint.Count + (extraContact ? 1 : 0))
            {
                warning = "Some parts of the group extend beyond the surface.";
                if (supported > 0) pivot += up * Mathf.Max(0f, highestShift);
            }
            else if (supported > 0)
            {
                pivot += up * highestShift;
                if (highestSurface - lowestSurface > 0.025f) warning = "The group has uneven support on this surface.";
            }

            pose = new Pose(pivot, rotation);
            return true;

            void MeasureSupport(Vector3 point)
            {
                Vector3 support = pivot + rotation * (point * scale);
                var probe = new Ray(support + up * probeHeight, -up);
                float distanceToSurface = tilted ? Vector3.Dot(hit.Normal, support - hit.Point) / alignment : offset;
                if (!surface.RaycastSupport(probe, 2f * probeHeight, probeHeight + distanceToSurface, hit, out var below))
                    return;

                float shift = Vector3.Dot(below.Point - support, up) + offset;
                // Deliberate tilt changes the probe heights even over a flat surface.
                float surfaceHeight = tilted ? Vector3.Dot(hit.Normal, below.Point - hit.Point) / alignment : shift;
                highestShift = Mathf.Max(highestShift, shift);
                lowestSurface = Mathf.Min(lowestSurface, surfaceHeight);
                highestSurface = Mathf.Max(highestSurface, surfaceHeight);
                supported++;
            }
        }

        /// <summary>Turns the prop about a fixed axis of the upright or surface-aligned placement frame.</summary>
        internal static Quaternion TurnAroundPlacementAxis(Quaternion rotation, int axis, float degrees)
        {
            Vector3 direction = Vector3.zero;
            direction[axis] = 1f;
            return (Quaternion.AngleAxis(degrees, direction) * rotation).normalized;
        }

        private static Quaternion Level(Quaternion heading, Vector3 up)
        {
            Vector3 forward = Vector3.ProjectOnPlane(heading * Vector3.forward, up);
            if (forward.sqrMagnitude < 0.0001f)
                forward = Vector3.Cross(Vector3.ProjectOnPlane(heading * Vector3.right, up), up);
            return Quaternion.LookRotation(forward, up);
        }

        internal static Vector3[] ReadVertices(Mesh.MeshData data)
        {
            if (data.vertexCount == 0 || !data.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Position))
                return Array.Empty<Vector3>();

            using var vertices = new NativeArray<Vector3>(data.vertexCount, Allocator.Temp);
            data.GetVertices(vertices);
            return vertices.ToArray();
        }
    }

    /// <summary>Surfaces used by the placement preview and the support probes.</summary>
    internal sealed class ClutterPlacementSurface
    {
        internal readonly struct Hit
        {
            internal readonly Vector3 Point;
            internal readonly Vector3 Normal;
            internal readonly Collider Collider;
            internal readonly MeshFilter Filter;
            internal GameObject SurfaceObject =>
                Filter != null ? Filter.gameObject : Collider != null ? Collider.gameObject : null;

            internal Hit(Vector3 point, Vector3 normal, Collider collider = null, MeshFilter filter = null)
            {
                Point = point;
                Normal = normal;
                Collider = collider;
                Filter = filter;
            }
        }

        private readonly struct SurfaceMesh
        {
            internal readonly MeshFilter Filter;
            internal readonly MeshRenderer Renderer;

            internal SurfaceMesh(MeshFilter filter, MeshRenderer renderer)
            {
                Filter = filter;
                Renderer = renderer;
            }
        }

        private sealed class MeshGeometry
        {
            private readonly Bounds bounds;
            private readonly Vector3[] vertices;
            private readonly List<int> triangles = new();
            internal bool HasTriangles => triangles.Count != 0;

            internal MeshGeometry(Mesh mesh)
            {
                bounds = mesh.bounds;
                using var snapshot = MeshUtility.AcquireReadOnlyMeshData(mesh);
                Mesh.MeshData data = snapshot[0];
                vertices = ClutterPlacementGeometry.ReadVertices(data);
                if (vertices.Length == 0) return;

                for (int index = 0; index < data.subMeshCount; index++)
                {
                    var submesh = data.GetSubMesh(index);
                    if (submesh.topology != MeshTopology.Triangles) continue;
                    using var indices = new NativeArray<int>(submesh.indexCount, Allocator.Temp);
                    data.GetIndices(indices, index);
                    foreach (int vertex in indices) triangles.Add(vertex);
                }
            }

            internal bool Raycast(
                MeshFilter filter, Ray ray, ref float nearest, out Hit hit, float? preferredDistance = null)
            {
                hit = default;
                Matrix4x4 inverse = filter.transform.worldToLocalMatrix;
                Vector3 origin = inverse.MultiplyPoint3x4(ray.origin);
                Vector3 direction = inverse.MultiplyVector(ray.direction);
                if (!bounds.IntersectRay(new Ray(origin, direction))) return false;

                float hitDistance = 0f;
                float best = float.PositiveInfinity;
                Vector3 normal = Vector3.zero;
                for (int index = 0; index + 2 < triangles.Count; index += 3)
                {
                    Vector3 a = vertices[triangles[index]];
                    Vector3 edgeA = vertices[triangles[index + 1]] - a;
                    Vector3 edgeB = vertices[triangles[index + 2]] - a;
                    if (!Intersect(origin, direction, a, edgeA, edgeB, out float distance) || distance >= nearest)
                        continue;

                    float score = preferredDistance.HasValue ? Mathf.Abs(distance - preferredDistance.Value) : distance;
                    if (score >= best) continue;

                    best = score;
                    hitDistance = distance;
                    normal = Vector3.Cross(edgeA, edgeB);
                }

                normal = inverse.transpose.MultiplyVector(normal);
                float normalLengthSquared = normal.sqrMagnitude;
                if (!(normalLengthSquared > 0f) || float.IsInfinity(normalLengthSquared)) return false;

                // Imported mesh triangles can produce very short normals after inverse scaling.
                normal /= Mathf.Sqrt(normalLengthSquared);
                if (Vector3.Dot(ray.direction, normal) > 0f) normal = -normal;
                nearest = hitDistance;
                hit = new Hit(ray.GetPoint(nearest), normal, filter: filter);
                return true;
            }

            private static bool Intersect(
                Vector3 origin, Vector3 direction, Vector3 a, Vector3 edgeA, Vector3 edgeB, out float distance)
            {
                distance = 0f;
                Vector3 cross = Vector3.Cross(direction, edgeB);
                float determinant = Vector3.Dot(edgeA, cross);
                float determinantTolerance = 0.000001f * Mathf.Sqrt(edgeA.sqrMagnitude * cross.sqrMagnitude);
                if (Mathf.Abs(determinant) <= determinantTolerance) return false;

                float inverse = 1f / determinant;
                Vector3 toOrigin = origin - a;
                float u = Vector3.Dot(toOrigin, cross) * inverse;
                if (u < -0.00001f || u > 1.00001f) return false;

                Vector3 otherCross = Vector3.Cross(toOrigin, edgeA);
                float v = Vector3.Dot(direction, otherCross) * inverse;
                if (v < -0.00001f || u + v > 1.00001f) return false;

                distance = Vector3.Dot(edgeB, otherCross) * inverse;
                return distance >= 0f;
            }
        }

        private readonly Scene scene;
        private readonly Transform[] excluded;
        private readonly bool automaticMeshes;
        private readonly bool hasExplicitSurface;
        private readonly GameObject explicitSurface;
        private readonly List<SurfaceMesh> meshes;
        private readonly Dictionary<Mesh, MeshGeometry> geometryByMesh = new();
        private readonly Dictionary<Transform, List<SurfaceMesh>> meshesByCollider = new();
        private RaycastHit[] raycastHits = new RaycastHit[32];
        private bool refreshMeshes;

        internal bool IsValid => automaticMeshes
            ? scene.IsValid() && scene.isLoaded &&
                (!hasExplicitSurface || (explicitSurface != null && explicitSurface.scene == scene))
            : meshes == null || meshes.Count != 0;

        internal ClutterPlacementSurface(
            Scene scene, GameObject explicitSurface, Transform[] excluded, bool automaticMeshes = false)
        {
            this.scene = scene;
            this.excluded = excluded;
            this.automaticMeshes = automaticMeshes;
            this.explicitSurface = explicitSurface;
            hasExplicitSurface = explicitSurface != null;
            if (!automaticMeshes && !hasExplicitSurface) return;

            meshes = new List<SurfaceMesh>();
            if (automaticMeshes)
            {
                refreshMeshes = true;
                return;
            }

            if (explicitSurface.scene != scene) return;
            foreach (MeshFilter filter in explicitSurface.GetComponentsInChildren<MeshFilter>())
            {
                if (filter.sharedMesh == null || IsExcluded(filter.transform) ||
                    !filter.TryGetComponent(out MeshRenderer renderer) || !renderer.enabled) continue;
                if (GetGeometry(filter.sharedMesh).HasTriangles) meshes.Add(new SurfaceMesh(filter, renderer));
            }
        }

        /// <summary>Rebuilds the scene candidates on the next cast while retaining shared mesh snapshots.</summary>
        internal void RefreshAutomaticMeshes(bool meshAssetsChanged = false)
        {
            if (!automaticMeshes) return;
            refreshMeshes = true;
            if (meshAssetsChanged) geometryByMesh.Clear();
        }

        internal bool Raycast(Ray ray, float distance, out Hit hit)
        {
            hit = default;
            if (!IsValid) return false;

            int visibleLayers = ~0;
            if (automaticMeshes)
            {
                visibleLayers = Tools.visibleLayers;
                if (refreshMeshes) BuildAutomaticMeshes();
            }

            bool found = false;
            if (meshes != null)
            {
                foreach (SurfaceMesh mesh in meshes)
                {
                    if (mesh.Filter == null || !mesh.Filter.gameObject.activeInHierarchy) continue;
                    if (automaticMeshes && (!IsRendering(mesh.Renderer) ||
                        !mesh.Renderer.bounds.IntersectRay(ray, out float entry) || entry >= distance ||
                        !CanTarget(mesh.Renderer.gameObject, visibleLayers))) continue;
                    Mesh asset = mesh.Filter.sharedMesh;
                    if (asset == null || !GetGeometry(asset).Raycast(mesh.Filter, ray, ref distance, out Hit candidate))
                        continue;

                    hit = candidate;
                    found = true;
                }

                if (!automaticMeshes) return found;
            }

            return RaycastColliders(ray, distance, visibleLayers & Physics.DefaultRaycastLayers, ref hit) || found;
        }

        internal bool RaycastSupport(Ray ray, float distance, float preferredDistance, Hit support, out Hit hit)
        {
            hit = default;
            if (automaticMeshes && support.Filter != null)
            {
                // On meshes containing several shelves, sample near the chosen level.
                Mesh asset = support.Filter.sharedMesh;
                return asset != null &&
                    GetGeometry(asset).Raycast(support.Filter, ray, ref distance, out hit, preferredDistance);
            }

            if (support.Collider == null) return Raycast(ray, distance, out hit);
            if (!support.Collider.Raycast(ray, out RaycastHit below, distance)) return false;
            hit = new Hit(below.point, below.normal, support.Collider);
            return true;
        }

        private void BuildAutomaticMeshes()
        {
            refreshMeshes = false;
            meshes.Clear();
            meshesByCollider.Clear();

            var filters = new List<MeshFilter>();
            if (hasExplicitSurface)
            {
                AddMeshes(explicitSurface);
                return;
            }

            foreach (GameObject root in scene.GetRootGameObjects()) AddMeshes(root);

            void AddMeshes(GameObject root)
            {
                root.GetComponentsInChildren(true, filters);
                foreach (MeshFilter filter in filters)
                {
                    if (IsExcluded(filter.transform) || !filter.TryGetComponent(out MeshRenderer renderer)) continue;
                    var mesh = new SurfaceMesh(filter, renderer);
                    meshes.Add(mesh);

                    // Render geometry supersedes a broad collider on the same object or its parent.
                    for (Transform current = filter.transform; current != null; current = current.parent)
                    {
                        if (!current.TryGetComponent<Collider>(out _)) continue;
                        if (!meshesByCollider.TryGetValue(current, out List<SurfaceMesh> children))
                        {
                            children = new List<SurfaceMesh>();
                            meshesByCollider.Add(current, children);
                        }

                        children.Add(mesh);
                    }
                }
            }
        }

        private MeshGeometry GetGeometry(Mesh asset)
        {
            if (geometryByMesh.TryGetValue(asset, out MeshGeometry geometry)) return geometry;
            geometry = new MeshGeometry(asset);
            geometryByMesh.Add(asset, geometry);
            return geometry;
        }

        private bool RaycastColliders(Ray ray, float distance, int layerMask, ref Hit hit)
        {
            PhysicsScene physics = scene.GetPhysicsScene();
            if (!physics.IsValid()) return false;

            int count = CastScene(physics, ray, distance, layerMask);
            while (count == raycastHits.Length && raycastHits.Length < 1024)
            {
                Array.Resize(ref raycastHits, raycastHits.Length * 2);
                count = CastScene(physics, ray, distance, layerMask);
            }

            bool found = false;
            for (int index = 0; index < count; index++)
            {
                RaycastHit candidate = raycastHits[index];
                Collider collider = candidate.collider;
                if (collider == null || candidate.distance >= distance) continue;
                if (automaticMeshes)
                {
                    if (!CanTarget(collider.gameObject, layerMask) || HasRenderGeometry(collider.transform))
                        continue;
                }
                else if (collider.gameObject.scene != scene || IsExcluded(collider.transform) ||
                         SceneVisibilityManager.instance.IsHidden(collider.gameObject)) continue;

                hit = new Hit(candidate.point, candidate.normal, collider);
                distance = candidate.distance;
                found = true;
            }

            return found;
        }

        private int CastScene(PhysicsScene physics, Ray ray, float distance, int layerMask) =>
            physics.Raycast(ray.origin, ray.direction, raycastHits, distance, layerMask, QueryTriggerInteraction.Ignore);

        private bool HasRenderGeometry(Transform collider)
        {
            if (!meshesByCollider.TryGetValue(collider, out List<SurfaceMesh> children)) return false;
            foreach (SurfaceMesh child in children)
            {
                if (child.Filter == null || !child.Filter.gameObject.activeInHierarchy || !IsRendering(child.Renderer))
                    continue;

                Mesh asset = child.Filter.sharedMesh;
                if (asset == null) continue;
                for (int index = 0; index < asset.subMeshCount; index++)
                    if (asset.GetTopology(index) == MeshTopology.Triangles && asset.GetIndexCount(index) >= 3) return true;
            }

            return false;
        }

        private static bool IsRendering(MeshRenderer renderer) =>
            renderer != null && renderer.enabled && !renderer.forceRenderingOff &&
            renderer.shadowCastingMode != ShadowCastingMode.ShadowsOnly;

        private bool CanTarget(GameObject target, int layerMask)
        {
            if (target.scene != scene || !target.activeInHierarchy || (layerMask & (1 << target.layer)) == 0 ||
                IsExcluded(target.transform)) return false;

            if (hasExplicitSurface && target != explicitSurface && !target.transform.IsChildOf(explicitSurface.transform))
                return false;

            SceneVisibilityManager visibility = SceneVisibilityManager.instance;
            return !visibility.IsHidden(target) && !visibility.IsPickingDisabled(target, false);
        }

        private bool IsExcluded(Transform item)
        {
            foreach (Transform root in excluded)
            {
                if (root != null && (item == root || item.IsChildOf(root))) return true;
            }

            return false;
        }
    }
}
