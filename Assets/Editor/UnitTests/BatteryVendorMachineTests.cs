using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Battery vending machine: price per button, refusal without gears, the right Battery+N dropped in the hatch,
/// the level-only max energy given on pickup, and the baked prefab on the user's drawing.
/// </summary>
public class BatteryVendorMachineTests {
    private readonly List<Object> created = new List<Object>();

    private class DummyPlayerMovementController : PlayerMovementController {
        void Awake() { }
        void OnEnable() { }
        void Update() { }
    }

    [TearDown]
    public void TearDown() {
        foreach (Object item in created) {
            if (item != null)
                Object.DestroyImmediate(item);
        }

        created.Clear();
    }

    // ---------- Offers and purchase ----------

    [Test]
    public void DefaultOffers_AreTenToFortyForFiveToTwentyGears() {
        float[] energies = { 10f, 20f, 30f, 40f };
        int[] prices = { 5, 10, 15, 20 };
        Assert.AreEqual(energies.Length, BatteryMachine.DefaultOffers.Length);
        for (int i = 0; i < energies.Length; i++) {
            Assert.AreEqual(energies[i], BatteryMachine.DefaultOffers[i].Energy);
            Assert.AreEqual(prices[i], BatteryMachine.DefaultOffers[i].Price);
        }
    }

    [Test]
    public void EachButton_CostsItsOfferPrice() {
        BatteryOffer[] offers = BatteryMachinePrefabBaker.LoadOffers();
        for (int i = 0; i < offers.Length; i++) {
            BatteryMachine machine = NewMachine(out PlayerRunStats stats, out _);
            stats.AddGears(offers[i].Price + 3);

            Assert.AreEqual(BatteryPurchaseResult.Purchased, machine.TryPurchase(i), $"Button {i + 1}");
            Track(machine.LastBattery);
            Assert.AreEqual(3, stats.Gears, $"Button {i + 1} must cost {offers[i].Price} gears.");
            Assert.AreEqual(offers[i].Energy, machine.LastBattery.LevelMaxEnergyBonus);
        }
    }

    [Test]
    public void Purchase_RefusedWithoutEnoughGears_NothingSpentNothingDropped() {
        BatteryMachine machine = NewMachine(out PlayerRunStats stats, out _);
        stats.AddGears(BatteryMachine.DefaultOffers[3].Price - 1);
        int batteriesBefore = Object.FindObjectsByType<BatteryPickup>(FindObjectsSortMode.None).Length;

        Assert.AreEqual(BatteryPurchaseResult.NotEnoughGears, machine.TryPurchase(3));
        Assert.AreEqual(BatteryMachine.DefaultOffers[3].Price - 1, stats.Gears);
        Assert.IsNull(machine.LastBattery);
        Assert.AreEqual(batteriesBefore, Object.FindObjectsByType<BatteryPickup>(FindObjectsSortMode.None).Length);
    }

    [Test]
    public void Purchase_WithoutAnyGear_IsRefused() {
        BatteryMachine machine = NewMachine(out PlayerRunStats stats, out _);

        Assert.AreEqual(BatteryPurchaseResult.NotEnoughGears, machine.TryPurchase(0));
        Assert.AreEqual(0, stats.Gears);
        Assert.IsNull(machine.LastBattery);
    }

    [Test]
    public void Purchase_DropsTheButtonsBatteryPrefabInTheHatch() {
        string[] names = { "Battery+10", "Battery+20", "Battery+30", "Battery+40" };
        for (int i = 0; i < names.Length; i++) {
            BatteryMachine machine = NewMachine(out PlayerRunStats stats, out Transform hatch);
            stats.AddGears(100);

            Assert.AreEqual(BatteryPurchaseResult.Purchased, machine.TryPurchase(i));
            BatteryPickup battery = Track(machine.LastBattery);
            Assert.AreEqual(names[i], battery.name);
            Assert.AreEqual(hatch.position.x, battery.transform.position.x, 1e-4f);
            Assert.AreEqual(hatch.position.y, battery.transform.position.y, 1e-4f);
            Assert.Less(battery.transform.position.z, hatch.position.z, "The battery stands in front of the machine.");
            Assert.IsTrue(battery.IsParked, "The battery waits in the hatch.");
            Assert.AreEqual(RigidbodyType2D.Kinematic, battery.GetComponent<Rigidbody2D>().bodyType);
        }
    }

