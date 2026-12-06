using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Keeps a foreground machine's pipe joined to the ceiling of its warped room (the Furnace, A_Corriger 21).
/// The machine is in front of the actors and does not warp; the room wall (with the ceiling drawn on it) warps
/// with the player position (<see cref="WarpMeshXYSkew"/>). Two meshes, like the power cable and its socket:
/// - the pipe top (FurnaceTop: flange on the ceiling) moves exactly like the ceiling point under it;
/// - the pipe drawn on the machine body bends: nothing moves below <see cref="pipeBottomPixelY"/> (the machine),
///   the drawing above <see cref="pipeTopPixelY"/> moves like the ceiling, in between it blends smoothly.
/// The body mesh is replaced by a copy with extra rows across the pipe so the bend is smooth.
/// Pixel heights are measured from the top of the 2360 x 1640 room canvas (Fonderie.psd / FurnaceTop.png).
/// </summary>
[DisallowMultipleComponent]
public sealed class WarpCeilingPipe : MonoBehaviour {
    /// <summary>Height of the room canvas the drawings are made on (pixels).</summary>
    public const float CanvasHeightPixels = 1640f;

    /// <summary>Width of the room canvas the drawings are made on (pixels).</summary>
    public const float CanvasWidthPixels = 2360f;

    [Tooltip("Child showing the top of the pipe on the ceiling (its own mesh and material).")]
    [SerializeField] private string pipeTopName = "FurnaceTop";
    [Tooltip("Point of the pipe top that sits on the ceiling (pixels from the top-left of the canvas).")]
    [SerializeField] private Vector2 ceilingAnchorPixel = new Vector2(1290f, 660f);
    [Tooltip("Under this height (pixels from the top) the machine drawing never moves.")]
    [SerializeField] private float pipeBottomPixelY = 780f;
    [Tooltip("Above this height (pixels from the top) the machine drawing moves like the ceiling.")]
    [SerializeField] private float pipeTopPixelY = 705f;
    [Tooltip("Rows added across the pipe for a smooth bend.")]
    [SerializeField, Range(2, 64)] private int bendRows = 16;

    private Transform pipeTop;
    private MeshFilter body;
    private WarpSurfaceSampler ceiling;
    private bool built;
    private bool gaveUp;
    private Vector3 restAnchorWorld;
    private Vector3 pipeTopRestWorld;
    private Mesh bentMesh;
    private Vector3[] restVertices;
    private Vector3[] vertices;
    private float[] weights;

    /// <summary>True once the parts are found and the body mesh is ready.</summary>
    public bool IsBuilt => built;

    /// <summary>Surface the pipe follows (the room wall), null before it is built.</summary>
    public MeshFilter CeilingSurface => ceiling != null ? ceiling.Surface : null;

    /// <summary>Pipe top child, null before it is built.</summary>
    public Transform PipeTop => pipeTop;

    /// <summary>How far the ceiling moved the pipe top this frame (world units).</summary>
    public Vector3 CurrentDelta { get; private set; }

    private void Awake() {
        pipeTop = transform.Find(pipeTopName);
        // The pipe top follows the room's ceiling now, not a warp of its own (pinned on its own edges).
        WarpMeshXYSkew ownWarp = pipeTop != null ? pipeTop.GetComponent<WarpMeshXYSkew>() : null;
        if (ownWarp != null) {
            ownWarp.enabled = false;
        }
    }

    private void OnDestroy() {
        if (bentMesh == null) {
            return;
        }

        if (Application.isPlaying) {
            Destroy(bentMesh);
        } else {
            DestroyImmediate(bentMesh);
        }
    }

    private void LateUpdate() {
        if (!built && (gaveUp || !TryBuild())) {
            return;
        }

        Follow();
    }

