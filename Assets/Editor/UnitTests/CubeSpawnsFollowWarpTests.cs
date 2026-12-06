using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Docs/A_Corriger.md points 23/39, 27 and 38 (playtests of 2026-12-05 and 2026-12-06): garage cubes stay glued
/// to the warped garage drawing, and the conveyor cubes appear and disappear on the orange panels drawn at both
/// ends of the belt while following the warped belt.
/// </summary>
public class CubeSpawnsFollowWarpTests {
    // Orange panels of ConveyorLeftRight.png, in the belt mesh's local X (Conveyor_Material tiling and offset).
    private const float LeftPanelMinX = -16.4f;
    private const float LeftPanelMaxX = -14.9f;
    private const float RightPanelMinX = 14.6f;
    private const float RightPanelMaxX = 16.1f;

    private readonly List<Object> created = new List<Object>();

    [TearDown]
    public void TearDown() {
        for (int i = created.Count - 1; i >= 0; i--) {
            if (created[i] != null) {
                Object.DestroyImmediate(created[i]);
            }
        }

        created.Clear();
    }

    // ---------- 23 / 39. Cubes stored in the garage follow the garage drawing ----------

    [Test]
    public void GarageStorage_SlotsAndStoredCubesMoveWithTheWarpedGarage() {
        MeshFilter background = CreateWarpedGrid("Background", out Mesh mesh);
        var garage = new GameObject("GarageCubes");
        created.Add(garage);
        background.transform.SetParent(garage.transform, true);
        var slotsRoot = new GameObject("Slots").transform;
        slotsRoot.SetParent(garage.transform, false);
        var slots = new Transform[GarageCubeStorage.Capacity];
        for (int i = 0; i < slots.Length; i++) {
            slots[i] = new GameObject($"Slot_{i:00}").transform;
            slots[i].SetParent(slotsRoot, false);
            slots[i].position = new Vector3(i % 3 - 1f, i / 3 - 1f, 0.1f);
        }

        // ROOM_Garage put a (disabled) MoveWithPlayerPosition on the slots: it must never fight the follower.
        MoveWithPlayerPosition mover = slots[4].gameObject.AddComponent<MoveWithPlayerPosition>();
        GarageCubeStorage storage = garage.AddComponent<GarageCubeStorage>();
        storage.ConfigureSlots(slots);
        var storedCube = new GameObject("StoredCube").transform;
        storedCube.SetParent(slots[4], false);
        storedCube.localPosition = new Vector3(0f, 0.2f, 0f);

        Assert.AreEqual(GarageCubeStorage.Capacity, storage.GlueSlotsToSurface(), "Every slot is glued to the garage.");
        Assert.IsFalse(mover.enabled, "MoveWithPlayerPosition no longer moves a glued slot.");

        Vector3[] before = new Vector3[slots.Length];
        for (int i = 0; i < slots.Length; i++) {
            Assert.AreSame(background, slots[i].GetComponent<WarpSurfaceFollower>().Surface, slots[i].name);
            before[i] = slots[i].position;
        }

        Vector3 cubeBefore = storedCube.position;
        Vector3 offset = new Vector3(1.5f, 0f, 0.4f); // Garage-local: right and up on screen.
        Deform(mesh, offset);
        Vector3 expected = background.transform.TransformVector(offset);
        for (int i = 0; i < slots.Length; i++) {
            slots[i].GetComponent<WarpSurfaceFollower>().Follow();
            Assert.Less(Vector3.Distance(before[i] + expected, slots[i].position), 0.001f,
                $"{slots[i].name} moves with the garage drawing.");
        }

        Assert.Less(Vector3.Distance(cubeBefore + expected, storedCube.position), 0.001f,
            "The stored cube moves with its slot.");
    }

    [Test]
    public void GarageRoom_AllSlotsAreGluedToTheGarageBackground() {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Prefabs/Map/ROOM_Garage.prefab");
        var room = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        created.Add(room);
        GarageCubeStorage storage = room.GetComponentInChildren<GarageCubeStorage>(true);
        Assert.IsNotNull(storage);
        foreach (WarpMeshXYSkew warp in storage.GetComponentsInChildren<WarpMeshXYSkew>(true)) {
            BatteryMachinePrefabBaker.RebuildProBuilderMesh(warp.gameObject);
        }

        MeshFilter background = storage.transform.Find("Background").GetComponent<MeshFilter>();
        Assert.AreEqual(GarageCubeStorage.Capacity, storage.GlueSlotsToSurface(),
            "Every slot sits over the garage drawing.");
        foreach (Transform slot in storage.Slots) {
            Assert.AreSame(background, slot.GetComponent<WarpSurfaceFollower>().Surface, slot.name);
        }
    }