    [Test]
    public void Purchase_RefusedWhileABatteryWaitsInTheHatch() {
        BatteryMachine machine = NewMachine(out PlayerRunStats stats, out _);
        stats.AddGears(100);

        Assert.AreEqual(BatteryPurchaseResult.Purchased, machine.TryPurchase(0));
        Track(machine.LastBattery);
        Assert.AreEqual(BatteryPurchaseResult.HatchOccupied, machine.TryPurchase(1));
        Assert.AreEqual(100 - BatteryMachine.DefaultOffers[0].Price, stats.Gears);
    }

    [Test]
    public void Purchase_InvalidButtonOrMissingPrefab_IsRefused() {
        BatteryMachine machine = NewMachine(out PlayerRunStats stats, out _);
        stats.AddGears(100);
        Assert.AreEqual(BatteryPurchaseResult.InvalidOffer, machine.TryPurchase(4));
        Assert.AreEqual(BatteryPurchaseResult.InvalidOffer, machine.TryPurchase(-1));

        machine.SetOffers(new[] { new BatteryOffer(10f, 5) });
        Assert.AreEqual(BatteryPurchaseResult.InvalidOffer, machine.TryPurchase(0));
        Assert.AreEqual(100, stats.Gears);
    }

    [Test]
    public void Button_BuysItsOffer() {
        BatteryMachine machine = NewMachine(out PlayerRunStats stats, out _);
        stats.AddGears(100);
        var buttonObject = new GameObject("BuyButton_2");
        created.Add(buttonObject);
        buttonObject.AddComponent<ToggleButton>();
        BatteryMachineButton button = buttonObject.AddComponent<BatteryMachineButton>();
        button.Configure(machine, 1, null);

        Assert.AreEqual(BatteryPurchaseResult.Purchased, button.TryPress());
        Track(machine.LastBattery);
        Assert.AreEqual("Battery+20", machine.LastBattery.name);
        Assert.AreEqual(100 - BatteryMachine.DefaultOffers[1].Price, stats.Gears);
    }

    // ---------- Pickup ----------

    [Test]
    public void Pickup_GivesMaxEnergyForTheLevel_AndUsesTheBatteryUp() {
        PlayerRunStats stats = NewRunStats();
        RobotStats player = NewPlayer(out Transform hand, out Inventory inventory);
        player.CurrentEnergy = 60f;
        BatteryPickup battery = NewBonusBattery(30f, stats);

        Assert.IsTrue(battery.CanBeGrabbed(inventory));
        battery.OnGrab(hand);

        Assert.AreEqual(130f, player.MaxEnergy);
        Assert.AreEqual(90f, player.CurrentEnergy, "The bought energy is also filled.");
        Assert.AreEqual(30f, stats.LevelMaxEnergyBonus);
        Assert.IsTrue(battery == null, "The battery is used up on pickup.");
        Assert.IsFalse(inventory.HasItem(PickupType.Battery), "It never takes the battery slot.");
    }

    [Test]
    public void Pickup_WorksWhileCarryingAnotherBattery() {
        PlayerRunStats stats = NewRunStats();
        RobotStats player = NewPlayer(out Transform hand, out Inventory inventory);
        var stolen = new GameObject("RobotBattery");
        created.Add(stolen);
        inventory.SetItem(PickupType.Battery, stolen.AddComponent<BatteryPickup>());
        BatteryPickup battery = NewBonusBattery(10f, stats);

        Assert.IsTrue(battery.CanBeGrabbed(inventory));
        battery.OnGrab(hand);
        Assert.AreEqual(110f, player.MaxEnergy);
    }

