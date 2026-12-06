using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Depth and sorting fixes of Docs/A_Corriger.md, lot A (playtest of 2026-12-05): furnace pipe on the ceiling (21),
/// junks against the wall (22), cable and socket behind the machines (24, see MachinePowerCableTests), player in
/// front of every sprite (25), bigger gears (32), Worker machine OFF hiding the collector hatch (35).
/// Layer order: Docs/Rendering_Depth_Convention.md.
/// </summary>
public class DepthLayerOrderTests {
    private const string PlayerPrefabPath = "Assets/Resources/Prefabs/Robots/Player/Cowboy_Player.prefab";
    private const string BatteryMachinePrefabPath = "Assets/Resources/Prefabs/Map/Basic/Machines/BatteryMachine.prefab";
    private const string GearPrefabPath = "Assets/Resources/Prefabs/IntereableObjects/Gear.prefab";
    private const string RoomFolder = "Assets/Resources/Prefabs/Map/";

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

    // ---------- Layer table ----------

    [Test]
    public void DepthOffsets_GoFromTheWallToTheActors() {
        Assert.Less(0f, SceneDepth.BackPropOffset);
        Assert.Less(SceneDepth.BackPropOffset, SceneDepth.WallDecorOffset, "Junks behind the collector hatch.");
        Assert.Less(0.005f, SceneDepth.SocketOffset, "Socket in front of the hatch (up to 0.005).");
        Assert.Less(SceneDepth.SocketOffset, SceneDepth.CableOffset, "Cable in front of its socket.");
        Assert.Less(SceneDepth.CableOffset, 0.01f, "Cable behind every machine (0.01 and more).");
    }

    [Test]
    public void SortingBands_PlayerAboveWorld_HeldAbovePlayer_WallsOnTop() {
        Assert.Less(SceneSorting.WorldMaxOrder, SceneSorting.PlayerOrderOffset);
        Assert.Less(SceneSorting.PlayerOrderOffset + 15, SceneSorting.HeldByPlayerOrder, "Held object over the hands.");
        Assert.Less(SceneSorting.HeldByPlayerOrder, SceneSorting.RoomWallOrder);
    }

    // ---------- 25. Player in front of every sprite ----------

    [Test]
    public void PlayerBand_MovesThePlayerOverTheBatteryShowcase_ButUnderTheRoomWalls() {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        Assert.IsNotNull(prefab);
        var player = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        created.Add(player);

        int moved = SceneSorting.ApplyPlayerBand(player);
        Assert.Greater(moved, 10, "The puppet sprites move into the player band.");
        Assert.AreEqual(0, SceneSorting.ApplyPlayerBand(player), "A second call changes nothing.");

        int lowest = int.MaxValue;
        foreach (Renderer renderer in player.GetComponentsInChildren<Renderer>(true)) {
            if (renderer.sortingOrder >= SceneSorting.RoomWallOrder) {
                continue; // Minimap copies.
            }

            Assert.GreaterOrEqual(renderer.sortingOrder, SceneSorting.PlayerOrderOffset, renderer.name);
            Assert.Less(renderer.sortingOrder, SceneSorting.HeldByPlayerOrder, renderer.name);
            lowest = Mathf.Min(lowest, renderer.sortingOrder);
        }

        var vendor = AssetDatabase.LoadAssetAtPath<GameObject>(BatteryMachinePrefabPath);
        Assert.IsNotNull(vendor);
        foreach (SpriteRenderer sprite in vendor.GetComponentsInChildren<SpriteRenderer>(true)) {
            Assert.Less(sprite.sortingOrder, lowest, $"{sprite.name} of the battery machine is drawn under the player.");
        }

        Assert.IsTrue(SceneSorting.IsInPlayerBand(player.transform));
    }

    [Test]
    public void RoomWalls_AreTheOnlySpritesAboveThePlayerBand() {
        foreach (string room in new[] { "ROOM_resting.prefab", "ROOM_Work.prefab", "ROOM_Start.prefab" }) {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(RoomFolder + room);
            Assert.IsNotNull(prefab, room);
            foreach (SpriteRenderer sprite in prefab.GetComponentsInChildren<SpriteRenderer>(true)) {
                bool isRoomWall = sprite.transform.parent != null && sprite.transform.parent.name == "Floors";
                if (sprite.sortingOrder >= SceneSorting.PlayerOrderOffset) {
                    Assert.IsTrue(isRoomWall, $"{room}: {sprite.name} (order {sprite.sortingOrder}) would cover the player.");
                }
            }
        }
    }

