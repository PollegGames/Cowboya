using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Emergency-stop button of the Rest, Security and Spawn Followers machines:
/// press = OFF (latched in), press again = ON (pops out).
/// </summary>
public class EmergencyStopButtonTests {
    private const string MachinesFolder = "Assets/Resources/Prefabs/Map/Basic/Machines/";

    private readonly List<GameObject> created = new List<GameObject>();

    [TearDown]
    public void TearDown() {
        foreach (GameObject go in created) {
            if (go != null)
                Object.DestroyImmediate(go);
        }

        created.Clear();
    }

    [Test]
    public void Press_OnMachine_TurnsItOff_AndLatchesCapIn() {
        SecurityMachine machine = CreateMachine();
        EmergencyStopButton button = CreateButton(machine, out Transform cap);
        Vector3 upPosition = cap.localPosition;

        button.Press();

        Assert.IsFalse(machine.IsOn);
        Assert.IsTrue(button.IsPressed);
        Assert.Less(cap.localPosition.y, upPosition.y, "The cap sinks when pushed in.");
    }

    [Test]
    public void PressAgain_TurnsMachineBackOn_AndPopsCapOut() {
        SecurityMachine machine = CreateMachine();
        EmergencyStopButton button = CreateButton(machine, out Transform cap);
        Vector3 upPosition = cap.localPosition;
        button.Press();

        button.Press();

        Assert.IsTrue(machine.IsOn);
        Assert.IsFalse(button.IsPressed);
        Assert.AreEqual(upPosition, cap.localPosition);
    }

    [Test]
    public void ExternalPowerOn_PopsCapOut() {
        SecurityMachine machine = CreateMachine();
        EmergencyStopButton button = CreateButton(machine, out Transform cap);
        Vector3 upPosition = cap.localPosition;
        button.Press();

        machine.PowerOn(); // e.g. a guard reactivates the machine.

        Assert.IsFalse(button.IsPressed);
        Assert.AreEqual(upPosition, cap.localPosition);
    }

    [Test]
    public void Grab_PressesOnce_UntilReleased() {
        SecurityMachine machine = CreateMachine();
        EmergencyStopButton button = CreateButton(machine, out _);

        button.OnGrab(button.transform);
        button.OnGrab(button.transform);
        Assert.IsFalse(machine.IsOn, "A second grab while held does not toggle again.");

        button.OnRelease(Vector2.zero);
        button.OnGrab(button.transform);
        Assert.IsTrue(machine.IsOn);
    }

    [TestCase("RestingDesk.prefab", typeof(RestingMachine))]
    [TestCase("SecurityDesk.prefab", typeof(SecurityMachine))]
    [TestCase("SpawingDesk.prefab", typeof(SpawningMachine))]
    public void Prefab_HasEmergencyStopButtonInsteadOfOffButton(string prefabName, System.Type machineType) {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(MachinesFolder + prefabName);
        Assert.IsNotNull(prefab, prefabName);

        EmergencyStopButton button = prefab.GetComponentInChildren<EmergencyStopButton>(true);
        Assert.IsNotNull(button, prefabName);
        Assert.AreSame(prefab.GetComponent(machineType), button.Machine);
        Assert.IsNotNull(button.Cap);

        ToggleButton toggle = button.GetComponent<ToggleButton>();
        Assert.IsNotNull(toggle, "The hand hit still goes through ToggleButton.");
        Assert.AreEqual(1, toggle.OnToggle.GetPersistentEventCount());
        Assert.AreSame(button, toggle.OnToggle.GetPersistentTarget(0));
        Assert.AreEqual(nameof(EmergencyStopButton.Press), toggle.OnToggle.GetPersistentMethodName(0));

        Collider2D grabZone = null;
        foreach (Collider2D collider in button.GetComponentsInChildren<Collider2D>(true)) {
            if (collider.gameObject.layer == LayerMask.NameToLayer("CubeUpgrade"))
                grabZone = collider;
        }

        Assert.IsNotNull(grabZone, "A trigger on the player's grab layer lets the hand grab the button.");
        Assert.IsTrue(grabZone.isTrigger);
        Assert.AreSame(button, grabZone.GetComponentInParent<IGrabbable>(true) as EmergencyStopButton);
    }

    private SecurityMachine CreateMachine() {
        var machineObject = new GameObject("SecurityDesk");
        created.Add(machineObject);
        return machineObject.AddComponent<SecurityMachine>();
    }

    private EmergencyStopButton CreateButton(BaseMachine machine, out Transform cap) {
        var buttonObject = new GameObject("EmergencyStopButton");
        created.Add(buttonObject);
        cap = new GameObject("Cap").transform;
        cap.SetParent(buttonObject.transform, false);
        cap.localPosition = new Vector3(0f, 0.3f, 0f);
        EmergencyStopButton button = buttonObject.AddComponent<EmergencyStopButton>();
        button.Configure(machine, cap);
        return button;
    }
}
