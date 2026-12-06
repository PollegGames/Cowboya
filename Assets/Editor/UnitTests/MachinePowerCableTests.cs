using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Power cable of the Rest, Security and Spawn machines: pulling the plug out of the wall socket switches
/// the machine OFF at once; it only comes back ON once the plug is back on the socket and released.
/// </summary>
public class MachinePowerCableTests {
    private const string MachinesFolder = "Assets/Resources/Prefabs/Map/Basic/Machines/";
    private const string CableMaterialPath = "Assets/Materials and Shaders/Materials/PowerCable.mat";
    private const string SocketMaterialPath = "Assets/Materials and Shaders/Materials/PowerSocket.mat";
    /// <summary>Test canvas: 100 pixels per world unit.</summary>
    private const float PixelsPerUnit = 100f;

    private readonly List<Object> created = new List<Object>();

    [TearDown]
    public void TearDown() {
        for (int i = created.Count - 1; i >= 0; i--) {
            if (created[i] != null)
                Object.DestroyImmediate(created[i]);
        }

        created.Clear();
    }

    [Test]
    public void Build_PutsTheSocketAndTheCableOnTheDrawing() {
        MachinePowerCable cable = CreateCable(out SecurityMachine machine);

        Assert.IsTrue(cable.IsBuilt);
        Assert.IsTrue(cable.IsPluggedIn);
        Assert.IsTrue(machine.IsOn);
        AssertNear(CanvasPoint(MachinePowerCable.SocketCenterPixel), cable.SocketPosition, "socket");
        AssertNear(CanvasPoint(MachinePowerCable.CenterLinePixels[0]), cable.AnchorPosition, "anchor");
        AssertNear(cable.SocketPosition, cable.PlugPosition, "plug in the socket");

        MachinePowerPlug plug = cable.Plug;
        Assert.IsNotNull(plug);
        Collider2D grabArea = plug.GetComponent<Collider2D>();
        Assert.IsNotNull(grabArea);
        Assert.IsTrue(grabArea.isTrigger);
        Assert.AreEqual(LayerMask.NameToLayer("CubeUpgrade"), plug.gameObject.layer, "On the player's grab layer.");
        Assert.AreSame(plug, grabArea.GetComponentInParent<IGrabbable>());
        Assert.AreEqual(0, plug.GetComponentsInChildren<Renderer>().Length,
            "No renderer under the grabbed object: the grab does not move it in depth.");
    }

    [Test]
    public void Build_RibbonAtRest_ReproducesTheDrawnCable() {
        MachinePowerCable cable = CreateCable(out _);
        Mesh ribbon = cable.transform.Find("CableArt").GetComponent<MeshFilter>().sharedMesh;
        Vector3[] vertices = ribbon.vertices;
        Vector2[] uvs = ribbon.uv;

        Assert.AreEqual(MachinePowerCable.CenterLinePixels.Length * 2, vertices.Length);
        for (int i = 0; i < vertices.Length; i++) {
            Vector3 world = cable.transform.Find("CableArt").TransformPoint(vertices[i]);
            Vector2 pixel = new Vector2(uvs[i].x * MachinePowerCable.CanvasPixels.x,
                (1f - uvs[i].y) * MachinePowerCable.CanvasPixels.y);
            Vector3 expected = CanvasPoint(pixel);
            Assert.AreEqual(expected.x, world.x, 0.001f, "vertex " + i);
            Assert.AreEqual(expected.y, world.y, 0.001f, "vertex " + i);
        }
    }

    [Test]
    public void PullingThePlugOut_TurnsTheMachineOffAtOnce() {
        MachinePowerCable cable = CreateCable(out SecurityMachine machine);
        MachinePowerPlug plug = cable.Plug;

        Grab(plug, cable.SocketPosition);
        Assert.IsTrue(machine.IsOn, "Taking the plug does not unplug it yet.");

        plug.OnAttract(cable.SocketPosition + new Vector3(0.6f, -0.3f, 0f));

        Assert.IsFalse(cable.IsPluggedIn);
        Assert.IsFalse(machine.IsOn);
        AssertNear(cable.SocketPosition + new Vector3(0.6f, -0.3f, 0f), cable.PlugPosition, "plug follows the hand");
    }

    [Test]
    public void SmallHandMove_KeepsThePlugIn() {
        MachinePowerCable cable = CreateCable(out SecurityMachine machine);
        MachinePowerPlug plug = cable.Plug;

        Grab(plug, cable.SocketPosition);
        plug.OnAttract(cable.SocketPosition + new Vector3(0.05f, 0f, 0f));

        Assert.IsTrue(cable.IsPluggedIn);
        Assert.IsTrue(machine.IsOn);
        AssertNear(cable.SocketPosition, cable.PlugPosition, "plug stays in the socket");
    }

