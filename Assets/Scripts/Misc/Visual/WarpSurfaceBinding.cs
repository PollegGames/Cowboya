using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Glues a <see cref="WarpSurfaceFollower"/> to the warped mesh right under it, at the place it already
/// occupies: the object's position is projected on the mesh plane (local X/Z, the plane
/// <see cref="WarpMeshXYSkew"/> deforms) and stored as a triangle and barycentric weights.
/// Must run on undeformed meshes, so only outside Play mode.
/// </summary>
public static class WarpSurfaceBinding {
    private const string WarpInstanceSuffix = "(Warp Instance)";
    private const float InsideTolerance = -1e-4f;

    /// <summary>
    /// Finds the warped surface the target sits on: the closest one in the hierarchy (searching the
    /// parent's subtree first, then each ancestor's) whose mesh covers the target in its plane. When
    /// several surfaces of the same level cover it, the one whose plane is nearest wins.
    /// </summary>
    public static MeshFilter FindSurface(Transform target) {
        if (target == null) {
            return null;
        }

        for (Transform level = target.parent; level != null; level = level.parent) {
            MeshFilter best = null;
            float bestDistance = float.MaxValue;
            foreach (WarpMeshXYSkew warp in level.GetComponentsInChildren<WarpMeshXYSkew>(true)) {
                if (warp.transform == target || warp.transform.IsChildOf(target)) {
                    continue;
                }

                MeshFilter filter = warp.GetComponent<MeshFilter>();
                if (!TryProject(filter, target.position, out _, out _, out _, out _, out float distance)) {
                    continue;
                }

                if (distance < bestDistance) {
                    best = filter;
                    bestDistance = distance;
                }
            }

            if (best != null) {
                return best;
            }
        }

        return null;
    }

    /// <summary>
    /// Binds the follower to <paramref name="surface"/> at the follower's current position (or to the
    /// surface found by <see cref="FindSurface"/> when it is null). Returns false with a reason when the
    /// surface is missing, already warped (Play mode) or does not cover the object.
    /// </summary>
    public static bool TryBind(WarpSurfaceFollower follower, MeshFilter surface, out string error) {
        error = null;
        if (follower == null) {
            error = "No follower.";
            return false;
        }

        if (Application.isPlaying) {
            error = "Binding needs the undeformed mesh: do it outside Play mode.";
            return false;
        }

        if (surface == null) {
            surface = FindSurface(follower.transform);
        }

        if (surface == null || surface.sharedMesh == null) {
            error = $"No warped surface (WarpMeshXYSkew) under '{follower.name}' in its parents' hierarchy.";
            return false;
        }

        if (surface.sharedMesh.name.EndsWith(WarpInstanceSuffix)) {
            error = $"'{surface.name}' shows a warped mesh instance, not its original mesh.";
            return false;
        }

        if (!TryProject(surface, follower.transform.position, out int a, out int b, out int c, out Vector3 weights, out _)) {
            error = $"'{follower.name}' is outside the mesh of '{surface.name}' (in its local X/Z plane).";
            return false;
        }

        follower.Bind(surface, a, b, c, weights, surface.sharedMesh.vertices);
        return true;
    }

    /// <summary>
    /// The warped surface of the room the target belongs to: the closest ancestor (the target included) that
    /// carries a <see cref="WarpMeshXYSkew"/> itself. Unlike <see cref="FindSurface"/>, machine parts drawn over
    /// the wall (a spawn background, a door) are never picked. Null when no ancestor is warped.
    /// </summary>
    public static MeshFilter FindOwnerSurface(Transform target) {
        for (Transform level = target; level != null; level = level.parent) {
            if (level.GetComponent<WarpMeshXYSkew>() != null) {
                MeshFilter filter = level.GetComponent<MeshFilter>();
                if (filter != null && filter.sharedMesh != null) {
                    return filter;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Binds the follower to the surface at the follower's current position, using the surface's undeformed
    /// vertices (<see cref="WarpMeshXYSkew.RestVertices"/>), so it also works in Play mode once the warp runs.
    /// The object must be at its rest place (where it sits on the undeformed surface) when this is called.
    /// </summary>
    public static bool TryBindToRest(WarpSurfaceFollower follower, MeshFilter surface) {
        if (follower == null || surface == null || surface.sharedMesh == null) {
            return false;
        }

        WarpMeshXYSkew warp = surface.GetComponent<WarpMeshXYSkew>();
        Vector3[] rest = warp != null ? warp.RestVertices : surface.sharedMesh.vertices;
        if (rest == null) {
            return false;
        }

        Vector3 local = surface.transform.InverseTransformPoint(follower.transform.position);
        if (!TryLocate(rest, surface.sharedMesh.triangles, new Vector2(local.x, local.z),
                out int a, out int b, out int c, out Vector3 weights)) {
            return false;
        }

        follower.Bind(surface, a, b, c, weights, rest);
        return true;
    }

    /// <summary>
    /// Locates a point given in the mesh's local X/Z plane: the triangle covering it and its barycentric
    /// weights. Triangles that are degenerate in that plane are skipped.
    /// </summary>
    public static bool TryLocate(IList<Vector3> vertices, IList<int> triangles, Vector2 localXZ,
        out int a, out int b, out int c, out Vector3 weights) {
        a = b = c = 0;
        weights = Vector3.zero;
        if (vertices == null || triangles == null) {
            return false;
        }

        for (int t = 0; t + 2 < triangles.Count; t += 3) {
            int i0 = triangles[t];
            int i1 = triangles[t + 1];
            int i2 = triangles[t + 2];
            if (TryBarycentric(localXZ, ToXZ(vertices[i0]), ToXZ(vertices[i1]), ToXZ(vertices[i2]), out weights)) {
                a = i0;
                b = i1;
                c = i2;
                return true;
            }
        }

        return false;
    }

    private static bool TryProject(MeshFilter surface, Vector3 worldPoint,
        out int a, out int b, out int c, out Vector3 weights, out float planeDistance) {
        a = b = c = 0;
        weights = Vector3.zero;
        planeDistance = float.MaxValue;
        if (surface == null || surface.sharedMesh == null) {
            return false;
        }

        Mesh mesh = surface.sharedMesh;
        Vector3[] vertices = mesh.vertices;
        Vector3 local = surface.transform.InverseTransformPoint(worldPoint);
        if (!TryLocate(vertices, mesh.triangles, new Vector2(local.x, local.z), out a, out b, out c, out weights)) {
            return false;
        }

        Vector3 onSurface = vertices[a] * weights.x + vertices[b] * weights.y + vertices[c] * weights.z;
        planeDistance = Vector3.Distance(worldPoint, surface.transform.TransformPoint(onSurface));
        return true;
    }

    private static Vector2 ToXZ(Vector3 v) {
        return new Vector2(v.x, v.z);
    }

    private static bool TryBarycentric(Vector2 p, Vector2 a, Vector2 b, Vector2 c, out Vector3 weights) {
        weights = Vector3.zero;
        Vector2 v0 = b - a;
        Vector2 v1 = c - a;
        Vector2 v2 = p - a;
        float denominator = v0.x * v1.y - v1.x * v0.y;
        if (Mathf.Abs(denominator) < 1e-9f) {
            return false;
        }

        float v = (v2.x * v1.y - v1.x * v2.y) / denominator;
        float w = (v0.x * v2.y - v2.x * v0.y) / denominator;
        float u = 1f - v - w;
        if (u < InsideTolerance || v < InsideTolerance || w < InsideTolerance) {
            return false;
        }

        weights = new Vector3(u, v, w);
        return true;
    }
}
