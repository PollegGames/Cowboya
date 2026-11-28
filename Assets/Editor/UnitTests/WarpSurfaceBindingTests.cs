using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public class WarpSurfaceBindingTests {
    // 4x4 grid in the local X/Z plane: the outer ring is pinned by the warp, the 4 middle vertices move.
    private static readonly float[] GridCoordinates = { -3f, -1f, 1f, 3f };
    private static readonly Vector3 WarpShift = new Vector3(1f, 0f, 0.5f);

    private readonly List<Object> created = new List<Object>();

    [TearDown]
    public void TearDown() {
        foreach (Object target in created) {
            if (target != null) {
                Object.DestroyImmediate(target);
            }
        }

        created.Clear();
    }

    [Test]
    public void InteriorPoint_FollowsTheFullWarpShift() {
        MeshFilter surface = CreateSurface("Room", null);
        Transform point = CreatePoint(surface.transform, new Vector3(0f, 0.3f, 0.5f));
        Vector3 start = point.position;

        WarpSurfaceFollower follower = point.gameObject.AddComponent<WarpSurfaceFollower>();
        Assert.IsTrue(WarpSurfaceBinding.TryBind(follower, null, out string error), error);
        Assert.That(Vector3.Distance(start, follower.RestPosition), Is.LessThan(1e-4f), "Binding must not move the object.");

        ApplyWarp(surface);
        follower.Follow();

        AssertNear(start + surface.transform.TransformVector(WarpShift), point.position);
    }

    [Test]
    public void EdgeRingPoint_FollowsAPartOfTheShift() {
        MeshFilter surface = CreateSurface("Room", null);
        // Halfway between the pinned edge (x = -3) and the first moving column (x = -1).
        Transform point = CreatePoint(surface.transform, new Vector3(-2f, 0.3f, 0f));
        Vector3 start = point.position;

        WarpSurfaceFollower follower = point.gameObject.AddComponent<WarpSurfaceFollower>();
        Assert.IsTrue(WarpSurfaceBinding.TryBind(follower, surface, out string error), error);

        ApplyWarp(surface);
        follower.Follow();

        AssertNear(start + surface.transform.TransformVector(WarpShift * 0.5f), point.position);
    }

    [Test]
    public void BindingMadeInAnUnrotatedPrefab_StaysCorrectUnderARotatedRoom() {
        // A machine prefab is bound with an identity root, then nested in a room turned -90 degrees on X.
        Transform machine = new GameObject("Machine").transform;
        created.Add(machine.gameObject);
        MeshFilter surface = CreateSurface("MachineArt", machine);
        Transform point = CreatePoint(machine, new Vector3(0.5f, -0.3f, 0.5f));

        WarpSurfaceFollower follower = point.gameObject.AddComponent<WarpSurfaceFollower>();
        Assert.IsTrue(WarpSurfaceBinding.TryBind(follower, surface, out string error), error);

        machine.rotation = Quaternion.Euler(-90f, 0f, 0f);
        machine.position = new Vector3(10f, 2f, 0f);
        Vector3 placed = point.position;
        follower.Follow();

        AssertNear(placed, point.position);
    }

    [Test]
    public void PointOutsideTheMesh_IsNotBound() {
        MeshFilter surface = CreateSurface("Room", null);
        Transform point = CreatePoint(surface.transform, new Vector3(5f, 0f, 0f));
        WarpSurfaceFollower follower = point.gameObject.AddComponent<WarpSurfaceFollower>();

        Assert.IsFalse(WarpSurfaceBinding.TryBind(follower, surface, out string error));
        StringAssert.Contains("outside", error);
        Assert.IsNull(WarpSurfaceBinding.FindSurface(point));
    }

    [Test]
    public void WarpedMeshInstance_IsRefused() {
        MeshFilter surface = CreateSurface("Room", null);
        surface.sharedMesh.name += " (Warp Instance)";
        Transform point = CreatePoint(surface.transform, Vector3.zero);
        WarpSurfaceFollower follower = point.gameObject.AddComponent<WarpSurfaceFollower>();

        Assert.IsFalse(WarpSurfaceBinding.TryBind(follower, surface, out string error));
        StringAssert.Contains("warped mesh instance", error);
    }

    [Test]
    public void FindSurface_PrefersTheClosestSurfaceInTheHierarchy() {
        MeshFilter room = CreateSurface("Room", null);
        Transform machine = new GameObject("Machine").transform;
        machine.SetParent(room.transform, false);
        MeshFilter machineArt = CreateSurface("MachineArt", machine);
        machineArt.transform.localPosition = new Vector3(0f, -0.1f, 0f);

        Transform machinePoint = CreatePoint(machine, new Vector3(0.5f, -0.2f, 0f));
        Transform roomPoint = CreatePoint(room.transform, new Vector3(0.5f, 0.2f, 0f));

        Assert.AreSame(machineArt, WarpSurfaceBinding.FindSurface(machinePoint));
        Assert.AreSame(room, WarpSurfaceBinding.FindSurface(roomPoint),
            "From the room level both surfaces cover the point: the nearest plane wins.");
    }

    private MeshFilter CreateSurface(string name, Transform parent) {
        var go = new GameObject(name);
        if (parent == null) {
            created.Add(go);
            go.transform.rotation = Quaternion.Euler(-90f, 0f, 0f); // Like the room quads.
        }
        else {
            go.transform.SetParent(parent, false);
        }

        MeshFilter filter = go.AddComponent<MeshFilter>();
        filter.sharedMesh = CreateGridMesh();
        go.AddComponent<WarpMeshXYSkew>();
        return filter;
    }

    private Mesh CreateGridMesh() {
        int count = GridCoordinates.Length;
        var vertices = new Vector3[count * count];
        for (int iz = 0; iz < count; iz++) {
            for (int ix = 0; ix < count; ix++) {
                vertices[iz * count + ix] = new Vector3(GridCoordinates[ix], 0f, GridCoordinates[iz]);
            }
        }

        var triangles = new List<int>();
        for (int iz = 0; iz < count - 1; iz++) {
            for (int ix = 0; ix < count - 1; ix++) {
                int i = iz * count + ix;
                triangles.AddRange(new[] { i, i + count, i + 1, i + 1, i + count, i + count + 1 });
            }
        }

        var mesh = new Mesh { name = "Grid" };
        mesh.vertices = vertices;
        mesh.triangles = triangles.ToArray();
        created.Add(mesh);
        return mesh;
    }

    /// <summary>Moves the interior vertices like <see cref="WarpMeshXYSkew"/> does (edges pinned).</summary>
    private static void ApplyWarp(MeshFilter surface) {
        Vector3[] vertices = surface.sharedMesh.vertices;
        float min = GridCoordinates[0];
        float max = GridCoordinates[GridCoordinates.Length - 1];
        for (int i = 0; i < vertices.Length; i++) {
            Vector3 v = vertices[i];
            bool edge = Mathf.Approximately(v.x, min) || Mathf.Approximately(v.x, max)
                || Mathf.Approximately(v.z, min) || Mathf.Approximately(v.z, max);
            if (!edge) {
                vertices[i] = v + WarpShift;
            }
        }

        surface.sharedMesh.vertices = vertices;
    }

    private static Transform CreatePoint(Transform parent, Vector3 localPosition) {
        Transform point = new GameObject("Point").transform;
        point.SetParent(parent, false);
        point.localPosition = localPosition;
        return point;
    }

    private static void AssertNear(Vector3 expected, Vector3 actual) {
        Assert.That(Vector3.Distance(expected, actual), Is.LessThan(1e-4f), $"Expected {expected}, got {actual}.");
    }
}