    [Test]
    public void Pickup_BonusLastsTheLevel_AndIsClearedOnTheNextLevel() {
        PlayerRunStats stats = NewRunStats();
        RobotStats player = NewPlayer(out Transform hand, out _);
        NewBonusBattery(20f, stats).OnGrab(hand);
        Assert.AreEqual(120f, player.MaxEnergy);

        // Same level (capture then apply): the bonus stays.
        stats.Capture(player);
        Assert.AreEqual(100f, stats.MaxEnergy, "The run's base max energy never includes the level bonus.");
        RobotStats sameLevel = Stats(100f);
        stats.Apply(sameLevel, null, null);
        Assert.AreEqual(120f, sameLevel.MaxEnergy);

        // Level exit then next level: BeginLevel clears it.
        stats.Capture(sameLevel);
        stats.BeginLevel();
        RobotStats nextLevel = Stats(100f);
        stats.Apply(nextLevel, null, null);
        Assert.AreEqual(100f, nextLevel.MaxEnergy);
        Assert.AreEqual(0f, stats.LevelMaxEnergyBonus);
    }

    [Test]
    public void Pickup_BonusDoesNotTouchCubeMaxEnergyBonus() {
        PlayerRunStats stats = NewRunStats();
        RobotStats player = NewPlayer(out Transform hand, out _);
        stats.Capture(player);
        stats.MaxEnergyBonus = 15f;
        stats.Apply(player, null, null);
        Assert.AreEqual(115f, player.MaxEnergy);

        NewBonusBattery(20f, stats).OnGrab(hand);
        Assert.AreEqual(135f, player.MaxEnergy);

        stats.Capture(player);
        stats.BeginLevel();
        RobotStats next = Stats(100f);
        stats.Apply(next, null, null);
        Assert.AreEqual(115f, next.MaxEnergy, "The cube bonus lasts the whole run, the battery only one level.");
    }

    [Test]
    public void Pickup_PlainBattery_KeepsItsHealthBehavior() {
        RobotStats player = NewPlayer(out Transform hand, out Inventory inventory);
        player.CurrentHealth = 50f;
        var batteryObject = new GameObject("PlainBattery");
        created.Add(batteryObject);
        batteryObject.AddComponent<Rigidbody2D>();
        batteryObject.AddComponent<TargetJoint2D>();
        BatteryPickup battery = batteryObject.AddComponent<BatteryPickup>();
        battery.AssignInventory(inventory);

        battery.OnGrab(hand);

        Assert.AreEqual(60f, player.CurrentHealth);
        Assert.AreEqual(100f, player.MaxEnergy);
        Assert.IsTrue(battery != null);
        Assert.AreSame(battery, inventory.GetItem(PickupType.Battery));
    }

    [Test]
    public void FullFlow_BuyThenPickUp_GivesTheButtonsEnergy() {
        BatteryMachine machine = NewMachine(out PlayerRunStats stats, out _);
        RobotStats player = NewPlayer(out Transform hand, out _);
        stats.AddGears(BatteryMachine.DefaultOffers[3].Price);

        Assert.AreEqual(BatteryPurchaseResult.Purchased, machine.TryPurchase(3));
        BatteryPickup battery = Track(machine.LastBattery);
        battery.OnGrab(hand);

        Assert.AreEqual(140f, player.MaxEnergy);
        Assert.AreEqual(0, stats.Gears);
        Assert.IsTrue(machine.LastBattery == null, "The hatch is free again.");
    }

    // ---------- Baked prefab ----------

    [Test]
    public void Prefab_UsesTheDrawingAndHasFourWiredButtons() {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BatteryMachinePrefabBaker.PrefabPath);
        Assert.IsNotNull(prefab, "Run Cowboya/Economy/Bake Battery Machine.");
        BatteryMachine machine = prefab.GetComponent<BatteryMachine>();
        Assert.IsNotNull(machine);

        Material body = prefab.GetComponent<MeshRenderer>().sharedMaterial;
        Assert.IsNotNull(body);
        Texture art = body.HasProperty("_BaseMap") ? body.GetTexture("_BaseMap") : body.GetTexture("_MainTex");
        Assert.AreEqual(BatteryMachinePrefabBaker.DrawingPath, AssetDatabase.GetAssetPath(art));
        foreach (SpriteRenderer sprite in prefab.GetComponentsInChildren<SpriteRenderer>(true))
            StringAssert.StartsWith(BatteryMachine.ShowcasePrefix, sprite.transform.parent.name, "Only the showcase batteries besides the drawing.");
        Assert.IsNull(prefab.GetComponent<WarpMeshXYSkew>(), "Static like the rest machine.");
        Assert.IsEmpty(prefab.GetComponentsInChildren<WarpSurfaceFollower>(true));

