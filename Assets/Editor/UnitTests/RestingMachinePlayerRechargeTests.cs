using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Rest machine recharge of the player's energy: slot > proximity > nothing.
/// </summary>
public class RestingMachinePlayerRechargeTests {
    private const string RestingDeskPath = "Assets/Resources/Prefabs/Map/Basic/Machines/RestingDesk.prefab";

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
    public void RechargeRate_SlotGreaterThanProximityGreaterThanNone() {
        RestingMachinePlayerRecharge recharge = CreateRecharge(out _, out _);

        float slot = recharge.GetRechargeRate(RestRechargeZone.Slot);
        float proximity = recharge.GetRechargeRate(RestRechargeZone.Proximity);
        float none = recharge.GetRechargeRate(RestRechargeZone.None);

        Assert.Greater(slot, proximity);
        Assert.Greater(proximity, none);
        Assert.AreEqual(0f, none);
    }

    [Test]
    public void ResolveZone_SlotThenProximityThenNone() {
        RestingMachinePlayerRecharge recharge = CreateRecharge(out _, out _);

        Assert.AreEqual(RestRechargeZone.Slot, recharge.ResolveZone(new Vector3(0f, 0f, 5f)));
        Assert.AreEqual(RestRechargeZone.Proximity, recharge.ResolveZone(new Vector3(2f, 0f, 0f)));
        Assert.AreEqual(RestRechargeZone.None, recharge.ResolveZone(new Vector3(10f, 0f, 0f)));
    }

    [Test]
    public void Tick_AddsMoreEnergyInSlotThanNearby_AndNothingFarAway() {
        RestingMachinePlayerRecharge recharge = CreateRecharge(out _, out EnergyBot energy);

        float inSlot = TickAt(recharge, energy, Vector3.zero);
        float nearby = TickAt(recharge, energy, new Vector3(2f, 0f, 0f));
        float farAway = TickAt(recharge, energy, new Vector3(10f, 0f, 0f));

        Assert.AreEqual(12f, inSlot, 0.001f);
        Assert.AreEqual(3f, nearby, 0.001f);
        Assert.AreEqual(0f, farAway, 0.001f);
    }

    [Test]
    public void Tick_MachineOff_NoRecharge() {
        RestingMachinePlayerRecharge recharge = CreateRecharge(out RestingMachine machine, out EnergyBot energy);
        machine.PowerOff();

        Assert.AreEqual(0f, TickAt(recharge, energy, Vector3.zero), 0.001f);
    }

    [Test]
    public void Tick_NeverExceedsMaxEnergy() {
        RestingMachinePlayerRecharge recharge = CreateRecharge(out _, out EnergyBot energy);
        energy.SetCurrentEnergy(95f);
        energy.transform.position = Vector3.zero;

        recharge.Tick(10f);

        Assert.AreEqual(100f, energy.CurrentEnergy, 0.001f);
    }

    [Test]
    public void AddEnergy_WithAutoRecharge_DoesNotRefillToMax() {
        // Regression: the natural recharge used to restart itself recursively on its first
        // synchronous tick, so any external energy gain refilled the player instantly.
        var playerObject = new GameObject("PlayerAutoRecharge");
        created.Add(playerObject);
        EnergyBot energy = playerObject.AddComponent<EnergyBot>();
        energy.SetStats(new RobotStats { MaxEnergy = 100f, CurrentEnergy = 10f, EnergyRechargeRate = 2f });

        energy.AddEnergy(1f);

        Assert.Less(energy.CurrentEnergy, 20f);
    }

    [Test]
    public void RestingDesk_HasPlayerRechargeOnItsSlot() {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(RestingDeskPath);
        Assert.IsNotNull(prefab);

        RestingMachinePlayerRecharge recharge = prefab.GetComponent<RestingMachinePlayerRecharge>();
        Assert.IsNotNull(recharge);
        Assert.AreSame(prefab.GetComponent<RestingMachine>(), recharge.Machine);
        Assert.IsNotNull(recharge.SlotZone);
        Assert.IsNotNull(recharge.SlotZone.GetComponent<RestingSlot>());
        Assert.Greater(recharge.SlotRechargePerSecond, recharge.ProximityRechargePerSecond);
        Assert.Greater(recharge.ProximityRechargePerSecond, 0f);
        Assert.Greater(recharge.ProximityRadius, 0f);
    }

    private static float TickAt(RestingMachinePlayerRecharge recharge, EnergyBot energy, Vector3 position) {
        energy.SetCurrentEnergy(10f);
        energy.transform.position = position;
        recharge.Tick(1f);
        return energy.CurrentEnergy - 10f;
    }

    private RestingMachinePlayerRecharge CreateRecharge(out RestingMachine machine, out EnergyBot energy) {
        var machineObject = new GameObject("RestingDesk");
        created.Add(machineObject);
        machineObject.AddComponent<MeshRenderer>();
        machine = machineObject.AddComponent<RestingMachine>();

        var slotObject = new GameObject("RestingSlot");
        created.Add(slotObject);
        BoxCollider2D slot = slotObject.AddComponent<BoxCollider2D>();
        slot.size = Vector2.one;
        slot.isTrigger = true;
        Physics2D.SyncTransforms();

        var playerObject = new GameObject("Player");
        created.Add(playerObject);
        energy = playerObject.AddComponent<EnergyBot>();
        energy.SetAutoRecharge(false);
        energy.SetStats(new RobotStats { MaxEnergy = 100f, CurrentEnergy = 10f });

        RestingMachinePlayerRecharge recharge = machineObject.AddComponent<RestingMachinePlayerRecharge>();
        recharge.Configure(machine, slot, energy, 3f, 3f, 12f);
        return recharge;
    }
}