    [Test]
    public void PlugGrabbedFromAfar_StaysInWhileThePlayerHolds_ThenSlidesIntoTheHandOnceOut() {
        // A_Corriger #29: the plug was held at the distance it was grabbed from (up to the grab radius).
        MachinePowerCable cable = CreateCable(out SecurityMachine machine);
        MachinePowerPlug plug = cable.Plug;
        Vector3 socket = cable.SocketPosition;

        Grab(plug, socket + new Vector3(0.5f, 0f, 0f));
        cable.MovePlug(socket + new Vector3(0.52f, 0f, 0f), 1f);
        Assert.IsTrue(cable.IsPluggedIn, "Plugged in, the grab offset is kept: no unplug without a real pull.");
        Assert.IsTrue(machine.IsOn);

        Vector3 hand = socket + new Vector3(0.8f, 0f, 0f);
        cable.MovePlug(hand, 0f);
        Assert.IsFalse(cable.IsPluggedIn, "Pulling unplugs it.");

        cable.MovePlug(hand, 1f);
        AssertNear(hand, cable.PlugPosition, "the free plug is in the hand");
    }

    [Test]
    public void PlugBackOnTheSocket_WhileHeld_StaysOff() {
        MachinePowerCable cable = CreateCable(out SecurityMachine machine);
        MachinePowerPlug plug = cable.Plug;
        Unplug(cable);

        plug.OnAttract(cable.SocketPosition);

        Assert.IsFalse(machine.IsOn, "Held on the socket: still OFF.");
        Assert.IsFalse(cable.IsPluggedIn);
    }

    [Test]
    public void ReleasedOnTheSocket_PlugsBackIn_AndTurnsTheMachineOn() {
        MachinePowerCable cable = CreateCable(out SecurityMachine machine);
        MachinePowerPlug plug = cable.Plug;
        Unplug(cable);
        plug.OnAttract(cable.SocketPosition + new Vector3(0.1f, 0.05f, 0f));

        plug.OnRelease(Vector2.zero);

        Assert.IsTrue(cable.IsPluggedIn);
        Assert.IsTrue(machine.IsOn);
        AssertNear(cable.SocketPosition, cable.PlugPosition, "plug seated in the socket");
    }

    [Test]
    public void ReleasedAwayFromTheSocket_StaysUnplugged_AndOff() {
        MachinePowerCable cable = CreateCable(out SecurityMachine machine);
        MachinePowerPlug plug = cable.Plug;
        Unplug(cable);
        plug.OnAttract(cable.SocketPosition + new Vector3(1.2f, -0.2f, 0f));

        plug.OnRelease(Vector2.zero);

        Assert.IsFalse(cable.IsPluggedIn);
        Assert.IsFalse(machine.IsOn);
        Assert.IsFalse(cable.IsHeld);
    }

    [Test]
    public void SecondHandTakingOver_DoesNotReleaseThePlug() {
        MachinePowerCable cable = CreateCable(out SecurityMachine machine);
        MachinePowerPlug plug = cable.Plug;
        Unplug(cable);
        plug.OnAttract(cable.SocketPosition);

        plug.OnGrab(plug.transform); // The grab controller re-grabs with the other hand.
        plug.OnAttract(cable.SocketPosition);

        Assert.IsTrue(cable.IsHeld);
        Assert.IsFalse(machine.IsOn);
    }

    [Test]
    public void GuardSwitchingTheMachineOn_PutsTheFreePlugBackIn() {
        MachinePowerCable cable = CreateCable(out SecurityMachine machine);
        MachinePowerPlug plug = cable.Plug;
        Unplug(cable);
        plug.OnAttract(cable.SocketPosition + new Vector3(1.2f, 0f, 0f));
        plug.OnRelease(Vector2.zero);

        machine.PowerOn(); // MachineReactivationTrigger.

        Assert.IsTrue(cable.IsPluggedIn);
        AssertNear(cable.SocketPosition, cable.PlugPosition, "plug back in the socket");
    }

    [Test]
    public void Plug_CannotGoFurtherThanTheCableReach() {
        MachinePowerCable cable = CreateCable(out _);
        MachinePowerPlug plug = cable.Plug;
        Unplug(cable);

        plug.OnAttract(cable.SocketPosition + new Vector3(50f, 0f, 0f));

        float distance = Vector2.Distance(cable.AnchorPosition, cable.PlugPosition);
        Assert.LessOrEqual(distance, cable.MaxReach + 0.001f);
        Assert.Greater(cable.MaxReach, Vector2.Distance(cable.AnchorPosition, cable.SocketPosition));
    }