    // ---------- 26. Restored allies at the actor depth ----------

    [Test]
    public void ActorDepthNearAPoint_IsTheClosestRoomsActorDepth() {
        var near = new GameObject("ROOM_Near");
        created.Add(near);
        near.transform.position = new Vector3(10f, 0f, 3f);
        near.AddComponent<RoomManager>();
        var far = new GameObject("ROOM_Far");
        created.Add(far);
        far.transform.position = new Vector3(100f, 0f, 7f);
        far.AddComponent<RoomManager>();

        Assert.IsTrue(SceneDepth.TryGetActorZNear(new Vector3(12f, 1f, 0f), out float actorZ));
        Assert.AreEqual(3f - SceneDepth.ActorOffsetFromWall, actorZ, 0.0001f, "Restored allies stand where robots walk.");
    }

    [TestCase("ROOM_Start.prefab")]
    [TestCase("ROOM_CubeCollector.prefab")]
    [TestCase("ROOM_End.prefab")]
    public void CubeCollector_IsInFrontOfTheRobots_ButBehindThePlayer(string roomName) {
        Assert.Greater(SceneDepth.CollectorTrayOffset, SceneDepth.ActorOffsetFromWall, "Tray over the robots.");
        Assert.Less(SceneDepth.CollectorTrayOffset, 1f, "Tray under the player (puppet 1 unit in front of the wall).");

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(RoomFolder + roomName);
        Assert.IsNotNull(prefab, roomName);
        var room = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        created.Add(room);
        CollectorTrayDepth tray = room.GetComponentInChildren<CollectorTrayDepth>(true);
        Assert.IsNotNull(tray, $"{roomName}: the cube collector carries a CollectorTrayDepth.");
        Assert.IsTrue(tray.Apply(), roomName);

        float depth = room.transform.InverseTransformPoint(tray.Art.position).y;
        Assert.AreEqual(SceneDepth.CollectorTrayOffset, depth, 0.0001f, $"{roomName}: collector drawing depth.");
    }

    // ---------- 22. Junks against the wall ----------

    [Test]
    public void Junk_LiesAgainstTheWall_GoesToTheHand_AndBackWhenReleased() {
        var room = new GameObject("ROOM_Test");
        created.Add(room);
        room.transform.SetPositionAndRotation(new Vector3(0f, 0f, 5f), Quaternion.Euler(-90f, 0f, 0f));
        room.AddComponent<RoomManager>();

        JunkPickup junk = CreateJunk(room.transform, new Vector3(1f, 2f, 2f));
        Invoke(junk, "Start");
        float expected = SceneDepth.InFrontOf(5f, SceneDepth.BackPropOffset);
        Assert.AreEqual(expected, junk.transform.position.z, 0.00001f, "Very far back, right in front of the wall.");

        var hand = new GameObject("Hand").transform;
        created.Add(hand.gameObject);
        hand.position = new Vector3(1f, 2f, 3f);
        junk.OnGrab(hand);
        junk.transform.position = new Vector3(1f, 2f, 3f); // The grab controller moves it to the hand depth.
        junk.OnRelease(Vector2.zero);

        Assert.AreEqual(expected, junk.transform.position.z, 0.00001f, "Back against the wall once released.");
    }

    [TestCase("ROOM_Junks.prefab")]
    [TestCase("ROOM_Furnace.prefab")]
    public void RoomJunks_AreBehindTheCollectorHatch(string roomName) {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(RoomFolder + roomName);
        Assert.IsNotNull(prefab, roomName);
        var room = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        created.Add(room);

        JunkPickup[] junks = room.GetComponentsInChildren<JunkPickup>(true);
        Assert.IsNotEmpty(junks, roomName);
        foreach (JunkPickup junk in junks) {
            Invoke(junk, "Awake");
            Invoke(junk, "Start");
            float depth = room.transform.InverseTransformPoint(junk.transform.position).y;
            Assert.Greater(depth, 0f, $"{junk.name} in front of the wall.");
            Assert.Less(depth, SceneDepth.WallDecorOffset, $"{junk.name} behind the collector hatch.");
        }
    }