    // ---------- 27. White cubes appear and leave on the orange panels of the garage belt ----------

    [Test]
    public void GarageBelt_SpawnAndExitAreOnTheOrangePanels() {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Resources/Prefabs/Map/Basic/Machines/ConveyorGarageWork.prefab");
        GarageCubeConveyorController conveyor = prefab.GetComponent<GarageCubeConveyorController>();
        Transform spawn = GetField<Transform>(conveyor, "spawnPoint");
        Transform exit = GetField<Transform>(conveyor, "exitPoint");

        // No stale WarpSurfaceFollower binding: the authored place is the place on the undeformed belt.
        Assert.IsNull(spawn.GetComponent<WarpSurfaceFollower>());
        Assert.IsNull(exit.GetComponent<WarpSurfaceFollower>());
        AssertOnPanel(prefab.transform, spawn.position, LeftPanelMinX, LeftPanelMaxX, "spawn");
        AssertOnPanel(prefab.transform, exit.position, RightPanelMinX, RightPanelMaxX, "exit");
    }

    // ---------- 38. Work room belt: orange panels and warped belt ----------

    [Test]
    public void WorkRoomBelt_FollowsTheConveyorDrawing_AndUsesTheOrangePanels() {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Prefabs/Map/ROOM_Work.prefab");
        var room = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        created.Add(room);
        CubeConveyorController conveyor = room.GetComponentInChildren<CubeConveyorController>(true);
        Transform belt = room.transform.Find("ConveyorWork");
        Assert.IsNotNull(conveyor);
        Assert.IsNotNull(belt);

        Assert.AreSame(belt.GetComponent<MeshFilter>(), GetField<MeshFilter>(conveyor, "beltSurface"),
            "The work room cubes follow the warped belt drawing.");
        AssertOnPanel(belt, conveyor.SpawnRestPosition, LeftPanelMinX, LeftPanelMaxX, "spawn");
        AssertOnPanel(belt, conveyor.ExitRestPosition, RightPanelMinX, RightPanelMaxX, "exit");
    }

    [Test]
    public void WorkConveyor_ShowsTheCubeOnTheWarpedBelt_AndKeepsItsAuthoredPath() {
        MeshFilter surface = CreateWarpedGrid("ConveyorWork", out Mesh mesh);
        CubeConveyorController conveyor = CreateConveyor(surface, out Transform spawnPoint, out Transform exit);

        conveyor.BeginConveyor();
        CubePickup cube = conveyor.CurrentCube;
        Assert.IsNotNull(cube);
        created.Add(cube.gameObject);
        Assert.AreSame(conveyor.transform, cube.transform.parent, "The conveyor carries the cube.");
        Assert.AreEqual(-5f, cube.transform.position.x, 0.001f, "The cube appears on the spawn point.");

        // MoveWithPlayerPosition moves the points afterwards: the cube path stays on the authored belt.
        spawnPoint.position += new Vector3(3f, 0f, 0f);
        exit.position += new Vector3(-3f, 0f, 0f);
        Vector3 offset = new Vector3(1.5f, 0f, 0.4f);
        Deform(mesh, offset);
        conveyor.StepMovement(1f);

        Vector3 rest = conveyor.CubeRestPosition;
        Assert.AreEqual(-4f, rest.x, 0.001f, "The cube advances on the undeformed belt.");
        Vector3 expected = rest + surface.transform.TransformVector(offset);
        Assert.Less(Vector2.Distance(expected, cube.transform.position), 0.01f,
            $"The cube is shown on the warped belt: expected {expected}, got {cube.transform.position}.");
        Assert.AreEqual(rest.z, cube.transform.position.z, 0.0001f, "The cube keeps its actor depth.");

        conveyor.SetPaused(true);
        Deform(mesh, -offset);
        conveyor.StepMovement(1f);
        typeof(CubeConveyorController).GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(conveyor, null);
        Assert.AreEqual(-4f, conveyor.CubeRestPosition.x, 0.001f, "A stopped belt keeps its cube parked.");
        Assert.Less(Vector2.Distance(rest, cube.transform.position), 0.01f, "A parked cube still follows the drawing.");
    }

    [Test]
    public void WorkConveyor_RemovesTheCubeAtTheAuthoredExit() {
        MeshFilter surface = CreateWarpedGrid("ConveyorWork", out _);
        CubeConveyorController conveyor = CreateConveyor(surface, out _, out Transform exit);
        conveyor.BeginConveyor();
        CubePickup cube = conveyor.CurrentCube;
        created.Add(cube.gameObject);
        int processed = 0;
        conveyor.OnCubeProcessed += () => processed++;

        exit.position += new Vector3(20f, 0f, 0f); // Moved by MoveWithPlayerPosition: ignored.
        conveyor.StepMovement(10f);

        Assert.IsFalse(conveyor.HasCube, "The cube leaves the belt at the authored exit.");
        Assert.AreEqual(1, processed);
    }

