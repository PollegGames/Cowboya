using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Display and depth fixes of Docs/A_Corriger.md, lot 1 (playtest of 2026-12-03): objects that must follow the
/// warped drawing of their room, and actors (held cubes, spawned robots) that must be drawn in front of machines.
/// </summary>
public class DisplayDepthFixesTests {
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

    // ---------- 1. White cube conveyor: the cube follows the drawn belt ----------

    [Test]
    public void Sampler_MovesAnInteriorPointWithTheWarp_AndKeepsPinnedEdges() {
        MeshFilter surface = CreateWarpedGrid("Belt", out Mesh mesh);
        var sampler = new WarpSurfaceSampler(surface);
        Vector3 interior = surface.transform.TransformPoint(new Vector3(0f, 0f, 0f));
        Vector3 edge = surface.transform.TransformPoint(new Vector3(-10f, 0f, 0f));
        Assert.AreEqual(interior, sampler.Deform(interior), "Undeformed surface: no move.");

        Vector3 offset = new Vector3(2f, 0f, 0.5f);
        Deform(mesh, offset);

        Assert.Less(Vector3.Distance(surface.transform.TransformPoint(offset), sampler.Deform(interior)), 0.001f,
            "An interior point moves with the drawing.");
        Assert.Less(Vector3.Distance(edge, sampler.Deform(edge)), 0.001f, "Pinned edges do not move.");
    }

    [Test]
    public void GarageConveyor_ShowsTheCarriedCubeOnTheWarpedBelt() {
        MeshFilter surface = CreateWarpedGrid("ConveyorGarageWork", out Mesh mesh);
        GarageCubeConveyorController conveyor = surface.gameObject.AddComponent<GarageCubeConveyorController>();
        Transform exit = new GameObject("Exit").transform;
        created.Add(exit.gameObject);
        exit.position = new Vector3(10f, 0f, 0f);
        CubePickup cube = CreateCube(Vector3.zero);
        SetField(conveyor, "exitPoint", exit);
        SetField(conveyor, "speed", 1f);
        SetField(conveyor, "beltSurface", surface);
        SetField(conveyor, "currentCube", cube);

        conveyor.StepMovement(0.001f); // Takes the cube on the belt.
        Vector3 offset = new Vector3(1.5f, 0f, 0.4f);
        Deform(mesh, offset);
        conveyor.StepMovement(1f);

        Vector3 rest = conveyor.CubeRestPosition;
        Assert.AreEqual(1.001f, rest.x, 0.01f, "The cube advances on the undeformed belt.");
        Vector3 expected = rest + surface.transform.TransformVector(offset);
        Assert.Less(Vector2.Distance(expected, cube.transform.position), 0.01f,
            $"The cube is shown on the warped belt: expected {expected}, got {cube.transform.position}.");
        SetField(conveyor, "currentCube", null);
    }

    // ---------- 2. A held cube is an actor ----------

    [Test]
    public void GrabbedCube_TakesTheDepthOfTheHandHoldingIt() {
        CubePickup cube = CreateCube(new Vector3(1f, 2f, -0.01f)); // Conveyor cube, close to the wall.
        Transform hand = new GameObject("Hand").transform;
        created.Add(hand.gameObject);
        hand.position = new Vector3(0f, 0f, -0.35f);

        cube.OnGrab(hand);

        Assert.AreEqual(-0.35f, cube.transform.position.z, 0.0001f, "Held cube at the actor (hand) depth.");
        Assert.AreEqual(1f, cube.transform.position.x, 0.0001f);

        cube.OnRelease(Vector2.zero);
        Assert.AreEqual(-0.35f, cube.transform.position.z, 0.0001f, "A dropped cube stays in front of the machines.");
    }

    // ---------- 4. Colored cubes of the work room conveyor stay in the room ----------

    [Test]
    public void WorkConveyor_CubeDoesNotJumpWithTheMovingSpawnPoint() {
        var conveyorObject = new GameObject("CubeConveyorController");
        created.Add(conveyorObject);
        CubeConveyorController conveyor = conveyorObject.AddComponent<CubeConveyorController>();
        CubeSpawner spawner = conveyorObject.AddComponent<CubeSpawner>();
        Transform spawnPoint = new GameObject("SpawnPoint").transform;
        spawnPoint.SetParent(conveyorObject.transform, false);
        spawnPoint.localPosition = new Vector3(-5f, 0f, 0f);
        Transform exit = new GameObject("ExitPoint").transform;
        exit.SetParent(conveyorObject.transform, false);
        exit.localPosition = new Vector3(5f, 0f, 0f);
        CubePickup template = CreateCube(new Vector3(100f, 100f, 0f));
        SetField(spawner, "normalCubePrefab", template);
        SetField(conveyor, "cubeSpawner", spawner);
        SetField(conveyor, "spawnPoint", spawnPoint);
        SetField(conveyor, "exitPoint", exit);

        conveyor.BeginConveyor();
        CubePickup cube = conveyor.CurrentCube;
        Assert.IsNotNull(cube);
        created.Add(cube.gameObject);
        Vector3 spawned = cube.transform.position;

        // The player leaves the room: MoveWithPlayerPosition puts the spawn point back on its base, far away.
        spawnPoint.position += new Vector3(15f, 0f, 0f);

        Assert.AreSame(conveyorObject.transform, cube.transform.parent, "The conveyor carries the cube.");
        Assert.AreEqual(spawned, cube.transform.position, "The cube stays on the belt.");
    }

