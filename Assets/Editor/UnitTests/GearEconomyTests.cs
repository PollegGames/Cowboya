using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>Gears dropped by robots, their collection, the rare battery drop and the battery machine.</summary>
public class GearEconomyTests {
    private readonly List<Object> created = new List<Object>();

    [TearDown]
    public void TearDown() {
        foreach (Object item in created) {
            if (item != null)
                Object.DestroyImmediate(item);
        }

        created.Clear();
    }

    // ---------- Drops ----------

    [Test]
    public void Roll_DropsGearsWithinRange() {
        RobotLootSettings settings = NewSettings(1, 3, 5, 0.07f);

        Assert.AreEqual(1, RobotLootDropper.Roll(settings, false, Sequence(0f, 0.99f)).Gears);
        Assert.AreEqual(2, RobotLootDropper.Roll(settings, false, Sequence(0.5f, 0.99f)).Gears);
        Assert.AreEqual(3, RobotLootDropper.Roll(settings, false, Sequence(0.999f, 0.99f)).Gears);
        Assert.AreEqual(3, RobotLootDropper.Roll(settings, false, Sequence(1f, 0.99f)).Gears, "1 must not overflow max.");
    }

    [Test]
    public void Roll_BossMultipliesGears() {
        RobotLootSettings settings = NewSettings(2, 2, 5, 0f);

        Assert.AreEqual(10, RobotLootDropper.Roll(settings, true, Sequence(0f, 0.5f)).Gears);
    }

    [Test]
    public void Roll_BatteryOnlyBelowChance() {
        RobotLootSettings settings = NewSettings(1, 1, 1, 0.07f);

        Assert.IsTrue(RobotLootDropper.Roll(settings, false, Sequence(0f, 0.069f)).Battery);
        Assert.IsFalse(RobotLootDropper.Roll(settings, false, Sequence(0f, 0.07f)).Battery);
        Assert.IsFalse(RobotLootDropper.Roll(settings, false, Sequence(0f, 0.5f)).Battery);
    }

    [Test]
    public void Roll_BatteryIsRareOverManyKills() {
        RobotLootSettings settings = NewSettings(1, 3, 5, RobotLootSettings.DefaultBatteryDropChance);
        var random = new System.Random(1234);
        int batteries = 0;
        const int kills = 10000;
        for (int i = 0; i < kills; i++) {
            if (RobotLootDropper.Roll(settings, false, () => (float)random.NextDouble()).Battery)
                batteries++;
        }

        float rate = batteries / (float)kills;
        Assert.That(rate, Is.InRange(0.05f, 0.10f));
    }

    [Test]
    public void DefaultSettingsAsset_IsWiredAndRare() {
        RobotLootSettings settings = AssetDatabase.LoadAssetAtPath<RobotLootSettings>(EconomyPrefabBaker.LootSettingsPath);

        Assert.IsNotNull(settings, "Run Cowboya/Economy/Bake Economy Assets.");
        Assert.IsNotNull(settings.GearPrefab);
        Assert.IsNotNull(settings.BatteryPrefab);
        Assert.That(settings.BatteryDropChance, Is.InRange(0.05f, 0.10f));
        Assert.GreaterOrEqual(settings.MinGears, 1);
    }

    [Test]
    public void Spawn_CreatesOneGearPerGearAndTheBattery() {
        GearPickup gearPrefab = NewGear(out _);
        BatteryPickup batteryPrefab = NewBattery();
        RobotLootSettings settings = NewSettings(1, 3, 5, 0.07f);
        settings.Configure(gearPrefab, batteryPrefab, 1, 3, 5, 0.07f);

        List<GameObject> drops = RobotLootDropper.Spawn(new RobotLoot(3, true), new Vector3(2f, 1f, -0.35f), settings);
        created.AddRange(drops);

        Assert.AreEqual(4, drops.Count);
        Assert.AreEqual(3, drops.FindAll(d => d.GetComponent<GearPickup>() != null).Count);
        Assert.AreEqual(1, drops.FindAll(d => d.GetComponent<BatteryPickup>() != null).Count);
        Assert.AreEqual(-0.35f, drops[0].transform.position.z, 1e-4f, "Drops keep the robot's depth.");
    }