        Assert.AreEqual(4, machine.OfferCount);
        for (int i = 0; i < 4; i++)
            Assert.AreEqual($"Battery+{(i + 1) * 10}", machine.GetOffer(i).Prefab != null ? machine.GetOffer(i).Prefab.name : null);

        BatteryMachineButton[] buttons = prefab.GetComponentsInChildren<BatteryMachineButton>(true);
        Assert.AreEqual(4, buttons.Length, "Only the 4 drawn buttons; the showcase batteries are decoration.");
        CollectionAssert.AreEquivalent(new[] { 0, 1, 2, 3 }, buttons.Select(b => b.OfferIndex).ToArray());
        foreach (BatteryMachineButton button in buttons) {
            StringAssert.StartsWith(BatteryMachine.ButtonPrefix, button.name);
            Assert.AreSame(machine, button.Machine);
            Assert.IsNotNull(button.GetComponent<ToggleButton>());
            Collider2D hit = button.GetComponent<Collider2D>();
            Assert.IsNotNull(hit);
            Assert.IsTrue(hit.isTrigger);
            Assert.IsNotNull(button.transform.Find(BatteryMachine.GrabZoneName));
            Assert.IsNotNull(button.FeedbackRenderer);
            Assert.IsFalse(button.FeedbackRenderer.enabled, "The button zones are invisible until pressed.");
            Assert.IsNull(button.FeedbackRenderer.sharedMaterial.mainTexture);
        }

