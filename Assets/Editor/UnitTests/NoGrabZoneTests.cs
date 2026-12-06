using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Worker machine of the work room: the conveyor and its cubes pass behind the machine, and a reusable
/// <see cref="NoGrabZone"/> keeps the cubes out of the player's hands on the machine (worker and lever stay easy to grab).
/// </summary>
public class NoGrabZoneTests {
    private const string WorkRoomPath = "Assets/Resources/Prefabs/Map/ROOM_Work.prefab";
    private const string ZonePrefabPath = "Assets/Resources/Prefabs/Map/Basic/NoGrabZone.prefab";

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

    [Test]
    public void Zone_BlocksCubesInside_NotOutside() {
        NoGrabZone zone = CreateZone(new Vector3(2f, 1f, 0f), new Vector2(4f, 2f));
        CubePickup inside = CreateCube(new Vector3(3.5f, 1.5f, -0.35f));
        CubePickup outside = CreateCube(new Vector3(4.5f, 1f, -0.35f));

        Assert.IsTrue(NoGrabZone.IsGrabBlocked(inside), "A cube inside the zone cannot be grabbed.");
        Assert.IsFalse(NoGrabZone.IsGrabBlocked(outside), "A cube outside the zone can be grabbed.");

        Disable(zone);
        Assert.IsFalse(NoGrabZone.IsGrabBlocked(inside), "A disabled zone blocks nothing.");
    }

    [Test]
    public void Zone_OnlyBlocksTheChosenKinds() {
        NoGrabZone zone = CreateZone(Vector3.zero, new Vector2(4f, 4f));
        CubePickup cube = CreateCube(Vector3.zero);
        var junkObject = new GameObject("Junk");
        created.Add(junkObject);
        junkObject.AddComponent<Rigidbody2D>();
        JunkPickup junk = junkObject.AddComponent<JunkPickup>();

        Assert.AreEqual(NoGrabTargets.Cubes, zone.BlockedTargets, "Default: white and colored cubes only.");
        Assert.IsTrue(NoGrabZone.IsGrabBlocked(cube));
        Assert.IsFalse(NoGrabZone.IsGrabBlocked(junk), "Junk is not blocked by default.");

        zone.BlockedTargets = NoGrabTargets.Junk;
        Assert.IsFalse(NoGrabZone.IsGrabBlocked(cube));
        Assert.IsTrue(NoGrabZone.IsGrabBlocked(junk), "The zone is reusable for other kinds of objects.");
    }

    [Test]
    public void Classify_LeavesMachineSwitchesGrabbable() {
        Assert.AreEqual(NoGrabTargets.None, NoGrabZone.Classify(null));
        var leverObject = new GameObject("Lever");
        created.Add(leverObject);
        leverObject.AddComponent<BoxCollider2D>();
        MachinePowerLever lever = leverObject.AddComponent<MachinePowerLever>();
        Assert.AreEqual(NoGrabTargets.None, NoGrabZone.Classify(lever), "No zone ever blocks the power lever.");
    }