    [Test]
    public void Spawn_NoBatteryWhenNotRolled() {
        GearPickup gearPrefab = NewGear(out _);
        RobotLootSettings settings = NewSettings(1, 3, 5, 0.07f);
        settings.Configure(gearPrefab, NewBattery(), 1, 3, 5, 0.07f);

        List<GameObject> drops = RobotLootDropper.Spawn(new RobotLoot(2, false), Vector3.zero, settings);
        created.AddRange(drops);

        Assert.AreEqual(2, drops.Count);
        Assert.IsTrue(drops.TrueForAll(d => d.GetComponent<GearPickup>() != null));
    }

    // ---------- Collection ----------

    [Test]
    public void Gear_FarFromPlayer_IsNotCollected() {
        GearPickup gear = NewGear(out Transform player);
        PlayerRunStats stats = NewRunStats();
        gear.SetRunStatsOverride(stats);
        player.position = new Vector3(10f, 0f, 0f);

        for (int i = 0; i < 20; i++)
            gear.Tick(0.1f);

        Assert.IsFalse(gear.IsAttracted);
        Assert.IsFalse(gear.IsCollected);
        Assert.AreEqual(0, stats.Gears);
    }

    [Test]
    public void Gear_InMagnetRadius_FliesToPlayerAndIsCounted() {
        GearPickup gear = NewGear(out Transform player);
        PlayerRunStats stats = NewRunStats();
        gear.SetRunStatsOverride(stats);
        player.position = new Vector3(2f, 0f, 0f);

        bool collected = false;
        for (int i = 0; i < 30 && !collected; i++)
            collected = gear.Tick(0.05f);

        Assert.IsTrue(collected);
        Assert.IsTrue(gear.IsCollected);
        Assert.AreEqual(1, stats.Gears);

        gear.Tick(0.05f);
        gear.Collect();
        Assert.AreEqual(1, stats.Gears, "A gear is only counted once.");
    }

    [Test]
    public void Gear_WaitsForMagnetDelay() {
        GearPickup gear = NewGear(out Transform player);
        gear.Configure(1, 2.5f, 0.35f, 9f, 1f);
        gear.SetRunStatsOverride(NewRunStats());
        player.position = new Vector3(0.1f, 0f, 0f);

        Assert.IsFalse(gear.Tick(0.5f));
        Assert.IsTrue(gear.Tick(0.6f));
    }

    [Test]
    public void RunStats_GearsAddSpendAndReset() {
        PlayerRunStats stats = NewRunStats();
        int changes = 0;
        stats.GearsChanged += () => changes++;

        stats.AddGears(7);
        stats.AddGears(0);
        Assert.AreEqual(7, stats.Gears);
        Assert.IsFalse(stats.TrySpendGears(8));
        Assert.AreEqual(7, stats.Gears);
        Assert.IsTrue(stats.TrySpendGears(5));
        Assert.AreEqual(2, stats.Gears);

        stats.LevelMaxEnergyBonus = 10f;
        stats.Reset();
        Assert.AreEqual(0, stats.Gears);
        Assert.AreEqual(0f, stats.LevelMaxEnergyBonus);
        Assert.AreEqual(3, changes);
    }

    // ---------- Battery machine ----------

    [Test]
    public void Purchase_RefusedWithoutEnoughGears() {
        PlayerRunStats stats = NewRunStats();
        stats.AddGears(4);
        RobotStats player = NewPlayer(100f);

        BatteryPurchaseResult result = BatteryMachine.Purchase(new BatteryOffer(10f, 5), stats, player, true);

        Assert.AreEqual(BatteryPurchaseResult.NotEnoughGears, result);
        Assert.AreEqual(4, stats.Gears);
        Assert.AreEqual(100f, player.MaxEnergy);
        Assert.AreEqual(0f, stats.LevelMaxEnergyBonus);
    }

    [Test]
    public void Purchase_SpendsGearsAndRaisesMaxEnergy() {
        PlayerRunStats stats = NewRunStats();
        stats.AddGears(12);
        RobotStats player = NewPlayer(100f);
        player.CurrentEnergy = 60f;

        BatteryPurchaseResult result = BatteryMachine.Purchase(new BatteryOffer(20f, 10), stats, player, true);

        Assert.AreEqual(BatteryPurchaseResult.Purchased, result);
        Assert.AreEqual(2, stats.Gears);
        Assert.AreEqual(120f, player.MaxEnergy);
        Assert.AreEqual(80f, player.CurrentEnergy);
        Assert.AreEqual(20f, stats.LevelMaxEnergyBonus);
    }