    // ---------- 21. Furnace pipe on the ceiling ----------

    [Test]
    public void CeilingPipe_TopFollowsTheCeiling_MachineStays_PipeBends() {
        MeshFilter wall = CreateWarpedGrid("ROOM_Furnace", out Mesh wallMesh);
        var material = new Material(Shader.Find("Sprites/Default"));
        created.Add(material);

        GameObject furnace = CreateCanvasPlane("Furnace", wall.transform, material);
        furnace.transform.localPosition = new Vector3(0f, 0.4f, 0f); // Foreground machine.
        GameObject top = CreateCanvasPlane("FurnaceTop", furnace.transform, material);
        WarpMeshXYSkew topWarp = top.AddComponent<WarpMeshXYSkew>();
        WarpCeilingPipe pipe = furnace.AddComponent<WarpCeilingPipe>();
        Invoke(pipe, "Awake");
        Assert.IsFalse(topWarp.enabled, "The pipe top no longer warps on its own.");

        Assert.IsTrue(pipe.TryBuild());
        Assert.AreEqual(wall, pipe.CeilingSurface, "Follows the room wall, not the machine's own (disabled) warp.");
        Mesh bent = furnace.GetComponent<MeshFilter>().sharedMesh;
        Vector3[] rest = bent.vertices;
        Vector3 topRest = top.transform.position;
        pipe.Follow();
        Assert.Less(Vector3.Distance(topRest, top.transform.position), 0.0001f, "Undeformed wall: nothing moves.");

        var offset = new Vector3(1.5f, 0f, 0.3f);
        Deform(wallMesh, offset);
        pipe.Follow();

        Vector3 expected = topRest + wall.transform.TransformVector(offset);
        Assert.Less(Vector3.Distance(expected, top.transform.position), 0.001f,
            $"The pipe top moves with the ceiling: expected {expected}, got {top.transform.position}.");
        Assert.AreEqual(topRest.z, top.transform.position.z, 0.0001f, "The depth never changes.");

        Vector3[] now = bent.vertices;
        float bottomZ = PixelToLocalZ(780f);
        float topZ = PixelToLocalZ(705f);
        bool anyBent = false;
        for (int i = 0; i < rest.Length; i++) {
            Vector3 move = now[i] - rest[i];
            if (rest[i].z <= bottomZ + 0.0001f) {
                Assert.Less(move.magnitude, 0.0001f, $"Machine under the pipe stays still (vertex {i}).");
            } else if (rest[i].z >= topZ - 0.0001f) {
                Assert.Less(Vector3.Distance(move, offset), 0.001f, $"Pipe end moves with the ceiling (vertex {i}).");
            } else {
                anyBent |= move.magnitude > 0.0001f && move.magnitude < offset.magnitude;
            }
        }

        Assert.IsTrue(anyBent, "Rows across the pipe blend between the machine and the ceiling.");
    }

    [Test]
    public void FurnacePrefab_BendsItsPipeTowardTheRoomCeiling() {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(RoomFolder + "ROOM_Furnace.prefab");
        var room = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        created.Add(room);
        BatteryMachinePrefabBaker.RebuildProBuilderMesh(room);
        WarpCeilingPipe pipe = room.GetComponentInChildren<WarpCeilingPipe>(true);
        Assert.IsNotNull(pipe, "The Furnace carries a WarpCeilingPipe.");
        Assert.IsNotNull(pipe.transform.Find("FurnaceTop"), "Pipe top child.");
        Assert.AreEqual(room.GetComponent<MeshFilter>(), WarpCeilingPipe.FindRoomWall(pipe.transform), "Room wall found.");
    }

