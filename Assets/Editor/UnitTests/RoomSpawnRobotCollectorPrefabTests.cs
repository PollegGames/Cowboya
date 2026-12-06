using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public class RoomSpawnRobotCollectorPrefabTests {
    private const string MapPrefabFolder = "Assets/Resources/Prefabs/Map/";
    private static readonly Vector3 ExpectedLocalPosition = new Vector3(-4.13f, -0.019f, 0.64f);
    // ROOM_Work places its collector on the right side of the room (layout change of 2026-11-07).
    private static readonly Vector3 WorkRoomLocalPosition = new Vector3(5.25f, -0.019f, 0.64f);

    private static Vector3 GetExpectedLocalPosition(string roomName) {
        return roomName == "ROOM_Work" ? WorkRoomLocalPosition : ExpectedLocalPosition;
    }

    [Test]
    public void ReceptionRoomHasOneRegisteredWorkWaypoint() {
        string yaml = File.ReadAllText(MapPrefabFolder + "ROOM_Reception.prefab");
        StringAssert.Contains("usageType: 4", yaml);
        StringAssert.Contains("poiType: 1", yaml);
        StringAssert.Contains("  - {fileID: 8810024028455475932}", yaml);
    }

    [Test]
    public void SpawningRoomHasWorkerSpawnerWaypoint() {
        GameObject room = LoadRoomPrefab("ROOM_Spawning");
        RoomWaypoint[] waypoints = room.GetComponentsInChildren<RoomWaypoint>(true);

        Assert.IsTrue(waypoints.Any(waypoint => waypoint.type == WaypointType.Spawner),
            "ROOM_Spawning must expose a Spawner waypoint for its worker-spawner robot.");
    }

    [Test]
    public void SecurityReceptionPrefabAndSpawnerReferenceAreConfigured() {
        const string receptionPath =
            "Assets/Resources/Prefabs/Robots/SecurityReception/SecurityReception.prefab";
        string receptionYaml = File.ReadAllText(receptionPath);
        StringAssert.Contains("m_Name: SecurityReception", receptionYaml);
        StringAssert.Contains("guid: 78fc318645d30794c81b0a3637c2d180", receptionYaml);
        StringAssert.Contains("guid: b174dc543db813e4ebf8a4dd68405936", receptionYaml);

        string managerYaml = File.ReadAllText("Assets/Resources/Prefabs/Map/EnemyManager.prefab");
        StringAssert.Contains(
            "securityReceptionPrefab: {fileID: 7904953425273788862, guid: 6f7d4857918b4df19d58f2374a35e21c, type: 3}",
            managerYaml);
    }

    [TestCase("ROOM_Furnace")]
    [TestCase("ROOM_Junks")]
    [TestCase("ROOM_Work")]
    [TestCase("ROOM_security")]
    [TestCase("ROOM_Spawning")]
    [TestCase("ROOM_lift")]
    [TestCase("ROOM_Deads")]
    // Boss room: point 28 of Docs/A_Corriger.md (2026-12-05) asks for a collector there too.
    [TestCase("ROOM_End")]
    public void IncludedRoomHasOneConfiguredSpawnRobotCollector(string roomName) {
        GameObject room = LoadRoomPrefab(roomName);
        RoomManager roomManager = room.GetComponent<RoomManager>();
        SpawnRobotCollectorController[] collectors =
            room.GetComponentsInChildren<SpawnRobotCollectorController>(true);

        Assert.IsNotNull(roomManager, $"{roomName} must have a RoomManager on its root.");
        Assert.AreEqual(1, collectors.Length,
            $"{roomName} must contain exactly one SpawnRobotCollectorController.");

        SpawnRobotCollectorController collector = collectors[0];
        Assert.AreSame(room.transform, collector.transform.parent,
            $"The collector in {roomName} must be parented directly to the room root.");
        Assert.AreEqual(GetExpectedLocalPosition(roomName), collector.transform.localPosition,
            $"The collector in {roomName} has an unexpected local position.");
        Assert.AreEqual(Quaternion.identity, collector.transform.localRotation,
            $"The collector in {roomName} must use identity local rotation.");
        Assert.AreEqual(Vector3.one, collector.transform.localScale,
            $"The collector in {roomName} must use unit local scale.");

        WarpMeshXYSkew[] warpMeshes = collector.GetComponentsInChildren<WarpMeshXYSkew>(true);
        WarpSurfaceFollower[] followers = collector.GetComponentsInChildren<WarpSurfaceFollower>(true);

        Assert.Greater(warpMeshes.Length, 0,
            $"The collector in {roomName} must contain WarpMeshXYSkew components.");
        Assert.Greater(followers.Length, 0,
            $"The collector in {roomName} must glue its spawn point to its warped art (WarpSurfaceFollower).");

        foreach (WarpMeshXYSkew warpMesh in warpMeshes) {
            Assert.AreSame(roomManager, warpMesh.roomManager,
                $"{warpMesh.name} in {roomName} must reference the owning RoomManager.");
        }

        foreach (WarpSurfaceFollower follower in followers) {
            Assert.IsNotNull(follower.Surface, $"{follower.name} in {roomName} must be bound to a surface.");
            Assert.IsTrue(follower.Surface.transform.IsChildOf(collector.transform),
                $"{follower.name} in {roomName} must follow the collector's own warped art.");
            Assert.That(Vector3.Distance(follower.RestPosition, follower.transform.position), Is.LessThan(1e-3f),
                $"{follower.name} in {roomName} must sit on its bound surface point.");
        }
    }

    [TestCase("ROOM_Start")]
    public void ExcludedRoomHasNoSpawnRobotCollector(string roomName) {
        GameObject room = LoadRoomPrefab(roomName);
        SpawnRobotCollectorController[] collectors =
            room.GetComponentsInChildren<SpawnRobotCollectorController>(true);

        Assert.AreEqual(0, collectors.Length,
            $"{roomName} must not contain a SpawnRobotCollectorController.");
    }

    private static GameObject LoadRoomPrefab(string roomName) {
        string path = $"{MapPrefabFolder}{roomName}.prefab";
        GameObject room = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        Assert.IsNotNull(room, $"Could not load room prefab at {path}.");
        return room;
    }
}