    [Test]
    public void Machine_TryPurchase_UsesOfferByIndexAndRejectsBadIndex() {
        var go = new GameObject("BatteryMachine");
        created.Add(go);
        BatteryMachine machine = go.AddComponent<BatteryMachine>();
        PlayerRunStats stats = NewRunStats();
        RobotStats player = NewPlayer(100f);
        machine.SetOverrides(stats, player);
        stats.AddGears(BatteryMachine.DefaultOffers[3].Price);

        Assert.AreEqual(BatteryPurchaseResult.InvalidOffer, machine.TryPurchase(4));
        Assert.AreEqual(BatteryPurchaseResult.Purchased, machine.TryPurchase(3));
        Assert.AreEqual(140f, player.MaxEnergy);
        Assert.AreEqual(BatteryPurchaseResult.NotEnoughGears, machine.TryPurchase(0));
    }

    [Test]
    public void Machine_DefaultOffers_AreTenToFortyWithRisingPrices() {
        float[] energies = { 10f, 20f, 30f, 40f };
        Assert.AreEqual(energies.Length, BatteryMachine.DefaultOffers.Length);
        for (int i = 0; i < energies.Length; i++) {
            Assert.AreEqual(energies[i], BatteryMachine.DefaultOffers[i].Energy);
            if (i > 0)
                Assert.Greater(BatteryMachine.DefaultOffers[i].Price, BatteryMachine.DefaultOffers[i - 1].Price);
        }
    }

    [Test]
    public void LevelBonus_SurvivesCaptureApplyInLevel_AndResetsOnNextLevel() {
        PlayerRunStats stats = NewRunStats();
        stats.MaxEnergyBonus = 0f;
        RobotStats player = NewPlayer(100f);
        stats.AddGears(5);
        Assert.AreEqual(BatteryPurchaseResult.Purchased, BatteryMachine.Purchase(new BatteryOffer(10f, 5), stats, player, true));
        Assert.AreEqual(110f, player.MaxEnergy);

        // Same level (e.g. laboratory cube machine): capture then apply keeps the bought energy.
        stats.Capture(player);
        Assert.AreEqual(100f, stats.MaxEnergy, "The run's base max energy never includes the level bonus.");
        RobotStats sameLevel = NewPlayer(100f);
        stats.Apply(sameLevel, null, null);
        Assert.AreEqual(110f, sameLevel.MaxEnergy);

        // Level exit: capture; next level: BeginLevel then Apply drops it.
        stats.Capture(sameLevel);
        stats.BeginLevel();
        RobotStats nextLevel = NewPlayer(100f);
        stats.Apply(nextLevel, null, null);
        Assert.AreEqual(100f, nextLevel.MaxEnergy);
        Assert.LessOrEqual(nextLevel.CurrentEnergy, 100f);
        Assert.AreEqual(0f, stats.LevelMaxEnergyBonus);
    }

    [Test]
    public void LevelBonus_DoesNotTouchCubeMaxEnergyBonus() {
        PlayerRunStats stats = NewRunStats();
        RobotStats player = NewPlayer(100f);
        stats.Capture(player);
        stats.MaxEnergyBonus = 15f;
        RobotStats withCube = NewPlayer(100f);
        stats.Apply(withCube, null, null);
        Assert.AreEqual(115f, withCube.MaxEnergy);

        stats.AddGears(10);
        BatteryMachine.Purchase(new BatteryOffer(20f, 10), stats, withCube, true);
        Assert.AreEqual(135f, withCube.MaxEnergy);

        stats.Capture(withCube);
        stats.BeginLevel();
        RobotStats next = NewPlayer(100f);
        stats.Apply(next, null, null);
        Assert.AreEqual(115f, next.MaxEnergy, "The cube bonus lasts the whole run, the battery only one level.");
    }

