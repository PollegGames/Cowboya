using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Keeps an object glued to one point of a mesh deformed at runtime (for example by
/// <see cref="WarpMeshXYSkew"/>): the point is stored as a triangle and barycentric weights, and the
/// object follows it every frame, so screens, colliders and markers stay on the drawn art.
/// </summary>
[DefaultExecutionOrder(-50)] // After the warp (Update), before the parts that read these positions (LateUpdate).
[DisallowMultipleComponent]
public sealed class WarpSurfaceFollower : MonoBehaviour {
    [SerializeField] private MeshFilter surface;
    [SerializeField] private int vertexA;
    [SerializeField] private int vertexB;
    [SerializeField] private int vertexC;
    [SerializeField] private Vector3 weights;
    [Tooltip("Point on the undeformed surface, in the surface's local space.")]
    [SerializeField] private Vector3 restSurfaceLocal;
    [Tooltip("World offset kept between the surface point and this object (for example toward the camera).")]
    [SerializeField] private Vector3 worldOffset;
    [Tooltip("Offset kept between the surface point and this object, in the surface's local space. Survives the "
        + "prefab being nested under a rotated room, unlike the world offset.")]
    [SerializeField] private Vector3 localOffset;
    [Tooltip("Use localOffset (set by every new Bind). Off for bindings made before it existed, which keep worldOffset.")]
    [SerializeField] private bool offsetIsLocal;

    private static readonly Dictionary<Mesh, CachedVertices> VertexCache = new Dictionary<Mesh, CachedVertices>();

    private sealed class CachedVertices {
        public int Frame = -1;
        public readonly List<Vector3> Vertices = new List<Vector3>();
    }

    /// <summary>Where this object sits when the surface is not deformed.</summary>
    public Vector3 RestPosition => surface != null ? ToWorld(restSurfaceLocal) : transform.position;

    /// <summary>The surface this object is glued to (null when not bound).</summary>
    public MeshFilter Surface => surface;

    /// <summary>How far the deformation currently moves the point (world units).</summary>
    public Vector3 WarpDelta => transform.position - RestPosition;

    /// <summary>
    /// Glues this object to the surface point (a, b, c, w) of the undeformed mesh, keeping its current
    /// world position as the offset from that point.
    /// </summary>
    public void Bind(MeshFilter surfaceMesh, int a, int b, int c, Vector3 barycentric, IList<Vector3> undeformedVertices) {
        surface = surfaceMesh;
        vertexA = a;
        vertexB = b;
        vertexC = c;
        weights = barycentric;
        restSurfaceLocal = undeformedVertices[a] * barycentric.x
            + undeformedVertices[b] * barycentric.y
            + undeformedVertices[c] * barycentric.z;
        worldOffset = transform.position - surfaceMesh.transform.TransformPoint(restSurfaceLocal);
        localOffset = surfaceMesh.transform.InverseTransformPoint(transform.position) - restSurfaceLocal;
        offsetIsLocal = true;
    }

    private Vector3 ToWorld(Vector3 surfaceLocal) {
        return offsetIsLocal
            ? surface.transform.TransformPoint(surfaceLocal + localOffset)
            : surface.transform.TransformPoint(surfaceLocal) + worldOffset;
    }

    private void LateUpdate() {
        Follow();
    }

    /// <summary>Moves the object onto the current (deformed) surface point.</summary>
    public void Follow() {
        if (surface == null) {
            return;
        }

        Mesh mesh = surface.sharedMesh;
        if (mesh == null) {
            return;
        }

        List<Vector3> vertices = GetVertices(mesh);
        int max = Mathf.Max(vertexA, Mathf.Max(vertexB, vertexC));
        if (max >= vertices.Count) {
            return;
        }

        Vector3 local = vertices[vertexA] * weights.x + vertices[vertexB] * weights.y + vertices[vertexC] * weights.z;
        transform.position = ToWorld(local);
    }

    private static List<Vector3> GetVertices(Mesh mesh) {
        if (!VertexCache.TryGetValue(mesh, out CachedVertices cached)) {
            if (VertexCache.Count > 64) {
                VertexCache.Clear(); // Warp instances are recreated per scene: drop the old ones.
            }

            cached = new CachedVertices();
            VertexCache[mesh] = cached;
        }

        if (cached.Frame != Time.frameCount) {
            cached.Frame = Time.frameCount;
            mesh.GetVertices(cached.Vertices);
        }

        return cached.Vertices;
    }
}