    [Test]
    public void ZonePrefab_IsReusable_AndBlocksCubesByDefault() {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ZonePrefabPath);
        Assert.IsNotNull(prefab, ZonePrefabPath);
        NoGrabZone zone = prefab.GetComponent<NoGrabZone>();
        Assert.IsNotNull(zone);
        Assert.AreEqual(NoGrabTargets.Cubes, zone.BlockedTargets);
        Assert.IsNull(prefab.GetComponentInChildren<Collider2D>(true), "No collider: no physics side effect.");
    }

    [Test]
    public void WorkRoom_WorkerMachineHasANoGrabZone_CoveringItsBeltAndWorker() {
        GameObject room = InstantiateWorkRoom();
        FactoryMachine desk = FindDesk(room);
        NoGrabZone zone = desk.GetComponentInChildren<NoGrabZone>(true);
        Assert.IsNotNull(zone, "The Worker machine carries a NoGrabZone.");
        Assert.IsTrue(PrefabUtility.IsAnyPrefabInstanceRoot(zone.gameObject)
            && PrefabUtility.GetCorrespondingObjectFromOriginalSource(zone.gameObject)
                == AssetDatabase.LoadAssetAtPath<GameObject>(ZonePrefabPath),
            "The zone is an instance of the reusable NoGrabZone prefab.");

        Rect rect = zone.WorldRect;
        WorkerSlot slot = desk.GetComponentInChildren<WorkerSlot>(true);
        MachinePowerLever lever = desk.GetComponentInChildren<MachinePowerLever>(true);
        Assert.IsTrue(zone.Contains(slot.transform.position), $"The worker spot is in the zone {rect}.");
        Assert.IsTrue(zone.Contains(lever.transform.position), $"The lever is in the zone {rect} (and stays grabbable).");
        Assert.Greater(rect.width, 8f, "The zone covers roughly the whole machine.");
        Assert.Greater(rect.height, 3f, "The zone covers roughly the whole machine.");
    }

    [Test]
    public void WorkRoom_ConveyorCubesPassBehindTheWorkerMachine_AndInFrontOfTheBelt() {
        GameObject room = InstantiateWorkRoom();
        CubeConveyorController conveyor = room.GetComponentInChildren<CubeConveyorController>(true);
        Transform belt = room.transform.Find("ConveyorWork");
        FactoryMachine desk = FindDesk(room);
        Assert.IsNotNull(conveyor);
        Assert.IsNotNull(belt);

        conveyor.BeginConveyor();
        CubePickup cube = conveyor.CurrentCube;
        Assert.IsNotNull(cube, "The work room conveyor spawns a cube.");
        created.Add(cube.gameObject);

        float cubeZ = cube.transform.position.z;
        Assert.AreEqual(SceneDepth.InFrontOf(room.transform.position.z, SceneDepth.ConveyorCubeOffset), cubeZ, 0.0001f);
        Assert.Less(cubeZ, belt.position.z, "The cube is drawn in front of the belt.");
        Assert.Greater(cubeZ, desk.transform.position.z, "The cube passes behind the Worker machine.");

        conveyor.DetachCube();
        Assert.AreEqual(SceneDepth.InFrontOf(room.transform.position.z, SceneDepth.ActorOffsetFromWall),
            cube.transform.position.z, 0.0001f, "A cube leaving the belt loose goes back to actor depth.");
    }

    private GameObject InstantiateWorkRoom() {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(WorkRoomPath);
        Assert.IsNotNull(prefab, WorkRoomPath);
        var room = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        created.Add(room);
        return room;
    }

    private static FactoryMachine FindDesk(GameObject room) {
        foreach (FactoryMachine machine in room.GetComponentsInChildren<FactoryMachine>(true)) {
            if (machine.name == "WorkingDesk") {
                return machine;
            }
        }

        Assert.Fail("ROOM_Work has a WorkingDesk.");
        return null;
    }

    private NoGrabZone CreateZone(Vector3 position, Vector2 size) {
        var go = new GameObject("NoGrabZone");
        created.Add(go);
        go.transform.position = position;
        NoGrabZone zone = go.AddComponent<NoGrabZone>();
        zone.Size = size;
        Invoke(zone, "OnEnable"); // Edit Mode: OnEnable is not called by AddComponent.
        return zone;
    }

    private static void Disable(NoGrabZone zone) {
        Invoke(zone, "OnDisable");
    }

    private CubePickup CreateCube(Vector3 position) {
        var go = new GameObject("Cube");
        created.Add(go);
        go.transform.position = position;
        go.AddComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Kinematic;
        go.AddComponent<TargetJoint2D>();
        go.AddComponent<BoxCollider2D>();
        return go.AddComponent<CubePickup>();
    }

    private static void Invoke(object target, string method) {
        target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, null);
    }
}
