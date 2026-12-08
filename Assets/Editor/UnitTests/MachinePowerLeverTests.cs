using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Power lever of the worker machine: up = ON, down = OFF.
/// </summary>
public class MachinePowerLeverTests
{
    private const string WorkingDeskPath = "Assets/Resources/Prefabs/Map/Basic/Machines/WorkingDesk.prefab";

    private readonly List<GameObject> created = new List<GameObject>();

    [TearDown]
    public void TearDown()
    {
        foreach (GameObject go in created)
        {
            if (go != null)
                Object.DestroyImmediate(go);
        }

        created.Clear();
    }

    [Test]
    public void Configure_OnMachine_LeverIsUp()
    {
        FactoryMachine machine = CreateMachine();
        MachinePowerLever lever = CreateLever(machine, out _);

        Assert.IsTrue(machine.IsOn);
        Assert.IsTrue(lever.IsUp);
        Assert.AreEqual(0f, lever.Position);
    }

    [Test]
    public void LeverDown_TurnsMachineOff()
    {
        FactoryMachine machine = CreateMachine();
        MachinePowerLever lever = CreateLever(machine, out _);

        lever.SetLeverPosition(1f);

        Assert.IsFalse(machine.IsOn);
        Assert.IsFalse(lever.IsUp);
    }

    [Test]
    public void LeverUp_TurnsMachineBackOn()
    {
        FactoryMachine machine = CreateMachine();
        MachinePowerLever lever = CreateLever(machine, out _);
        lever.SetLeverPosition(1f);

        lever.SetLeverPosition(0f);

        Assert.IsTrue(machine.IsOn);
        Assert.IsTrue(lever.IsUp);
    }

    [Test]
    public void HalfThrow_DoesNotSwitchMachine()
    {
        FactoryMachine machine = CreateMachine();
        MachinePowerLever lever = CreateLever(machine, out _);

        lever.SetLeverPosition(0.6f);
        Assert.IsTrue(machine.IsOn, "Not past the OFF threshold yet.");

        lever.SetLeverPosition(1f);
        lever.SetLeverPosition(0.4f);
        Assert.IsFalse(machine.IsOn, "Not past the ON threshold yet.");
    }

    [Test]
    public void GrabAndPullHandDown_TurnsMachineOff_ThenPushUp_TurnsOn()
    {
        FactoryMachine machine = CreateMachine();
        MachinePowerLever lever = CreateLever(machine, out _);

        lever.OnGrab(lever.transform);
        lever.OnAttract(new Vector2(0f, 1f)); // Reference point.
        lever.OnAttract(new Vector2(0f, -5f));
        Assert.IsFalse(machine.IsOn);
        Assert.AreEqual(1f, lever.Position);

        lever.OnAttract(new Vector2(0f, 3f));
        Assert.IsTrue(machine.IsOn);
        Assert.AreEqual(0f, lever.Position);
        lever.OnRelease(Vector2.zero);
        Assert.IsFalse(lever.IsHeld);
    }

    [Test]
    public void Handle_RotatesBetweenUpAndDownAngles()
    {
        FactoryMachine machine = CreateMachine();
        MachinePowerLever lever = CreateLever(machine, out Transform handle);
        float upAngle = handle.localEulerAngles.z;

        lever.SetLeverPosition(1f);
        float downAngle = handle.localEulerAngles.z;

        Assert.AreEqual(-35f, Mathf.DeltaAngle(0f, upAngle), 0.01f);
        Assert.AreEqual(-145f, Mathf.DeltaAngle(0f, downAngle), 0.01f);
    }

    [Test]
    public void SnapToMachineState_FollowsExternalPowerChange()
    {
        FactoryMachine machine = CreateMachine();
        MachinePowerLever lever = CreateLever(machine, out _);

        machine.PowerOff();
        lever.SnapToMachineState();
        Assert.IsFalse(lever.IsUp);

        machine.PowerOn();
        lever.SnapToMachineState();
        Assert.IsTrue(lever.IsUp);
    }

    [Test]
    public void WorkingDesk_HasPowerLeverInsteadOfOffButton()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(WorkingDeskPath);
        Assert.IsNotNull(prefab);

        Assert.IsNull(prefab.GetComponentInChildren<ToggleButton>(true), "The OFF button is replaced by the lever.");

        MachinePowerLever lever = prefab.GetComponentInChildren<MachinePowerLever>(true);
        Assert.IsNotNull(lever);
        Assert.AreSame(prefab.GetComponent<FactoryMachine>(), lever.Machine);
        Assert.IsNotNull(lever.Handle);

