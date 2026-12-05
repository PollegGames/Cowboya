using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Moves any point of a surface warped by <see cref="WarpMeshXYSkew"/> the way the drawing under it moves.
/// Unlike <see cref="WarpSurfaceFollower"/> (bound once to a fixed point), the point can change every frame:
/// for objects that travel over the drawing, such as the cubes carried by a drawn conveyor.
/// </summary>
public sealed class WarpSurfaceSampler {
    private readonly MeshFilter surface;
    private readonly List<Vector3> currentVertices = new List<Vector3>();
    private Vector3[] restVertices;
    private int[] triangles;
    private Mesh readMesh;
    private int readFrame = -1;

    public WarpSurfaceSampler(MeshFilter warpedSurface) {
        surface = warpedSurface;
    }

    /// <summary>The surface the points are moved with.</summary>
    public MeshFilter Surface => surface;

    /// <summary>
    /// Where the drawing that sits at <paramref name="restWorld"/> on the undeformed surface is now (world).
    /// Points outside the surface, or a surface without a warp, are returned unchanged.
    /// </summary>
    public Vector3 Deform(Vector3 restWorld) {
        if (!TryPrepare()) {
            return restWorld;
        }

        Vector3 local = surface.transform.InverseTransformPoint(restWorld);
        if (!WarpSurfaceBinding.TryLocate(restVertices, triangles, new Vector2(local.x, local.z),
                out int a, out int b, out int c, out Vector3 weights)) {
            return restWorld;
        }

        List<Vector3> current = ReadCurrentVertices();
        if (current.Count != restVertices.Length) {
            return restWorld;
        }

        Vector3 rest = restVertices[a] * weights.x + restVertices[b] * weights.y + restVertices[c] * weights.z;
        Vector3 now = current[a] * weights.x + current[b] * weights.y + current[c] * weights.z;
        return surface.transform.TransformPoint(local + (now - rest));
    }

    private bool TryPrepare() {
        if (surface == null || surface.sharedMesh == null) {
            return false;
        }

        if (restVertices != null) {
            return true;
        }

        WarpMeshXYSkew warp = surface.GetComponent<WarpMeshXYSkew>();
        if (warp == null) {
            return false;
        }

        restVertices = warp.RestVertices;
        if (restVertices == null) {
            return false;
        }

        triangles = surface.sharedMesh.triangles;
        return true;
    }

    private List<Vector3> ReadCurrentVertices() {
        Mesh mesh = surface.sharedMesh;
        if (mesh != readMesh || readFrame != Time.frameCount || !Application.isPlaying) {
            readMesh = mesh;
            readFrame = Time.frameCount;
            mesh.GetVertices(currentVertices);
        }

        return currentVertices;
    }
}