    [Test]
    public void BendWeight_IsZeroUnderThePipe_OneAtItsTop() {
        Assert.AreEqual(0f, WarpCeilingPipe.BendWeight(-1f, 0f, 1f), 0.0001f);
        Assert.AreEqual(1f, WarpCeilingPipe.BendWeight(2f, 0f, 1f), 0.0001f);
        Assert.AreEqual(0.5f, WarpCeilingPipe.BendWeight(0.5f, 0f, 1f), 0.0001f);
        Assert.AreEqual(1f, WarpCeilingPipe.BendWeight(-2f, 0f, -1f), 0.0001f, "Works with a downward height axis.");
    }

    // ---------- 32. Bigger gears ----------

    [Test]
    public void Gear_IsBiggerThanBefore() {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(GearPrefabPath);
        Assert.IsNotNull(prefab);
        SpriteRenderer art = prefab.GetComponentInChildren<SpriteRenderer>(true);
        Assert.IsNotNull(art.sprite);
        float width = art.sprite.bounds.size.x * art.transform.localScale.x;
        Assert.AreEqual(0.8f, width, 0.02f, "Gear drawn 0.8 wide (was 0.45).");
        Assert.AreEqual(0.32f, prefab.GetComponent<CircleCollider2D>().radius, 0.001f, "Collider grown with it.");
    }

    // ---------- 35. Worker machine OFF still hides the collector hatch ----------

    [Test]
    public void FactoryMachines_OffMaterialHidesWhatTheOnMaterialHides() {
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Resources/Prefabs/Map/Basic/Machines" })) {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
            FactoryMachine machine = prefab != null ? prefab.GetComponent<FactoryMachine>() : null;
            if (machine == null) {
                continue;
            }

            var serialized = new SerializedObject(machine);
            var on = serialized.FindProperty("materialOn").objectReferenceValue as Material;
            var off = serialized.FindProperty("materialOff").objectReferenceValue as Material;
            if (on == null || off == null) {
                continue;
            }

            Assert.AreEqual(on.shader, off.shader, prefab.name);
            Assert.AreEqual(on.renderQueue, off.renderQueue, $"{prefab.name}: OFF drawn in the same (opaque) queue.");
            foreach (string property in new[] { "_AlphaClip", "_Cutoff", "_ZWrite", "_Surface" }) {
                if (on.HasProperty(property)) {
                    Assert.AreEqual(on.GetFloat(property), off.GetFloat(property), 0.0001f, $"{prefab.name}: {property}");
                }
            }
        }
    }

    // ---------- Helpers ----------

    private JunkPickup CreateJunk(Transform parent, Vector3 localPosition) {
        var go = new GameObject("Junk_Test");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPosition;
        go.AddComponent<SpriteRenderer>();
        go.AddComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Kinematic;
        go.AddComponent<TargetJoint2D>();
        go.AddComponent<BoxCollider2D>();
        JunkPickup junk = go.AddComponent<JunkPickup>();
        Invoke(junk, "Awake");
        return junk;
    }

    /// <summary>Local height (X/Z plane of 20 x 4) of a canvas pixel height, as in <see cref="CreateCanvasPlane"/>.</summary>
    private static float PixelToLocalZ(float pixelY) {
        return -2f + 4f * (1f - pixelY / WarpCeilingPipe.CanvasHeightPixels);
    }

    /// <summary>A 20 x 4 plane in the local X/Z plane (as the room canvases) whose UVs cover the whole canvas.</summary>
    private GameObject CreateCanvasPlane(string name, Transform parent, Material material) {
        var mesh = new Mesh { name = name };
        mesh.vertices = new[] {
            new Vector3(-10f, 0f, -2f), new Vector3(10f, 0f, -2f), new Vector3(-10f, 0f, 2f), new Vector3(10f, 0f, 2f),
        };
        mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
        mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
        mesh.triangles = new[] { 0, 2, 1, 1, 2, 3 };
        mesh.RecalculateBounds();
        created.Add(mesh);

        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = material;
        return go;
    }

    /// <summary>A 21 x 5 warped grid (X from -10 to 10, Z from -2 to 2), turned as the rooms are.</summary>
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
        go.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<WarpMeshXYSkew>();
        return go.GetComponent<MeshFilter>();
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

    private static void Invoke(object target, string method) {
        MethodInfo info = target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        Assert.IsNotNull(info, method);
        info.Invoke(target, null);
    }
}