    /// <summary>
    /// Finds the room wall, the pipe top and the body drawing, and builds the bendable body mesh. Returns false
    /// while the (ProBuilder) meshes are not built yet. Must run while everything is at its rest place.
    /// </summary>
    public bool TryBuild() {
        if (built) {
            return true;
        }

        if (pipeTop == null) {
            pipeTop = transform.Find(pipeTopName);
        }

        MeshFilter wall = FindRoomWall(transform);
        body = GetComponent<MeshFilter>();
        MeshRenderer bodyRenderer = GetComponent<MeshRenderer>();
        MeshFilter topFilter = pipeTop != null ? pipeTop.GetComponent<MeshFilter>() : null;
        MeshRenderer topRenderer = pipeTop != null ? pipeTop.GetComponent<MeshRenderer>() : null;
        if (wall == null || body == null || body.sharedMesh == null || bodyRenderer == null
            || bodyRenderer.sharedMaterial == null || topFilter == null || topFilter.sharedMesh == null
            || topRenderer == null || topRenderer.sharedMaterial == null) {
            return false;
        }

        var topCanvas = new MachineArtCanvas(topFilter, topRenderer.sharedMaterial);
        var bodyCanvas = new MachineArtCanvas(body, bodyRenderer.sharedMaterial);
        if (!topCanvas.TryGetPoint(ToFraction(ceilingAnchorPixel), out restAnchorWorld)
            || !TryGetLocalHeight(bodyCanvas, pipeBottomPixelY, out float bottomZ)
            || !TryGetLocalHeight(bodyCanvas, pipeTopPixelY, out float topZ)) {
            gaveUp = true;
            Debug.LogWarning($"[{nameof(WarpCeilingPipe)}] The pipe heights are outside the drawings of {name}.", this);
            return false;
        }

        ceiling = new WarpSurfaceSampler(wall);
        pipeTopRestWorld = pipeTop.position;
        BuildBentMesh(bottomZ, topZ);
        built = true;
        return true;
    }

    /// <summary>Moves the pipe top with the ceiling and bends the pipe drawn on the machine.</summary>
    public void Follow() {
        Vector3 delta = ceiling.Deform(restAnchorWorld) - restAnchorWorld;
        delta.z = 0f; // The wall warps in its own plane: the depth never changes.
        CurrentDelta = delta;

        pipeTop.position = pipeTopRestWorld + delta;

        Vector3 localDelta = transform.InverseTransformVector(delta);
        for (int i = 0; i < restVertices.Length; i++) {
            vertices[i] = restVertices[i] + localDelta * weights[i];
        }

        bentMesh.vertices = vertices;
        bentMesh.RecalculateBounds();
    }

    /// <summary>
    /// The warped wall of the room this object stands in: the closest ancestor (not this object, whose own warp
    /// is off) with an enabled <see cref="WarpMeshXYSkew"/>.
    /// </summary>
    public static MeshFilter FindRoomWall(Transform target) {
        for (Transform level = target != null ? target.parent : null; level != null; level = level.parent) {
            WarpMeshXYSkew warp = level.GetComponent<WarpMeshXYSkew>();
            if (warp == null || !warp.enabled) {
                continue;
            }

            MeshFilter filter = level.GetComponent<MeshFilter>();
            if (filter != null && filter.sharedMesh != null) {
                return filter;
            }
        }

        return null;
    }

    /// <summary>Texture fraction (from the bottom-left corner) of a canvas pixel given from the top-left.</summary>
    public static Vector2 ToFraction(Vector2 pixel) {
        return new Vector2(pixel.x / CanvasWidthPixels, 1f - pixel.y / CanvasHeightPixels);
    }

