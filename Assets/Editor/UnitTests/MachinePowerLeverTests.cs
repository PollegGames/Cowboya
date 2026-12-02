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
    public void WorkingDesk_PowerLeverArtIsMeshOnly()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(WorkingDeskPath);
        MachinePowerLever lever = prefab.GetComponentInChildren<MachinePowerLever>(true);
        Assert.IsNotNull(lever);

        Assert.IsEmpty(lever.GetComponentsInChildren<SpriteRenderer>(true), "Lever art is mesh only, ready for hand-drawn textures.");

        foreach (string part in new[] { "LeverBase", "Handle/HandleArt", "Handle/Knob" })
        {
            Transform art = lever.transform.Find(part);
            Assert.IsNotNull(art, part);
            Assert.IsNotNull(art.GetComponent<MeshFilter>(), part);
            MeshRenderer renderer = art.GetComponent<MeshRenderer>();
            Assert.IsNotNull(renderer, part);
            Assert.IsNotNull(renderer.sharedMaterial, part);
        }
    }

    [Test]
    public void WorkingDesk_PowerLeverUvsCoverWholeTexture()
    {
        // A hand-drawn texture must map once, upright, on each part (UV 0..1, bottom-left to top-right).
        GameObject root = PrefabUtility.LoadPrefabContents(WorkingDeskPath);
        try
        {
            Transform lever = root.GetComponentInChildren<MachinePowerLever>(true).transform;
            foreach (string part in new[] { "LeverBase", "Handle/HandleArt", "Handle/Knob" })
            {
                Mesh mesh = lever.Find(part).GetComponent<MeshFilter>().sharedMesh;
                Assert.IsNotNull(mesh, part);

                Vector2 min = Vector2.positiveInfinity;
                Vector2 max = Vector2.negativeInfinity;
                Vector3[] vertices = mesh.vertices;
                Vector2[] uvs = mesh.uv;
                for (int i = 0; i < uvs.Length; i++)
                {
                    min = Vector2.Min(min, uvs[i]);
                    max = Vector2.Max(max, uvs[i]);
                    if (vertices[i].x > 0.4f)
                        Assert.Greater(uvs[i].x, 0.5f, part + ": texture mirrored horizontally");
                    if (vertices[i].y > 0.4f)
                        Assert.Greater(uvs[i].y, 0.5f, part + ": texture upside down");
                }

                Assert.AreEqual(0f, min.x, 0.01f, part);
                Assert.AreEqual(0f, min.y, 0.01f, part);
                Assert.AreEqual(1f, max.x, 0.01f, part);
                Assert.AreEqual(1f, max.y, 0.01f, part);
            }
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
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