    // ---------- 3. The wall socket follows the room ----------

    [TestCase("ROOM_resting.prefab")]
    [TestCase("ROOM_security.prefab")]
    [TestCase("ROOM_Spawning.prefab")]
    public void Room_SocketIsGluedToTheRoomWall_AndMovesWithItsWarp(string roomName) {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Prefabs/Map/" + roomName);
        var room = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        created.Add(room);
        MeshFilter wall = room.GetComponent<MeshFilter>();
        Assert.IsNotNull(room.GetComponent<WarpMeshXYSkew>(), roomName + " has a warped wall.");
        if (wall.sharedMesh == null) {
            BatteryMachinePrefabBaker.RebuildProBuilderMesh(room);
        }

        Mesh wallMesh = Object.Instantiate(wall.sharedMesh); // Never touch the asset mesh.
        created.Add(wallMesh);
        wall.sharedMesh = wallMesh;

        MachinePowerCable cable = room.GetComponentInChildren<MachinePowerCable>(true);
        BatteryMachinePrefabBaker.RebuildProBuilderMesh(cable.DrawingBody.gameObject);
        Assert.IsTrue(cable.TryBuild(), roomName);
        Assert.AreSame(wall, cable.SocketSurface, "The socket follows the room wall, not the machine body.");

        Vector3 before = cable.SocketPosition;
        Vector3 offset = new Vector3(1f, 0f, 0.5f); // Wall-local: right and up on screen.
        Deform(wallMesh, offset);
        cable.transform.Find("Socket").GetComponent<WarpSurfaceFollower>().Follow();

        // Inside the wall the socket moves by the full offset; near the pinned border, by part of it.
        Vector3 moved = cable.SocketPosition - before;
        Vector3 expected = wall.transform.TransformVector(offset);
        Assert.Less(Vector3.Angle(expected, moved), 1f, $"Socket moved by {moved}, the wall drawing by {expected}.");
        Assert.Greater(moved.magnitude, expected.magnitude * 0.2f, $"Socket moved by {moved}, the wall drawing by {expected}.");
        Assert.LessOrEqual(moved.magnitude, expected.magnitude + 0.001f);
        Transform socketArt = cable.transform.Find("Socket/SocketArt");
        Assert.IsNotNull(socketArt);
        Assert.AreEqual(cable.SocketPosition, socketArt.position, "The socket mesh moves with the socket.");
    }

    // ---------- 5 and 6. Robots and lab cubes start at actor depth, in front of the machines ----------

    [Test]
    public void Rooms_WaypointsAreAtActorDepth_InFrontOfEveryMachine() {
        var problems = new List<string>();
        foreach (GameObject room in LoadRooms()) {
            float frontMachine = float.NegativeInfinity;
            foreach (BaseMachine machine in room.GetComponentsInChildren<BaseMachine>(true)) {
                foreach (MeshRenderer art in machine.GetComponentsInChildren<MeshRenderer>(true)) {
                    frontMachine = Mathf.Max(frontMachine, RoomDepth(room, art.transform));
                }
            }

            foreach (RoomWaypoint waypoint in room.GetComponentsInChildren<RoomWaypoint>(true)) {
                float depth = RoomDepth(room, waypoint.transform);
                if (depth < SceneDepth.ActorOffsetFromWall - 0.001f || depth <= frontMachine) {
                    problems.Add($"{room.name}/{waypoint.name} depth {depth} (front machine art {frontMachine})");
                }
            }
        }

        Assert.IsEmpty(problems, "Robots spawn and walk at their waypoint depth:\n" + string.Join("\n", problems));
    }

    // ---------- 8. The collector hatch is wall decoration, drawn behind the machines ----------

    [Test]
    public void Rooms_CollectorHatchIsBehindEveryMachine() {
        var problems = new List<string>();
        foreach (GameObject room in LoadRooms()) {
            var hatchArt = new List<MeshRenderer>();
            foreach (SpawnRobotCollectorController hatch in room.GetComponentsInChildren<SpawnRobotCollectorController>(true)) {
                hatchArt.AddRange(hatch.GetComponentsInChildren<MeshRenderer>(true));
            }

            foreach (BaseMachine machine in room.GetComponentsInChildren<BaseMachine>(true)) {
                MeshRenderer body = machine.GetComponent<MeshRenderer>();
                if (body == null) {
                    continue;
                }

                float machineDepth = RoomDepth(room, body.transform);
                foreach (MeshRenderer art in hatchArt) {
                    float depth = RoomDepth(room, art.transform);
                    if (depth >= machineDepth) {
                        problems.Add($"{room.name}: {art.name} at {depth} is drawn over {machine.name} at {machineDepth}");
                    }
                }
            }
        }

        Assert.IsEmpty(problems, string.Join("\n", problems));
    }

    // ---------- Helpers ----------

    private static IEnumerable<GameObject> LoadRooms() {
        foreach (string guid in AssetDatabase.FindAssets("ROOM_ t:Prefab", new[] { "Assets/Resources/Prefabs/Map" })) {
            var room = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
            if (room != null && room.name.StartsWith("ROOM_")) {
                yield return room;
            }
        }
    }

    /// <summary>Room-local Y: distance toward the camera from the room wall.</summary>
    private static float RoomDepth(GameObject room, Transform target) {
        return room.transform.InverseTransformPoint(target.position).y;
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

    private static void SetField(object target, string name, object value) {
        FieldInfo field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(field, name);
        field.SetValue(target, value);
    }
}