    /// <summary>
    /// Bend weight of a body vertex at local height <paramref name="z"/>: 0 at the bottom of the pipe (and on the
    /// machine under it), 1 at its top (and above), smooth in between.
    /// </summary>
    public static float BendWeight(float z, float bottomZ, float topZ) {
        // InverseLerp works whichever way the local height axis points; equal heights give 0 (no bend).
        return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(bottomZ, topZ, z));
    }

    private bool TryGetLocalHeight(MachineArtCanvas canvas, float pixelY, out float localZ) {
        localZ = 0f;
        // Any column inside the drawing's mesh: the canvas maps heights the same way everywhere.
        if (!canvas.TryGetPoint(ToFraction(new Vector2(ceilingAnchorPixel.x, pixelY)), out Vector3 world)) {
            return false;
        }

        localZ = transform.InverseTransformPoint(world).z;
        return true;
    }

    /// <summary>
    /// Copy of the body plane with rows across the pipe: two columns (the bend only depends on the height),
    /// UVs interpolated from the original mesh, so the drawing does not change while at rest.
    /// </summary>
    private void BuildBentMesh(float bottomZ, float topZ) {
        Mesh source = body.sharedMesh;
        Vector3[] sourceVertices = source.vertices;
        Vector2[] sourceUvs = source.uv;
        int[] sourceTriangles = source.triangles;
        Bounds bounds = source.bounds;

        var rows = new List<float> { bounds.min.z, bounds.max.z };
        for (int i = 0; i <= bendRows; i++) {
            rows.Add(Mathf.Clamp(Mathf.Lerp(bottomZ, topZ, i / (float)bendRows), bounds.min.z, bounds.max.z));
        }

        rows.Sort();
        for (int i = rows.Count - 1; i > 0; i--) {
            if (rows[i] - rows[i - 1] < 1e-5f) {
                rows.RemoveAt(i);
            }
        }

        float[] columns = { bounds.min.x, bounds.max.x };
        int rowCount = rows.Count;
        restVertices = new Vector3[rowCount * columns.Length];
        vertices = new Vector3[restVertices.Length];
        weights = new float[restVertices.Length];
        var uvs = new Vector2[restVertices.Length];
        var normals = new Vector3[restVertices.Length];
        Vector3 normal = source.normals.Length > 0 ? source.normals[0] : Vector3.up;

        for (int r = 0; r < rowCount; r++) {
            for (int c = 0; c < columns.Length; c++) {
                int index = r * columns.Length + c;
                var point = new Vector3(columns[c], bounds.center.y, rows[r]);
                restVertices[index] = point;
                vertices[index] = point;
                weights[index] = BendWeight(point.z, bottomZ, topZ);
                uvs[index] = SampleUv(sourceVertices, sourceUvs, sourceTriangles, bounds, point);
                normals[index] = normal;
            }
        }

        var triangles = new List<int>();
        bool flip = FacesDown(sourceVertices, sourceTriangles);
        for (int r = 0; r < rowCount - 1; r++) {
            int a = r * 2;
            int b = a + 1;
            int c = a + 2;
            int d = a + 3;
            if (flip) {
                triangles.AddRange(new[] { a, b, c, b, d, c });
            } else {
                triangles.AddRange(new[] { a, c, b, b, c, d });
            }
        }

        bentMesh = new Mesh { name = source.name + " (Ceiling Pipe)" };
        bentMesh.MarkDynamic();
        bentMesh.vertices = vertices;
        bentMesh.uv = uvs;
        bentMesh.normals = normals;
        bentMesh.triangles = triangles.ToArray();
        bentMesh.RecalculateBounds();
        body.sharedMesh = bentMesh;
    }

    /// <summary>True when the source triangles wind so their normal points to local -Y (same winding is kept).</summary>
    private static bool FacesDown(Vector3[] sourceVertices, int[] sourceTriangles) {
        for (int t = 0; t + 2 < sourceTriangles.Length; t += 3) {
            Vector3 cross = Vector3.Cross(sourceVertices[sourceTriangles[t + 1]] - sourceVertices[sourceTriangles[t]],
                sourceVertices[sourceTriangles[t + 2]] - sourceVertices[sourceTriangles[t]]);
            if (Mathf.Abs(cross.y) > 1e-8f) {
                return cross.y < 0f;
            }
        }

        return false;
    }

    private static Vector2 SampleUv(Vector3[] sourceVertices, Vector2[] sourceUvs, int[] sourceTriangles,
        Bounds bounds, Vector3 point) {
        // Pull the point a hair inside the plane so border points are always found.
        Vector2 inside = new Vector2(
            Mathf.Lerp(point.x, bounds.center.x, 1e-4f),
            Mathf.Lerp(point.z, bounds.center.z, 1e-4f));
        if (sourceUvs.Length == sourceVertices.Length
            && WarpSurfaceBinding.TryLocate(sourceVertices, sourceTriangles, inside,
                out int a, out int b, out int c, out Vector3 w)) {
            return sourceUvs[a] * w.x + sourceUvs[b] * w.y + sourceUvs[c] * w.z;
        }

        return Vector2.zero;
    }
}