    private CubeConveyorController CreateConveyor(MeshFilter surface, out Transform spawnPoint, out Transform exit) {
        var conveyorObject = new GameObject("CubeConveyorController");
        created.Add(conveyorObject);
        CubeConveyorController conveyor = conveyorObject.AddComponent<CubeConveyorController>();
        CubeSpawner spawner = conveyorObject.AddComponent<CubeSpawner>();
        spawnPoint = new GameObject("SpawnPoint").transform;
        spawnPoint.SetParent(conveyorObject.transform, false);
        spawnPoint.localPosition = new Vector3(-5f, 0f, 0f);
        exit = new GameObject("ExitPoint").transform;
        exit.SetParent(conveyorObject.transform, false);
        exit.localPosition = new Vector3(5f, 0f, 0f);
        SetField(spawner, "normalCubePrefab", CreateCube(new Vector3(100f, 100f, 0f)));
        SetField(conveyor, "cubeSpawner", spawner);
        SetField(conveyor, "spawnPoint", spawnPoint);
        SetField(conveyor, "exitPoint", exit);
        SetField(conveyor, "speed", 1f);
        SetField(conveyor, "beltSurface", surface);
        return conveyor;
    }

    private static void AssertOnPanel(Transform belt, Vector3 worldPoint, float minX, float maxX, string label) {
        float x = belt.InverseTransformPoint(worldPoint).x;
        Assert.That(x, Is.InRange(minX, maxX), $"The belt {label} point (belt-local x {x}) is on its orange panel.");
    }

    /// <summary>
    /// A 21 x 5 grid (X from -10 to 10, Z from -2 to 2) with a <see cref="WarpMeshXYSkew"/> that has not
    /// started: the mesh is the undeformed one, as in Edit Mode.
    /// </summary>
    private MeshFilter CreateWarpedGrid(string name, out Mesh mesh) {
        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        const int columns = 21;
        const int rows = 5;
        for (int z = 0; z < rows; z++) {
            for (int x = 0; x < columns; x++) {
                vertices.Add(new Vector3(x - 10f, 0f, z - 2f));
            }
        }

        for (int z = 0; z < rows - 1; z++) {
            for (int x = 0; x < columns - 1; x++) {
                int i = z * columns + x;
                triangles.AddRange(new[] { i, i + columns, i + 1, i + 1, i + columns, i + columns + 1 });
            }
        }

        mesh = new Mesh { name = name };
        mesh.SetVertices(vertices);
        mesh.SetTriangles(triangles, 0);
        created.Add(mesh);

        var go = new GameObject(name);
        created.Add(go);
        go.transform.rotation = Quaternion.Euler(-90f, 0f, 0f); // As the rooms: local Z is up on screen.
        MeshFilter filter = go.AddComponent<MeshFilter>();
        filter.sharedMesh = mesh;
        go.AddComponent<WarpMeshXYSkew>();
        return filter;
    }

    /// <summary>Moves the interior vertices (not on the bounding box) as <see cref="WarpMeshXYSkew"/> does.</summary>
    private static void Deform(Mesh mesh, Vector3 offset) {
        Vector3[] vertices = mesh.vertices;
        Bounds bounds = mesh.bounds;
        for (int i = 0; i < vertices.Length; i++) {
            Vector3 v = vertices[i];
            bool edge = Mathf.Approximately(v.x, bounds.min.x) || Mathf.Approximately(v.x, bounds.max.x)
                || Mathf.Approximately(v.z, bounds.min.z) || Mathf.Approximately(v.z, bounds.max.z);
            if (!edge) {
                vertices[i] = v + new Vector3(offset.x, 0f, offset.z);
            }
        }

        mesh.vertices = vertices;
    }

    private CubePickup CreateCube(Vector3 position) {
        var go = new GameObject("Cube");
        created.Add(go);
        go.transform.position = position;
        go.AddComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Kinematic;
        go.AddComponent<TargetJoint2D>();
        go.AddComponent<BoxCollider2D>();
        CubePickup cube = go.AddComponent<CubePickup>();
        typeof(CubePickup).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(cube, null);
        return cube;
    }

    private static T GetField<T>(object target, string name) where T : class {
        FieldInfo field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(field, name);
        return field.GetValue(target) as T;
    }

    private static void SetField(object target, string name, object value) {
        FieldInfo field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(field, name);
        field.SetValue(target, value);
    }
}
