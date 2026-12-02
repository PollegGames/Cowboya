using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Guards the depth convention of Docs/Rendering_Depth_Convention.md: rooms and machines are opaque meshes
/// that write depth, so art placed on the same plane z-fights and sprites behind a mesh are hidden.
/// </summary>
public class RenderDepthConventionTests {
    private const string CubeCollectorPath = "Assets/Resources/Prefabs/Map/Basic/Machines/CubeCollecteur.prefab";
    private const string LaboratoryStatsRoomPath = "Assets/Resources/Prefabs/Map/ROOM_Laboratory_3.prefab";
    private const string DeadsRoomPath = "Assets/Resources/Prefabs/Map/ROOM_Deads.prefab";
    private const string GameCameraPath = "Assets/Resources/Prefabs/Setup/Default Main Camera.prefab";

    private readonly List<GameObject> createdObjects = new List<GameObject>();

    [TearDown]
    public void TearDown() {
        foreach (GameObject created in createdObjects) {
            if (created != null) {
                Object.DestroyImmediate(created);
            }
        }

        createdObjects.Clear();
    }

    [Test]
    public void RoomPrefabs_HaveNoOpaqueArtOnTheWallPlane() {
        var failures = new List<string>();
        foreach (string path in RoomDepthAudit.FindRoomPrefabPaths()) {
            GameObject room = PrefabUtility.LoadPrefabContents(path);
            try {
                foreach (RoomDepthAudit.Entry entry in RoomDepthAudit.Measure(room)) {
                    if (entry.IsCoplanarWithWall) {
                        failures.Add($"{room.name}/{entry.Path} (depth {entry.DepthMin:0.0000})");
                    }
                }
            }
            finally {
                PrefabUtility.UnloadPrefabContents(room);
            }
        }

        Assert.IsEmpty(failures, "Opaque art lying on the room wall plane z-fights with it:\n" + string.Join("\n", failures));
    }

    [Test]
    public void StatsScreens_BackgroundIsInFrontOfTheWallAndDigitsInFrontOfIt() {
        GameObject room = PrefabUtility.LoadPrefabContents(LaboratoryStatsRoomPath);
        try {
            float screensDepth = float.NaN;
            float nearestDigitDepth = float.PositiveInfinity;
            foreach (RoomDepthAudit.Entry entry in RoomDepthAudit.Measure(room)) {
                if (entry.Path.EndsWith("StatsScreens/AllScreensStats")) {
                    screensDepth = entry.DepthMin;
                }
                else if (entry.Path.Contains("StatsScreens/AllScreensStats/StatCounter_") && entry.Renderer is SpriteRenderer) {
                    float center = (entry.DepthMin + entry.DepthMax) * 0.5f;
                    nearestDigitDepth = Mathf.Min(nearestDigitDepth, center);
                }
            }

            Assert.IsFalse(float.IsNaN(screensDepth), "StatsScreens/AllScreensStats not found in ROOM_Laboratory_3.");
            Assert.Greater(screensDepth, 0.005f, "The stats screens must sit in front of the room wall.");
            Assert.Greater(nearestDigitDepth, screensDepth + 0.005f, "The digits must sit in front of the screens.");
        }
        finally {
            PrefabUtility.UnloadPrefabContents(room);
        }
    }

    [Test]
    public void CubeCollector_BackgroundIsBehindTheCollectorArt() {
        GameObject collector = PrefabUtility.LoadPrefabContents(CubeCollectorPath);
        try {
            Transform background = collector.transform.Find("CubeCollectorBackground");
            Assert.IsNotNull(background, "CubeCollectorBackground not found.");
            // The art is a plane facing local +Y (toward the camera): the background must be behind it.
            Assert.Less(background.localPosition.y, -0.001f,
                "CubeCollectorBackground must be behind the collector art, not on the same plane.");
        }
        finally {
            PrefabUtility.UnloadPrefabContents(collector);
        }
    }