        Collider2D grabZone = null;
        foreach (Collider2D collider in lever.GetComponentsInChildren<Collider2D>(true))
        {
            if (collider.gameObject.layer == LayerMask.NameToLayer("CubeUpgrade"))
                grabZone = collider;
        }

        Assert.IsNotNull(grabZone, "A trigger on the player's grab layer lets the hand grab the lever.");
        Assert.IsTrue(grabZone.isTrigger);
        Assert.AreSame(lever, grabZone.GetComponentInParent<IGrabbable>(true) as MachinePowerLever);
    }

    [Test]
    public void WorkingDesk_PowerSliderShowsTheUserDrawings()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(WorkingDeskPath);
        MachinePowerLever lever = prefab.GetComponentInChildren<MachinePowerLever>(true);
        Assert.IsNotNull(lever);
        Assert.AreEqual(MachinePowerLever.LeverMotion.Slide, lever.Motion, "The worker machine switch is a slider in the drawn slot.");
        Assert.IsEmpty(lever.GetComponentsInChildren<SpriteRenderer>(true), "Switch art is mesh only.");

        Transform art = lever.Handle.Find("SliderArt");
        Assert.IsNotNull(art, "SliderArt under the handle.");
        Assert.IsNotNull(art.GetComponent<MeshFilter>().sharedMesh);

        var so = new SerializedObject(lever);
        var onMaterial = (Material)so.FindProperty("onMaterial").objectReferenceValue;
        var offMaterial = (Material)so.FindProperty("offMaterial").objectReferenceValue;
        Assert.IsNotNull(onMaterial);
        Assert.IsNotNull(offMaterial);
        StringAssert.EndsWith("ButtonWorkerMachineOn.png", AssetDatabase.GetAssetPath(onMaterial.mainTexture));
        StringAssert.EndsWith("ButtonWorkerMachineOff.png", AssetDatabase.GetAssetPath(offMaterial.mainTexture));
        Assert.AreSame(art.GetComponent<Renderer>(), so.FindProperty("stateArt").objectReferenceValue);

        Vector3 up = so.FindProperty("upLocalPosition").vector3Value;
        Vector3 down = so.FindProperty("downLocalPosition").vector3Value;
        Assert.Greater(up.y, down.y, "ON is at the top of the slot.");
    }

    [Test]
    public void Slide_MovesHandleBetweenPositions_AndSwapsArtWithMachineState()
    {
        FactoryMachine machine = CreateMachine();
        MachinePowerLever lever = CreateLever(machine, out Transform handle);
        var artObject = new GameObject("Art");
        created.Add(artObject);
        Renderer art = artObject.AddComponent<MeshRenderer>();
        var on = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
        var off = new Material(on);

        lever.ConfigureSlide(new Vector3(0f, 0.5f, 0f), new Vector3(0f, -0.5f, 0f), art, on, off);
        lever.SetLeverPosition(0f);
        Assert.AreEqual(0.5f, handle.localPosition.y, 0.001f);
        Assert.AreSame(on, art.sharedMaterial);

        lever.SetLeverPosition(1f);
        Assert.AreEqual(-0.5f, handle.localPosition.y, 0.001f);
        Assert.IsFalse(machine.IsOn);
        Assert.AreSame(off, art.sharedMaterial);

        Object.DestroyImmediate(on);
        Object.DestroyImmediate(off);
    }

    [Test]
    public void HandLock_HandStaysOnKnob_AndAimAlongRailMovesTheSlider()
    {
        FactoryMachine machine = CreateMachine();
        MachinePowerLever lever = CreateLever(machine, out Transform handle);
        lever.ConfigureSlide(new Vector3(0f, 0.5f, 0f), new Vector3(0f, -0.5f, 0f));
        lever.SetLeverPosition(0f);

        lever.OnGrab(lever.transform);
        // First aim point is only the reference: no jump, the hand goes to the knob.
        Vector2 point = lever.DriveHandLock(new Vector2(3f, 0f));
        Assert.AreEqual(0f, lever.Position);
        Assert.AreEqual((Vector2)handle.position, point);

        // Aim moves down by the whole rail: knob at the bottom, machine OFF, hand still on the knob.
        point = lever.DriveHandLock(new Vector2(3f, -1f));
        Assert.AreEqual(1f, lever.Position, 0.001f);
        Assert.IsFalse(machine.IsOn);
        Assert.AreEqual(-0.5f, point.y, 0.001f);
        Assert.AreEqual(handle.position.x, point.x, 0.001f, "The hand stays on the rail, not on the aim.");

        // Hand reports are ignored while hand-locked (the knob does not follow the physical hand).
        lever.OnAttract(new Vector2(0f, 10f));
        Assert.AreEqual(1f, lever.Position, 0.001f);

        lever.OnRelease(Vector2.zero);
        Assert.IsFalse(lever.IsHeld);
    }

    [Test]
    public void HandLock_ShortAimMovementDown_SwitchesTheWorkerMachineOff()
    {
        FactoryMachine machine = CreateMachine();
        MachinePowerLever lever = CreateLever(machine, out _);
        lever.ConfigureSlide(new Vector3(0f, 0.5f, 0f), new Vector3(0f, -0.5f, 0f));
        lever.SetLeverPosition(0f);

        lever.OnGrab(lever.transform);
        lever.DriveHandLock(new Vector2(0f, 0f));
        // A third of the rail is enough with the aim gain.
        lever.DriveHandLock(new Vector2(0f, -0.35f));

        Assert.IsFalse(machine.IsOn);
        lever.OnRelease(Vector2.zero);
    }

    [Test]
    public void ReleasedPastHalf_FinishesTheThrow_InsteadOfSpringingBack()
    {
        FactoryMachine machine = CreateMachine();
        MachinePowerLever lever = CreateLever(machine, out _);
        lever.ConfigureSlide(new Vector3(0f, 0.5f, 0f), new Vector3(0f, -0.5f, 0f));
        lever.SetLeverPosition(0f);

        lever.OnGrab(lever.transform);
        lever.DriveHandLock(new Vector2(0f, 0f));
        lever.DriveHandLock(new Vector2(0f, -0.25f)); // ~0.6: past half, not past the OFF threshold.
        Assert.IsTrue(machine.IsOn);

        lever.OnRelease(Vector2.zero);
        Assert.IsFalse(machine.IsOn, "Released past half way: the machine switches OFF.");
    }

    [Test]
    public void ReleasedBeforeHalf_SpringsBack_MachineStaysOn()
    {
        FactoryMachine machine = CreateMachine();
        MachinePowerLever lever = CreateLever(machine, out _);
        lever.ConfigureSlide(new Vector3(0f, 0.5f, 0f), new Vector3(0f, -0.5f, 0f));
        lever.SetLeverPosition(0f);

        lever.OnGrab(lever.transform);
        lever.DriveHandLock(new Vector2(0f, 0f));
        lever.DriveHandLock(new Vector2(0f, -0.1f));
        lever.OnRelease(Vector2.zero);

        Assert.IsTrue(machine.IsOn);
    }

    [Test]
    public void HandLock_GrabbedLever_KeepsItsDepthInTheMachine()
    {
        Assert.IsTrue(typeof(IHandLock).IsAssignableFrom(typeof(MachinePowerLever)),
            "The lever is hand-locked, so the grab controller leaves it at its machine depth.");
    }

    [Test]
    public void LimitMoveToHandLock_BlocksWalkingAway_AllowsComingBack()
    {
        // Body right of the knob, at the reach limit.
        Assert.AreEqual(0f, PlayerMovementController.LimitMoveToHandLock(1f, 1f, 0f, 0.9f));
        Assert.AreEqual(-1f, PlayerMovementController.LimitMoveToHandLock(-1f, 1f, 0f, 0.9f));
        // Body left of the knob, at the reach limit.
        Assert.AreEqual(0f, PlayerMovementController.LimitMoveToHandLock(-1f, -1f, 0f, 0.9f));
        Assert.AreEqual(1f, PlayerMovementController.LimitMoveToHandLock(1f, -1f, 0f, 0.9f));
        // Within reach: free.
        Assert.AreEqual(1f, PlayerMovementController.LimitMoveToHandLock(1f, 0.3f, 0f, 0.9f));
    }

    private FactoryMachine CreateMachine()
    {
        var machineObject = new GameObject("WorkingDesk");
        created.Add(machineObject);
        machineObject.AddComponent<MeshRenderer>();
        return machineObject.AddComponent<FactoryMachine>();
    }

    private MachinePowerLever CreateLever(FactoryMachine machine, out Transform handle)
    {
        var leverObject = new GameObject("PowerLever");
        created.Add(leverObject);
        leverObject.AddComponent<BoxCollider2D>();
        handle = new GameObject("Handle").transform;
        handle.SetParent(leverObject.transform, false);
        MachinePowerLever lever = leverObject.AddComponent<MachinePowerLever>();
        lever.Configure(machine, handle);
        return lever;
    }
}