    [Test]
    public void MovingThePlug_BendsTheRibbon_AndKeepsItAboveTheFloor() {
        MachinePowerCable cable = CreateCable(out _);
        MachinePowerPlug plug = cable.Plug;
        Unplug(cable);
        Vector3 target = cable.AnchorPosition + new Vector3(1.5f, 0.2f, 0f);

        plug.OnAttract(target);
        cable.RefreshVisual();

        Transform art = cable.transform.Find("CableArt");
        Vector3[] vertices = art.GetComponent<MeshFilter>().sharedMesh.vertices;
        float lowest = float.MaxValue;
        float furthest = float.MinValue;
        foreach (Vector3 vertex in vertices) {
            Vector3 world = art.TransformPoint(vertex);
            lowest = Mathf.Min(lowest, world.y);
            furthest = Mathf.Max(furthest, world.x);
        }

        Assert.Greater(furthest, target.x - 0.2f, "The cable reaches the plug.");
        Assert.Greater(lowest, cable.AnchorPosition.y - 0.3f, "The cable does not sink through the floor.");
    }

    [TestCase("RestingDesk.prefab", typeof(RestingMachine))]
    [TestCase("SecurityDesk.prefab", typeof(SecurityMachine))]
    [TestCase("SpawingDesk.prefab", typeof(SpawningMachine))]
    public void Prefab_HasThePowerCableInsteadOfTheEmergencyButton(string prefabName, System.Type machineType) {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(MachinesFolder + prefabName);
        Assert.IsNotNull(prefab, prefabName);

        MachinePowerCable cable = prefab.GetComponentInChildren<MachinePowerCable>(true);
        Assert.IsNotNull(cable, prefabName);
        Assert.AreSame(prefab.GetComponent(machineType), cable.Machine);
        Assert.AreSame(prefab.GetComponent<MeshRenderer>(), cable.DrawingBody);
        Assert.IsNotNull(cable.DrawingMaterial);
        Assert.AreEqual(AssetDatabase.LoadAssetAtPath<Material>(CableMaterialPath), cable.CableMaterial);
        Assert.AreEqual(AssetDatabase.LoadAssetAtPath<Material>(SocketMaterialPath), cable.SocketMaterial);
        Assert.IsNull(prefab.transform.Find("EmergencyStopButton"), "The emergency button is gone.");
        Assert.AreEqual(0, cable.GetComponents<ToggleButton>().Length);
    }

    [TestCase("RestingDesk.prefab")]
    [TestCase("SecurityDesk.prefab")]
    [TestCase("SpawingDesk.prefab")]
    public void Prefab_CableAndSocketSitAtTheRightCornerOfTheMachineDrawing(string prefabName) {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(MachinesFolder + prefabName);
        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        created.Add(instance);
        Assert.IsTrue(BatteryMachinePrefabBaker.RebuildProBuilderMesh(instance), "Body mesh rebuilt.");
        MachinePowerCable cable = instance.GetComponentInChildren<MachinePowerCable>();

        Assert.IsTrue(cable.TryBuild(), prefabName);

        var canvas = new MachineArtCanvas(instance.GetComponent<MeshFilter>(), cable.DrawingMaterial);
        Assert.IsTrue(canvas.TryGetPoint(MachinePowerCable.PixelToFraction(cable.MachineCornerPixel), out Vector3 corner));
        Assert.Less(Vector2.Distance(corner, cable.AnchorPosition), 0.3f, "The cable leaves the drawing's corner.");
        Assert.Greater(cable.SocketPosition.x, corner.x, "The socket is on the wall right of the machine.");
        Assert.Greater(cable.SocketPosition.y, corner.y, "The socket is above the floor.");
        Assert.AreEqual(cable.AnchorPosition.z, cable.SocketPosition.z, 0.001f, "Cable drawn in the XY plane.");
        Debug.Log($"[MachinePowerCableTests] {prefabName}: corner {corner}, anchor {cable.AnchorPosition}, "
            + $"socket {cable.SocketPosition}, reach {cable.MaxReach:0.00}");
    }