    [Test]
    public void CubeCollector_InEveryRoom_IsOnALayerTheGameCameraRenders() {
        GameObject cameraPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(GameCameraPath);
        Assert.IsNotNull(cameraPrefab, $"{GameCameraPath} not found.");
        Camera gameCamera = cameraPrefab.GetComponentInChildren<Camera>(true);
        Assert.IsNotNull(gameCamera, "The game camera prefab has no Camera.");
        int cullingMask = gameCamera.cullingMask;

        var failures = new List<string>();
        int collectorsFound = 0;
        foreach (string path in RoomDepthAudit.FindRoomPrefabPaths()) {
            GameObject room = PrefabUtility.LoadPrefabContents(path);
            try {
                foreach (Transform candidate in room.GetComponentsInChildren<Transform>(true)) {
                    if (candidate.name != "CubeCollecteur") {
                        continue;
                    }

                    collectorsFound++;
                    foreach (Renderer renderer in candidate.GetComponentsInChildren<Renderer>(true)) {
                        int layer = renderer.gameObject.layer;
                        if ((cullingMask & (1 << layer)) == 0) {
                            failures.Add($"{room.name}/{renderer.name} on layer {layer} ({LayerMask.LayerToName(layer)})");
                        }
                    }
                }
            }
            finally {
                PrefabUtility.UnloadPrefabContents(room);
            }
        }

        Assert.Greater(collectorsFound, 0, "No CubeCollecteur found in the room prefabs.");
        Assert.IsEmpty(failures,
            "Cube collector art on a layer culled by the game camera is invisible in game:\n" + string.Join("\n", failures));
    }

    [Test]
    public void PositionCollectorAtSpawn_PutsTheCollectorInFrontOfTheWall() {
        GameObject machine = Create("Collector Machine");
        machine.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
        Transform spawn = new GameObject("SpawnPoint").transform;
        spawn.SetParent(machine.transform, false);
        spawn.position = new Vector3(2f, 1f, 0.02f);
        SpawnRobotCollectorController controller = machine.AddComponent<SpawnRobotCollectorController>();
        controller.enabled = false;
        controller.ConfigureMissionReferences(null, spawn, spawn, spawn, spawn, null);

        GameObject collector = Create("CollectorRobot_Fly(Clone)");
        GameObject body = new GameObject("bone_Body");
        body.transform.SetParent(collector.transform, false);
        body.transform.localPosition = new Vector3(0.3f, 8.4f, 0f);
        body.AddComponent<Rigidbody2D>();

        MethodInfo method = typeof(SpawnRobotCollectorController).GetMethod(
            "PositionCollectorAtSpawn", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(method);
        method.Invoke(controller, new object[] { collector });

        float expected = spawn.position.z - SceneDepth.ActorOffsetFromWall;
        Assert.AreEqual(expected, collector.transform.position.z, 1e-4f);
        Assert.AreEqual(expected, body.transform.position.z, 1e-4f);
        Assert.That(Vector2.Distance(body.transform.position, spawn.position), Is.LessThan(1e-3f));
    }

    [Test]
    public void DeadsRoomCollector_SpawnsInFrontOfTheRoomWall() {
        GameObject room = PrefabUtility.LoadPrefabContents(DeadsRoomPath);
        try {
            // Rooms are placed rotated -90 degrees around X in the levels: local +Y becomes world -Z.
            room.transform.SetPositionAndRotation(Vector3.zero, Quaternion.Euler(-90f, 0f, 0f));
            SpawnRobotCollectorController controller = room.GetComponentInChildren<SpawnRobotCollectorController>(true);
            Assert.IsNotNull(controller, "ROOM_Deads must contain a SpawnRobotCollector.");

            float wallZ = room.transform.position.z;
            Assert.Less(controller.GetCollectorDepth(), wallZ - 0.3f,
                "The collector must be spawned well in front of the room wall, or the room hides it.");
        }
        finally {
            PrefabUtility.UnloadPrefabContents(room);
        }
    }

    private GameObject Create(string name) {
        GameObject created = new GameObject(name);
        createdObjects.Add(created);
        return created;
    }
}