    [Test]
    public void MachineButton_BuysItsOffer() {
        var go = new GameObject("BatteryMachine");
        created.Add(go);
        BatteryMachine machine = go.AddComponent<BatteryMachine>();
        PlayerRunStats stats = NewRunStats();
        RobotStats player = NewPlayer(100f);
        machine.SetOverrides(stats, player);
        stats.AddGears(100);

        var buttonObject = new GameObject("BuyButton_1");
        created.Add(buttonObject);
        buttonObject.transform.SetParent(go.transform);
        ToggleButton toggle = buttonObject.AddComponent<ToggleButton>();
        BatteryMachineButton button = buttonObject.AddComponent<BatteryMachineButton>();
        button.Configure(machine, 1, null);

        Assert.AreEqual(BatteryPurchaseResult.Purchased, button.TryPress());
        Assert.AreEqual(120f, player.MaxEnergy);
        Assert.AreEqual(100 - BatteryMachine.DefaultOffers[1].Price, stats.Gears);
        Assert.IsNotNull(toggle);
    }

    [Test]
    public void BatteryMachinePrefab_HasFourWiredButtons() {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(EconomyPrefabBaker.BatteryMachinePrefabPath);
        Assert.IsNotNull(prefab, "Run Cowboya/Economy/Bake Economy Assets.");

        BatteryMachine machine = prefab.GetComponent<BatteryMachine>();
        Assert.IsNotNull(machine);
        Assert.AreEqual(4, machine.OfferCount);

        BatteryMachineButton[] buttons = prefab.GetComponentsInChildren<BatteryMachineButton>(true);
        Assert.AreEqual(4, buttons.Length);
        var indices = new HashSet<int>();
        foreach (BatteryMachineButton button in buttons) {
            Assert.AreSame(machine, button.Machine);
            Assert.IsNotNull(button.GetComponent<ToggleButton>());
            Collider2D trigger = button.GetComponent<Collider2D>();
            Assert.IsNotNull(trigger);
            Assert.IsTrue(trigger.isTrigger);
            indices.Add(button.OfferIndex);
        }

        CollectionAssert.AreEquivalent(new[] { 0, 1, 2, 3 }, indices);
    }

    [Test]
    public void BatteryMachinePrefab_PlaceholderArtIsMeshOnly() {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(EconomyPrefabBaker.BatteryMachinePrefabPath);
        Assert.IsNotNull(prefab);

        Assert.IsEmpty(prefab.GetComponentsInChildren<SpriteRenderer>(true), "Placeholder art must be meshes, not images.");
        Transform body = prefab.transform.Find("Body_Placeholder");
        Assert.IsNotNull(body);
        Assert.IsNotNull(body.GetComponent<MeshFilter>().sharedMesh);
        Assert.IsNotNull(body.GetComponent<MeshRenderer>().sharedMaterial);
        foreach (MeshRenderer renderer in prefab.GetComponentsInChildren<MeshRenderer>(true)) {
            if (renderer.GetComponent<TMPro.TextMeshPro>() != null)
                continue;
            Assert.IsNull(renderer.sharedMaterial.mainTexture, $"'{renderer.name}' must be an untextured placeholder.");
        }
    }

    // ---------- Helpers ----------

    private static System.Func<float> Sequence(params float[] values) {
        int index = 0;
        return () => values[Mathf.Min(index++, values.Length - 1)];
    }

    private RobotLootSettings NewSettings(int min, int max, int bossMultiplier, float batteryChance) {
        RobotLootSettings settings = ScriptableObject.CreateInstance<RobotLootSettings>();
        settings.Configure(null, null, min, max, bossMultiplier, batteryChance);
        created.Add(settings);
        return settings;
    }

    private PlayerRunStats NewRunStats() {
        PlayerRunStats stats = ScriptableObject.CreateInstance<PlayerRunStats>();
        stats.Reset();
        created.Add(stats);
        return stats;
    }

    private static RobotStats NewPlayer(float maxEnergy) {
        return new RobotStats {
            MaxHealth = 100f,
            CurrentHealth = 100f,
            MaxEnergy = maxEnergy,
            CurrentEnergy = maxEnergy,
        };
    }

    private GearPickup NewGear(out Transform player) {
        var gearObject = new GameObject("Gear");
        created.Add(gearObject);
        GearPickup gear = gearObject.AddComponent<GearPickup>();
        gear.Configure(1, 2.5f, 0.35f, 9f, 0f);

        var playerObject = new GameObject("Player");
        created.Add(playerObject);
        player = playerObject.transform;
        gear.SetTarget(player);
        return gear;
    }

    private BatteryPickup NewBattery() {
        var batteryObject = new GameObject("Battery");
        created.Add(batteryObject);
        batteryObject.AddComponent<Rigidbody2D>();
        return batteryObject.AddComponent<BatteryPickup>();
    }
}