        Assert.IsNotNull(machine.Hatch);
    }

    [Test]
    public void Prefab_ButtonsAreLaidOutLikeTheDrawing() {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BatteryMachinePrefabBaker.PrefabPath);
        Assert.IsNotNull(prefab);
        Vector3 b1 = prefab.transform.Find(BatteryMachine.ButtonPrefix + 1).position;
        Vector3 b2 = prefab.transform.Find(BatteryMachine.ButtonPrefix + 2).position;
        Vector3 b3 = prefab.transform.Find(BatteryMachine.ButtonPrefix + 3).position;
        Vector3 b4 = prefab.transform.Find(BatteryMachine.ButtonPrefix + 4).position;
        Vector3 hatch = prefab.GetComponent<BatteryMachine>().Hatch.position;

        Assert.Less(b1.x, b2.x, "1 left of 2");
        Assert.Greater(b1.y, b3.y, "1 above 3");
        Assert.Less(b3.x, b4.x, "3 left of 4");
        Assert.Less(hatch.y, b3.y, "Hatch below the buttons");
        Assert.Less(hatch.x, b1.x, "Hatch on the left");
    }

    [Test]
    public void Prefab_ShowcaseShowsTheFourBatteriesInTheWindow() {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BatteryMachinePrefabBaker.PrefabPath);
        Assert.IsNotNull(prefab);
        BatteryMachine machine = prefab.GetComponent<BatteryMachine>();
        Transform button1 = prefab.transform.Find(BatteryMachine.ButtonPrefix + 1);
        var heights = new float[4];
        var positions = new Vector3[4];
        for (int i = 0; i < 4; i++) {
            Transform showcase = prefab.transform.Find(BatteryMachine.ShowcasePrefix + (i + 1));
            Assert.IsNotNull(showcase, $"Showcase battery {i + 1}");
            AssertDecorativeShowcase(showcase);

            SpriteRenderer art = showcase.Find(BatteryMachine.ShowcaseArtName).GetComponent<SpriteRenderer>();
            Assert.IsNotNull(art);
            Assert.IsTrue(art.enabled);
            Assert.AreEqual(0, art.gameObject.layer, "Rendered by the game camera.");
            SpriteRenderer source = machine.GetOffer(i).Prefab.GetComponentInChildren<SpriteRenderer>(true);
            Assert.AreSame(source.sprite, art.sprite, "The user's Battery+N drawing.");
            Assert.Less(art.transform.position.z, prefab.transform.position.z, "In front of the machine drawing.");
            Assert.Less(art.transform.position.x, button1.position.x, "In the window, left of the buttons.");
            Assert.Greater(art.transform.position.y, machine.Hatch.position.y, "Above the hatch.");
            heights[i] = art.bounds.size.y;
            positions[i] = showcase.position;
        }

        Assert.Less(positions[0].x, positions[1].x, "+10 left of +20");
        Assert.Greater(positions[0].y, positions[2].y, "+10 above +30");
        Assert.Less(positions[2].x, positions[3].x, "+30 left of +40");
        Assert.LessOrEqual(heights[0], heights[3] + 0.0001f, "+10 not bigger than +40");
    }

    /// <summary>
    /// Playtest 2026-12-03 (A_Corriger 13): a grab near the machine lit the showcase batteries too. Re-running the
    /// layout, even over an interactive showcase of an earlier bake, leaves only the 4 drawn buttons pressable and
    /// lit; the showcase batteries are pure decoration.
    /// </summary>
    [Test]
    public void Layout_OnlyTheFourButtonsLight_ShowcaseBatteriesAreDecoration() {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BatteryMachinePrefabBaker.PrefabPath);
        Assert.IsNotNull(prefab);
        GameObject instance = Object.Instantiate(prefab);
        created.Add(instance);
        BatteryMachinePrefabBaker.RebuildProBuilderMesh(instance);
        BatteryMachine machine = instance.GetComponent<BatteryMachine>();

        // An earlier layout made the showcase pressable/grabbable with a feedback quad.
        Transform oldShowcase = instance.transform.Find(BatteryMachine.ShowcasePrefix + 1);
        Assert.IsNotNull(oldShowcase);
        oldShowcase.gameObject.AddComponent<BoxCollider2D>().isTrigger = true;
        oldShowcase.gameObject.AddComponent<ToggleButton>();
        var grabZone = new GameObject(BatteryMachine.GrabZoneName);
        grabZone.transform.SetParent(oldShowcase, false);
        grabZone.AddComponent<BoxCollider2D>();

        Assert.IsTrue(machine.TryBuildLayout(logFailures: true));

        BatteryMachineButton[] buttons = instance.GetComponentsInChildren<BatteryMachineButton>(true);
        CollectionAssert.AreEquivalent(
            new[] { "BuyButton_1", "BuyButton_2", "BuyButton_3", "BuyButton_4" },
            buttons.Select(b => b.name).ToArray(),
            "Only the drawn buttons 1-4 react (and light) on a grab or a hit.");
        foreach (IGrabbable grabbable in instance.GetComponentsInChildren<IGrabbable>(true))
            StringAssert.StartsWith(BatteryMachine.ButtonPrefix, ((Component)grabbable).name);
        for (int i = 0; i < 4; i++)
            AssertDecorativeShowcase(instance.transform.Find(BatteryMachine.ShowcasePrefix + (i + 1)));
    }

    private static void AssertDecorativeShowcase(Transform showcase) {
        Assert.IsNotNull(showcase);
        Assert.IsEmpty(showcase.GetComponentsInChildren<Collider2D>(true), $"{showcase.name}: not hit nor grabbed.");
        Assert.IsEmpty(showcase.GetComponentsInChildren<ToggleButton>(true), $"{showcase.name}: not a button.");
        Assert.IsEmpty(showcase.GetComponentsInChildren<IGrabbable>(true), $"{showcase.name}: not grabbable.");
        Assert.IsEmpty(showcase.GetComponentsInChildren<BatteryMachineButton>(true), $"{showcase.name}: does not buy.");
        Assert.IsNull(showcase.Find(BatteryMachine.FeedbackName), $"{showcase.name}: no flash quad.");
        Assert.IsTrue(BatteryMachine.IsDecorativeShowcase(showcase));
        Renderer[] renderers = showcase.GetComponentsInChildren<Renderer>(true);
        Assert.AreEqual(1, renderers.Length, $"{showcase.name}: only the battery drawing.");
        Assert.IsInstanceOf<SpriteRenderer>(renderers[0]);
    }

    [Test]
    public void PlaceholderMaterials_AreGone() {
        Assert.IsFalse(AssetDatabase.IsValidFolder(BatteryMachinePrefabBaker.OldPlaceholderFolder));
    }

    [Test]
    public void RestRoom_HasTheMachine_OtherRoomsDoNot() {
        Assert.AreEqual("Assets/Resources/Prefabs/Map/ROOM_resting.prefab", BatteryMachinePrefabBaker.RoomPath);
        GameObject room = AssetDatabase.LoadAssetAtPath<GameObject>(BatteryMachinePrefabBaker.RoomPath);
        Assert.IsNotNull(room);
        BatteryMachine[] machines = room.GetComponentsInChildren<BatteryMachine>(true);
        Assert.AreEqual(1, machines.Length, "One battery machine in the rest room.");
        BatteryMachine machine = machines[0];
        Assert.AreEqual(0, machine.gameObject.layer, "Visible layer (Default).");
        Assert.IsNull(machine.GetComponent<WarpMeshXYSkew>(), "Static like the rest machine: stays next to it in game.");
        Assert.AreEqual(4, machine.GetComponentsInChildren<BatteryMachineButton>(true).Length, "Only the drawn buttons 1-4.");
        for (int i = 0; i < 4; i++)
            Assert.IsTrue(BatteryMachine.IsDecorativeShowcase(machine.transform.Find(BatteryMachine.ShowcasePrefix + (i + 1))),
                "The room's showcase batteries are decoration (no light on grab).");

        foreach (string formerRoom in BatteryMachinePrefabBaker.FormerRoomPaths) {
            GameObject other = AssetDatabase.LoadAssetAtPath<GameObject>(formerRoom);
            Assert.IsEmpty(other.GetComponentsInChildren<BatteryMachine>(true), $"{formerRoom} no longer has it.");
        }
    }

    // ---------- Helpers ----------

    private BatteryMachine NewMachine(out PlayerRunStats stats, out Transform hatch) {
        var go = new GameObject("BatteryMachine");
        created.Add(go);
        BatteryMachine machine = go.AddComponent<BatteryMachine>();
        machine.SetOffers(BatteryMachinePrefabBaker.LoadOffers());
        hatch = new GameObject("Hatch").transform;
        hatch.SetParent(go.transform, false);
        hatch.position = new Vector3(3f, -1f, 0.5f);
        machine.Configure(hatch, null);
        stats = NewRunStats();
        machine.SetRunStatsOverride(stats);
        return machine;
    }

    private BatteryPickup Track(BatteryPickup battery) {
        Assert.IsNotNull(battery);
        created.Add(battery.gameObject);
        return battery;
    }

    private BatteryPickup NewBonusBattery(float energy, PlayerRunStats stats) {
        var batteryObject = new GameObject("BonusBattery");
        created.Add(batteryObject);
        batteryObject.AddComponent<Rigidbody2D>();
        batteryObject.AddComponent<TargetJoint2D>();
        BatteryPickup battery = batteryObject.AddComponent<BatteryPickup>();
        battery.ConfigureLevelEnergyBonus(energy, true, stats);
        return battery;
    }

    private RobotStats NewPlayer(out Transform hand, out Inventory inventory) {
        var playerObject = new GameObject("Player");
        created.Add(playerObject);
        playerObject.AddComponent<EnergyBot>();
        playerObject.AddComponent<HealthBot>();
        RobotStateController state = playerObject.AddComponent<RobotStateController>();
        state.Stats = Stats(100f);
        playerObject.AddComponent<Rigidbody2D>();
        inventory = playerObject.AddComponent<Inventory>();
        playerObject.AddComponent<DummyPlayerMovementController>();

        hand = new GameObject("Hand").transform;
        hand.SetParent(playerObject.transform);
        return state.Stats;
    }

    private PlayerRunStats NewRunStats() {
        PlayerRunStats stats = ScriptableObject.CreateInstance<PlayerRunStats>();
        stats.Reset();
        created.Add(stats);
        return stats;
    }

    private static RobotStats Stats(float maxEnergy) {
        return new RobotStats {
            MaxHealth = 100f,
            CurrentHealth = 100f,
            MaxEnergy = maxEnergy,
            CurrentEnergy = maxEnergy,
        };
    }
}