    [TestCase("ROOM_resting.prefab")]
    [TestCase("ROOM_security.prefab")]
    [TestCase("ROOM_Spawning.prefab")]
    public void Room_CableIsBuiltInThePlaneSeenByTheCamera(string roomName) {
        GameObject room = InstantiateRoom(roomName);
        MachinePowerCable cable = room.GetComponentInChildren<MachinePowerCable>(true);
        Assert.IsNotNull(cable, roomName);
        BatteryMachinePrefabBaker.RebuildProBuilderMesh(cable.DrawingBody.gameObject);

        Assert.IsTrue(cable.TryBuild(), roomName);

        Assert.AreEqual(cable.AnchorPosition.z, cable.SocketPosition.z, 0.001f, "Cable in a plane facing the camera.");
        // A_Corriger 24: cable and socket lie between the wall and every machine of the room.
        float wallZ = room.transform.position.z;
        Assert.Less(cable.CableZ, wallZ, "Cable in front of the room wall.");
        Assert.Less(cable.SocketZ, wallZ, "Socket in front of the room wall.");
        Assert.Less(cable.CableZ, cable.SocketZ, "Cable in front of its socket.");
        foreach (MeshRenderer machineArt in room.GetComponentsInChildren<MeshRenderer>(true)) {
            bool isMachineBody = machineArt.GetComponent<BaseMachine>() != null || machineArt.GetComponent<BatteryMachine>() != null;
            if (!isMachineBody)
                continue;
            Assert.Greater(cable.CableZ, machineArt.bounds.center.z, $"Cable behind {machineArt.name}.");
            Assert.Greater(cable.SocketZ, machineArt.bounds.center.z, $"Socket behind {machineArt.name}.");
        }
        Assert.AreEqual(0, cable.gameObject.layer, "Rendered by the game camera (Default layer).");
        Debug.Log($"[MachinePowerCableTests] {roomName}: anchor {cable.AnchorPosition}, socket {cable.SocketPosition}, "
            + $"drawing bounds {cable.DrawingBody.bounds}");

        BatteryMachine vendor = room.GetComponentInChildren<BatteryMachine>(true);
        if (vendor == null)
            return;

        // Rest room: the battery machine stands right of the Rest machine; the socket must stay clear of it.
        BatteryMachinePrefabBaker.RebuildProBuilderMesh(vendor.gameObject);
        MachineArtCanvas vendorCanvas = MachineArtCanvas.FromBody(vendor.gameObject);
        Assert.IsNotNull(vendorCanvas);
        Assert.IsTrue(vendorCanvas.TryGetPoint(new Vector2(1100f / 1920f, 0.5f), out Vector3 vendorLeft));
        Debug.Log($"[MachinePowerCableTests] {roomName}: battery machine drawing starts at x {vendorLeft.x}");
        Assert.Less(cable.SocketPosition.x + 0.25f, vendorLeft.x, "The socket does not cover the battery machine.");
    }

    // ---------- Helpers ----------

    /// <summary>The room as in the levels (its root is already turned -90 degrees around X).</summary>
    private GameObject InstantiateRoom(string roomName) {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Prefabs/Map/" + roomName);
        Assert.IsNotNull(prefab, roomName);
        var room = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        created.Add(room);
        return room;
    }

    private MachinePowerCable CreateCable(out SecurityMachine machine) {
        var machineObject = new GameObject("SecurityDesk");
        created.Add(machineObject);
        machine = machineObject.AddComponent<SecurityMachine>();

        var body = new GameObject("Body");
        created.Add(body);
        float width = MachinePowerCable.CanvasPixels.x / PixelsPerUnit;
        float height = MachinePowerCable.CanvasPixels.y / PixelsPerUnit;
        var mesh = new Mesh {
            vertices = new[] {
                new Vector3(0f, 0f, 0f), new Vector3(width, 0f, 0f),
                new Vector3(0f, height, 0f), new Vector3(width, height, 0f),
            },
            uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) },
            triangles = new[] { 0, 2, 1, 1, 2, 3 },
        };
        created.Add(mesh);
        body.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer renderer = body.AddComponent<MeshRenderer>();
        Material material = AssetDatabase.LoadAssetAtPath<Material>(CableMaterialPath); // Tiling 1, offset 0.
        Assert.IsNotNull(material);
        renderer.sharedMaterial = material;

        var cableObject = new GameObject("PowerCable");
        created.Add(cableObject);
        cableObject.transform.SetParent(machineObject.transform, false);
        MachinePowerCable cable = cableObject.AddComponent<MachinePowerCable>();
        cable.Configure(machine, renderer, material, MachinePowerCable.DrawingCornerPixel, material,
            AssetDatabase.LoadAssetAtPath<Material>(SocketMaterialPath));
        Assert.IsTrue(cable.TryBuild());
        return cable;
    }

    private static void Grab(MachinePowerPlug plug, Vector3 hand) {
        plug.OnGrab(plug.transform);
        plug.OnAttract(hand); // First position: the grab reference.
    }

    private static void Unplug(MachinePowerCable cable) {
        Grab(cable.Plug, cable.SocketPosition);
        cable.Plug.OnAttract(cable.SocketPosition + new Vector3(0.8f, 0f, 0f));
        Assert.IsFalse(cable.IsPluggedIn);
    }

    /// <summary>World point of a canvas pixel (top-left origin) on the test body.</summary>
    private static Vector3 CanvasPoint(Vector2 pixel) {
        return new Vector3(pixel.x / PixelsPerUnit, (MachinePowerCable.CanvasPixels.y - pixel.y) / PixelsPerUnit, 0f);
    }

    private static void AssertNear(Vector3 expected, Vector3 actual, string what) {
        Assert.Less(Vector2.Distance(expected, actual), 0.01f, $"{what}: expected {expected}, got {actual}");
    }
}
