using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public class ColorCubeMachineTests {
    private readonly List<GameObject> created = new List<GameObject>();

    [TearDown]
    public void TearDown() {
        foreach (GameObject go in created) {
            if (go != null) {
                Object.DestroyImmediate(go);
            }
        }

        created.Clear();
    }

    // ---- Run state ----

    [Test]
    public void Progress_StoresColoredCubeFromFreeCubes() {
        LaboratoryProgress progress = ProgressWithColorRoom(LaboratoryCubeType.AttackDamage, 2);

        Assert.IsTrue(progress.TryStoreColorMachineCube(LaboratoryCubeType.AttackDamage));

        Assert.AreEqual(1, progress.GetColorMachineCount(LaboratoryCubeType.AttackDamage));
        Assert.AreEqual(1, progress.GetLaboratoryFreeCubeCount(LaboratoryCubeType.AttackDamage));
        Assert.AreEqual(1, progress.ColorMachineTotal);
    }

    [Test]
    public void Progress_RefusesWhiteCubesAndMissingFreeCubes() {
        LaboratoryProgress progress = ProgressWithColorRoom(LaboratoryCubeType.MaxHealth, 1);

        Assert.IsFalse(progress.TryStoreColorMachineCube(LaboratoryCubeType.White));
        Assert.IsFalse(progress.TryStoreColorMachineCube(LaboratoryCubeType.MaxEnergy), "No free energy cube.");
        Assert.AreEqual(0, progress.ColorMachineTotal);
    }

    [Test]
    public void Progress_RefusesWhileTheRoomIsLocked() {
        var progress = new LaboratoryProgress();
        Assert.IsTrue(progress.TryStoreIncomingCube(LaboratoryCubeType.MaxEnergy));
        Assert.IsTrue(progress.TryBeginVisit(1));

        Assert.IsFalse(progress.TryStoreColorMachineCube(LaboratoryCubeType.MaxEnergy));
        Assert.AreEqual(1, progress.GetLaboratoryFreeCubeCount(LaboratoryCubeType.MaxEnergy));
    }

    [Test]
    public void Progress_SlotIsCappedAt99() {
        LaboratoryProgress progress = ProgressWithColorRoom(LaboratoryCubeType.MaxEnergy, 100);
        for (int i = 0; i < LaboratoryProgress.ColorMachineSlotCapacity; i++) {
            Assert.IsTrue(progress.TryStoreColorMachineCube(LaboratoryCubeType.MaxEnergy));
        }

        Assert.IsFalse(progress.TryStoreColorMachineCube(LaboratoryCubeType.MaxEnergy));
        Assert.AreEqual(99, progress.GetColorMachineCount(LaboratoryCubeType.MaxEnergy));
        Assert.AreEqual(1, progress.GetLaboratoryFreeCubeCount(LaboratoryCubeType.MaxEnergy));
    }

    [Test]
    public void Progress_CountsSurviveVisitsAndResetClearsThem() {
        LaboratoryProgress progress = ProgressWithColorRoom(LaboratoryCubeType.EnergyRecharge, 1);
        Assert.IsTrue(progress.TryStoreColorMachineCube(LaboratoryCubeType.EnergyRecharge));
        Assert.IsTrue(progress.TryFinalizeVisit());
        Assert.IsTrue(progress.TryBeginVisit(10));

        Assert.AreEqual(1, progress.GetColorMachineCount(LaboratoryCubeType.EnergyRecharge));

        progress.Reset();
        Assert.AreEqual(0, progress.ColorMachineTotal);
    }

    [Test]
    public void Progress_TakeRemovesOneStoredCube() {
        LaboratoryProgress progress = ProgressWithColorRoom(LaboratoryCubeType.MaxHealth, 1);
        Assert.IsTrue(progress.TryStoreColorMachineCube(LaboratoryCubeType.MaxHealth));

        Assert.IsTrue(progress.TryTakeColorMachineCube(LaboratoryCubeType.MaxHealth));
        Assert.IsFalse(progress.TryTakeColorMachineCube(LaboratoryCubeType.MaxHealth));
        Assert.AreEqual(0, progress.ColorMachineTotal);
    }

    [Test]
    public void Progress_OldDataLoadsWithEmptyMachine() {
        var progress = JsonUtility.FromJson<LaboratoryProgress>("{\"schemaVersion\":4,\"unlockedExtraRoomCount\":1}");

        Assert.AreEqual(LaboratoryProgress.CurrentSchemaVersion, progress.SchemaVersion);
        Assert.AreEqual(0, progress.ColorMachineTotal);
    }

    [Test]
    public void Progress_SerializedCountsAreClamped() {
        var progress = JsonUtility.FromJson<LaboratoryProgress>(
            "{\"schemaVersion\":5,\"colorMachineCounts\":[4,150,-3,2,1]}");

        Assert.AreEqual(0, progress.GetColorMachineCount(LaboratoryCubeType.White));
        Assert.AreEqual(99, progress.GetColorMachineCount(LaboratoryCubeType.MaxHealth));
        Assert.AreEqual(0, progress.GetColorMachineCount(LaboratoryCubeType.MaxEnergy));
        Assert.AreEqual(2, progress.GetColorMachineCount(LaboratoryCubeType.EnergyRecharge));
    }

    // ---- Slot ----

    [Test]
    public void Slot_AcceptsLooseCubeOfItsColor() {
        LaboratoryProgress progress = ProgressWithColorRoom(LaboratoryCubeType.MaxEnergy, 1);
        DigitCounterDisplay display = CreateDisplay();
        ColorCubeSlot slot = CreateSlot(LaboratoryCubeType.MaxEnergy, display);
        CubePickup cube = CreateColoredCube(CubeUpgradeType.MaxEnergy);

        Assert.IsTrue(slot.TryAccept(cube, progress));

        Assert.IsTrue(cube == null, "The stored cube is removed.");
        Assert.AreEqual(1, progress.GetColorMachineCount(LaboratoryCubeType.MaxEnergy));
        Assert.AreEqual(1, display.Value);
    }

    [Test]
    public void Slot_IgnoresOtherColors() {
        LaboratoryProgress progress = ProgressWithColorRoom(LaboratoryCubeType.AttackDamage, 1);
        ColorCubeSlot slot = CreateSlot(LaboratoryCubeType.MaxEnergy, null);
        CubePickup cube = CreateColoredCube(CubeUpgradeType.AttackDamage);
        CubePickup white = CreateCube("WhiteCube");

        Assert.IsFalse(slot.TryAccept(cube, progress));
        Assert.IsFalse(slot.TryAccept(white, progress));

        Assert.IsTrue(cube != null && white != null, "Ignored cubes stay in place.");
        Assert.AreEqual(0, progress.ColorMachineTotal);
        Assert.AreEqual(1, progress.GetLaboratoryFreeCubeCount(LaboratoryCubeType.AttackDamage));
    }

    [Test]
    public void Slot_RefusesWithoutRunState() {
        ColorCubeSlot slot = CreateSlot(LaboratoryCubeType.MaxHealth, null);
        CubePickup cube = CreateColoredCube(CubeUpgradeType.MaxHealth);

        Assert.IsFalse(slot.TryAccept(cube, null));
        Assert.IsTrue(cube != null);
    }

    // ---- Screens ----

    [Test]
    public void Display_ShowsTwoDigitsAndHidesLeadingZero() {
        DigitCounterDisplay display = CreateDisplay();

        display.SetValue(7);
        Assert.IsFalse(display.TensRenderer.enabled);
        Assert.AreEqual(display.GetDigitSprite(7), display.UnitsRenderer.sprite);

        display.SetValue(42);
        Assert.IsTrue(display.TensRenderer.enabled);
        Assert.AreEqual(display.GetDigitSprite(4), display.TensRenderer.sprite);
        Assert.AreEqual(display.GetDigitSprite(2), display.UnitsRenderer.sprite);

        display.SetValue(250);
        Assert.AreEqual(99, display.Value);
    }

    [Test]
    public void Display_LoadsTheTenDigitSprites() {
        DigitCounterDisplay display = CreateDisplay();
        for (int digit = 0; digit <= 9; digit++) {
            Assert.IsNotNull(display.GetDigitSprite(digit), $"Digit {digit}");
        }
    }

    [Test]
    public void Machine_RefreshesScreensFromRunState() {
        LaboratoryProgress progress = ProgressWithColorRoom(LaboratoryCubeType.MaxHealth, 3);
        Assert.IsTrue(progress.TryStoreColorMachineCube(LaboratoryCubeType.MaxHealth));
        Assert.IsTrue(progress.TryStoreColorMachineCube(LaboratoryCubeType.MaxHealth));

        var root = new GameObject("UpgradeStatsMachine");
        created.Add(root);
        DigitCounterDisplay display = CreateDisplay();
        ColorCubeSlot slot = CreateSlot(LaboratoryCubeType.MaxHealth, display);
        slot.transform.SetParent(root.transform, false);
        ColorCubeMachine machine = root.AddComponent<ColorCubeMachine>();
        typeof(ColorCubeMachine)
            .GetField("slots", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(machine, new[] { slot });

        machine.UseProgress(progress);

        Assert.AreEqual(2, display.Value);
    }

    [Test]
    public void Room_DisablesLegacyIntakeWhenMachineIsAuthored() {
        var roomObject = new GameObject("Room_ColorCubes");
        created.Add(roomObject);
        var intake = new GameObject("CubeIntake");
        intake.transform.SetParent(roomObject.transform, false);
        intake.AddComponent<BoxCollider2D>();
        intake.AddComponent<LaboratoryCubeMachine>().Configure(LaboratoryCubeMachineKind.ColorCubeUpgrade);
        LaboratoryRoom room = roomObject.AddComponent<LaboratoryRoom>();

        Assert.IsFalse(room.DisableLegacyColorIntakesWhenMachineIsAuthored());
        Assert.IsTrue(intake.activeSelf);

        var machine = new GameObject("UpgradeStatsMachine");
        machine.transform.SetParent(roomObject.transform, false);
        machine.AddComponent<ColorCubeMachine>();

        Assert.IsTrue(room.DisableLegacyColorIntakesWhenMachineIsAuthored());
        Assert.IsFalse(intake.activeSelf);
    }

    // ---- Chutes ----

    [Test]
    public void Chute_RolesSplitWhiteAndColoredCubes() {
        LaboratoryCollectedCubeSpawner spawnRoom = CreateSpawner("SpawnRoomChute", LaboratoryCubeSpawnerRole.SpawnRoom);
        LaboratoryCollectedCubeSpawner colorRoom = CreateSpawner("ColorRoomChute", LaboratoryCubeSpawnerRole.ColorRoom);

        Assert.IsTrue(spawnRoom.Presents(LaboratoryCubeType.White, colorRoomChuteActive: true));
        Assert.IsFalse(spawnRoom.Presents(LaboratoryCubeType.MaxHealth, colorRoomChuteActive: true));
        Assert.IsTrue(spawnRoom.Presents(LaboratoryCubeType.MaxHealth, colorRoomChuteActive: false));
        Assert.IsFalse(colorRoom.Presents(LaboratoryCubeType.White, colorRoomChuteActive: true));
        Assert.IsTrue(colorRoom.Presents(LaboratoryCubeType.AttackDamage, colorRoomChuteActive: true));
    }

    [Test]
    public void Chute_ColoredCubesGoToTheColorRoomChuteWhenItIsActive() {
        var progress = new LaboratoryProgress();
        Assert.IsTrue(progress.TryStoreIncomingCube(LaboratoryCubeType.White, 3));
        Assert.IsTrue(progress.TryStoreIncomingCube(LaboratoryCubeType.MaxEnergy, 2));
        Assert.IsTrue(progress.TryBeginVisit(1));
        LaboratoryCollectedCubeSpawner spawnRoom = CreateSpawner("SpawnRoomChute", LaboratoryCubeSpawnerRole.SpawnRoom);
        LaboratoryCollectedCubeSpawner colorRoom = CreateSpawner("ColorRoomChute", LaboratoryCubeSpawnerRole.ColorRoom);

        Assert.IsTrue(spawnRoom.InitializeForVisit(progress, 1));
        Assert.IsTrue(colorRoom.InitializeForVisit(progress, 1));

        Assert.AreEqual(3, spawnRoom.SnapshotCubeCount, "White cubes only.");
        Assert.AreEqual(2, colorRoom.SnapshotCubeCount, "Colored cubes only.");
    }

    [Test]
    public void Chute_SpawnRoomDropsEverythingWithoutColorRoomChute() {
        var progress = new LaboratoryProgress();
        Assert.IsTrue(progress.TryStoreIncomingCube(LaboratoryCubeType.White, 3));
        Assert.IsTrue(progress.TryStoreIncomingCube(LaboratoryCubeType.MaxEnergy, 2));
        Assert.IsTrue(progress.TryBeginVisit(1));
        LaboratoryCollectedCubeSpawner spawnRoom = CreateSpawner("SpawnRoomChute", LaboratoryCubeSpawnerRole.SpawnRoom);

        Assert.IsTrue(spawnRoom.InitializeForVisit(progress, 1));

        Assert.AreEqual(5, spawnRoom.SnapshotCubeCount);
    }

    [Test]
    public void ColorRoomPrefab_HasAColorChute() {
        GameObject prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Resources/Prefabs/Map/ROOM_Laboratory_2.prefab");
        Assert.IsNotNull(prefab);

        bool found = false;
        foreach (LaboratoryCollectedCubeSpawner spawner in prefab.GetComponentsInChildren<LaboratoryCollectedCubeSpawner>(true)) {
            found |= spawner.Role == LaboratoryCubeSpawnerRole.ColorRoom;
        }

        Assert.IsTrue(found, "ROOM_Laboratory_2 needs a chute with the Color Room role.");
    }

    // ---- Test seeder ----

    [Test]
    public void Seeder_UnlocksColorRoomAndAddsTwoCubesPerColor() {
        var go = new GameObject("LabTestCubeSeeder");
        created.Add(go);
        LaboratoryTestCubeSeeder seeder = go.AddComponent<LaboratoryTestCubeSeeder>();
        var progress = new LaboratoryProgress();

        Assert.IsTrue(seeder.Seed(progress));
        Assert.IsTrue(progress.TryBeginVisit(1));

        Assert.IsTrue(progress.IsRoomUnlocked(LaboratoryRoomId.ColorCubes));
        Assert.IsFalse(progress.IsRoomUnlocked(LaboratoryRoomId.Stats));
        foreach (LaboratoryCubeType type in ColorCubeMachine.SlotOrder) {
            Assert.AreEqual(2, progress.GetLaboratoryFreeCubeCount(type), type.ToString());
        }
        Assert.AreEqual(3, progress.GetLaboratoryFreeCubeCount(LaboratoryCubeType.White), "White cubes for the white-cube machine.");
        Assert.IsTrue(progress.TryStoreColorMachineCube(LaboratoryCubeType.MaxHealth), "Seeded cubes feed the machine.");
    }

    [Test]
    public void Seeder_CanUnlockEveryRoomUpToTheUpgradesRoom() {
        var go = new GameObject("LabTestCubeSeeder");
        created.Add(go);
        LaboratoryTestCubeSeeder seeder = go.AddComponent<LaboratoryTestCubeSeeder>();
        seeder.Configure(colorRoom: true, statsRoom: false, visited: true, cubesPerColor: 0, white: 0, upgradesRoom: true);
        var progress = new LaboratoryProgress();

        Assert.IsTrue(seeder.Seed(progress));
        Assert.IsTrue(progress.TryBeginVisit(1));

        Assert.IsTrue(progress.IsRoomUnlocked(LaboratoryRoomId.ColorCubes));
        Assert.IsTrue(progress.IsRoomUnlocked(LaboratoryRoomId.Stats));
        Assert.IsTrue(progress.IsRoomUnlocked(LaboratoryRoomId.Upgrades), "Room of the modification machine.");
    }

    [Test]
    public void Seeder_DoesNothingOnceTheVisitStarted() {
        var go = new GameObject("LabTestCubeSeeder");
        created.Add(go);
        LaboratoryTestCubeSeeder seeder = go.AddComponent<LaboratoryTestCubeSeeder>();
        var progress = new LaboratoryProgress();
        Assert.IsTrue(progress.TryBeginVisit(1));

        UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("already started"));
        Assert.IsFalse(seeder.Seed(progress));
        Assert.IsFalse(progress.IsRoomUnlocked(LaboratoryRoomId.ColorCubes));
    }

    // ---- Lever ----

    [Test]
    public void Lever_PullFollowsTheHandAndFiresOncePerPull() {
        UpgradeMachineLever lever = CreateLever(null, null);
        int fired = 0;
        lever.PulledDown += () => fired++;
        var hand = new GameObject("Hand");
        created.Add(hand);

        hand.transform.position = new Vector3(0f, 0.3f, 0f); // Hold parent, offset from the grab anchor.
        lever.OnGrab(hand.transform);
        lever.OnAttract(Vector2.zero); // First report = reference: no jump.
        Assert.AreEqual(0f, lever.Pull, 0.001f);
        lever.OnAttract(new Vector2(0f, -0.5f));
        Assert.AreEqual(0.5f, lever.Pull, 0.001f);
        Assert.AreEqual(0, fired);

        lever.OnAttract(new Vector2(0f, -1.5f));
        Assert.AreEqual(1f, lever.Pull, 0.001f, "Clamped at the bottom.");
        lever.OnAttract(new Vector2(0f, -0.95f));
        lever.OnAttract(new Vector2(0f, -1f));
        Assert.AreEqual(1, fired, "Fires once until the lever goes back up.");

        lever.OnRelease(Vector2.zero);
        lever.SetPull(0.1f);
        lever.SetPull(1f);
        Assert.AreEqual(2, fired);
    }

    [Test]
    public void Lever_AimDriven_ShortAimMovementPullsItDown_HandReportsIgnored() {
        UpgradeMachineLever lever = CreateLever(null, null);
        int fired = 0;
        lever.PulledDown += () => fired++;

        lever.OnGrab(lever.transform);
        lever.DriveFromAim(new Vector2(0f, 0f)); // Reference: no jump.
        Assert.AreEqual(0f, lever.Pull, 0.001f);

        // The hand cannot go lower (the player stands): its reports no longer drive the lever.
        lever.OnAttract(new Vector2(0f, 0f));
        lever.OnAttract(new Vector2(0f, 0f));

        lever.DriveFromAim(new Vector2(0f, -0.5f)); // Half the pull distance is a full pull with the aim gain.
        Assert.AreEqual(1f, lever.Pull, 0.001f);
        Assert.AreEqual(1, fired);

        lever.OnRelease(Vector2.zero);
        Assert.IsFalse(lever.IsHeld);
    }

    [Test]
    public void Lever_FlipsTheArtAroundThePivot() {
        var body = new GameObject("Body");
        created.Add(body);
        body.transform.rotation = Quaternion.Euler(-90f, 0f, 0f); // Like the machine mesh.
        var handle = new GameObject("Handle");
        handle.transform.SetParent(body.transform, false);
        var pivot = new GameObject("LeverPivot");
        pivot.transform.SetParent(body.transform, false);
        pivot.transform.position = new Vector3(2f, 3f, 0f);
        UpgradeMachineLever lever = CreateLever(handle.transform, pivot.transform);

        Vector3 pivotInHandle = handle.transform.InverseTransformPoint(pivot.transform.position);
        Vector3 knobInHandle = handle.transform.InverseTransformPoint(new Vector3(2f, 3.5f, 0f));

        lever.SetPull(1f);

        AssertVector(pivot.transform.position, handle.transform.TransformPoint(pivotInHandle), "The pivot stays fixed.");
        AssertVector(new Vector3(2f, 2.5f, 0f), handle.transform.TransformPoint(knobInHandle), "The knob ends below the pivot.");

        lever.SetPull(0f);
        AssertVector(new Vector3(2f, 3.5f, 0f), handle.transform.TransformPoint(knobInHandle), "Back up.");
    }

    // ---- Head link ----

    [Test]
    public void HeadLink_ConnectsNearAndDisconnectsFar() {
        UpgradeMachineHeadLink link = CreateLink(out Transform playerHead);

        playerHead.position = new Vector3(0.3f, 0f, 0f);
        link.UpdateConnection();
        Assert.IsTrue(link.IsConnected);

        playerHead.position = new Vector3(1.5f, 0f, 0f);
        link.UpdateConnection();
        Assert.IsTrue(link.IsConnected, "Stays connected under the max distance.");

        playerHead.position = new Vector3(2.5f, 0f, 0f);
        link.UpdateConnection();
        Assert.IsFalse(link.IsConnected, "Auto disconnect past the max distance.");
    }

    [Test]
    public void HeadLink_AfterDetachThePlayerMustMoveAwayFirst() {
        UpgradeMachineHeadLink link = CreateLink(out Transform playerHead);
        playerHead.position = new Vector3(0.2f, 0f, 0f);
        link.UpdateConnection();

        link.Detach();
        link.UpdateConnection();
        Assert.IsFalse(link.IsConnected);

        playerHead.position = new Vector3(1f, 0f, 0f);
        link.UpdateConnection();
        playerHead.position = new Vector3(0.2f, 0f, 0f);
        link.UpdateConnection();
        Assert.IsTrue(link.IsConnected);
    }

    // ---- Grabbable head and tube ----

    [Test]
    public void Head_FollowsTheHandWithinTheMaxDistance() {
        HeadRig rig = CreateHeadRig();

        rig.Head.OnGrab(null);
        rig.Head.OnAttract(new Vector2(1.5f, 0.5f));
        rig.Head.Step(0.02f);
        AssertVector(new Vector3(1.5f, 0.5f, 0f), rig.Head.transform.position, "Follows the hand.");
        AssertVector(new Vector3(1.5f, 0.5f, 0f), rig.HeadArt.position, "The head art moves with it.");

        rig.Head.OnAttract(new Vector2(5f, 0f));
        rig.Head.Step(0.02f);
        // The mouth stays inside max distance (2) minus the reach margin (0.4) around the anchor.
        Assert.AreEqual(1.6f, ((Vector2)rig.Head.Mouth.position).magnitude, 0.001f, "Mouth clamped to the reach.");
        Assert.Greater(rig.Head.transform.position.x, 1.5f, "Pulled toward the hand.");
    }

    [Test]
    public void Head_PlugHoldsInsteadOfBreakingOnTheNextFrame() {
        HeadRig rig = CreateHeadRig();
        // Player head right at the edge: the plug point (head + 0.45 up) is just inside the max distance.
        rig.PlayerHead.position = new Vector3(1.2f, 0.7f, 0f);

        rig.Head.OnGrab(null);
        rig.Head.OnAttract(new Vector2(1.2f, 0.7f + 0.45f + 0.5f));
        rig.Head.Step(0.02f);
        rig.Link.UpdateConnection();
        rig.Head.Step(0.02f);
        rig.Link.UpdateConnection();

        Assert.IsTrue(rig.Link.IsConnected, "Plugged and still connected: no connect/disconnect loop.");
        Assert.LessOrEqual(Vector2.Distance(rig.Link.PlugPoint, Vector2.zero), rig.Link.MaxDistance);
    }

    [Test]
    public void Head_TubeArtStretchesFromAnchorToHead() {
        HeadRig rig = CreateHeadRig();
        rig.Head.Step(0.02f);
        AssertVector(rig.TubeEnd.position, rig.TubeArtEnd.position, "Rest pose unchanged.");

        rig.Head.OnGrab(null);
        rig.Head.OnAttract(new Vector2(0.5f, 1.6f));
        rig.Head.Step(0.02f);

        AssertVector(rig.TubeEnd.position, rig.TubeArtEnd.position, "The tube art end follows the head.");
        AssertVector(Vector3.zero, rig.TubeArtStart.position, "The tube art start stays on the machine.");
    }

    [Test]
    public void Head_PlugsOnThePlayerHeadThenFollowsIt() {
        HeadRig rig = CreateHeadRig();
        rig.PlayerHead.position = new Vector3(1.2f, -1.2f, 0f);

        rig.Head.OnGrab(null);
        // Mouth is 0.5 under the head center; the plug point is 0.45 above the player's head.
        rig.Head.OnAttract(new Vector2(1.2f, -1.2f + 0.45f + 0.5f));
        rig.Head.Step(0.02f);

        Assert.IsTrue(rig.Link.IsConnected, "Plugged.");
        Assert.IsFalse(rig.Head.IsHeld, "The hand is freed.");

        rig.PlayerHead.position = new Vector3(0.8f, -1f, 0f);
        rig.Head.Step(0.02f);
        AssertVector(new Vector3(0.8f, -1f + 0.45f, 0f), rig.Head.Mouth.position, "The mouth stays on the player's head.");
    }

    [Test]
    public void Head_GoesBackToRestWhenDetached() {
        HeadRig rig = CreateHeadRig();
        rig.PlayerHead.position = new Vector3(1f, -1f, 0f);
        rig.Head.OnGrab(null);
        rig.Head.OnAttract(new Vector2(1f, -1f + 0.95f));
        rig.Head.Step(0.02f);
        Assert.IsTrue(rig.Link.IsConnected);

        rig.Link.Detach(); // End of the procedure.
        rig.Head.Step(1f);

        AssertVector(rig.Head.RestPosition, rig.Head.transform.position, "Back on the machine.");
    }

    [Test]
    public void Head_GrabbingItWhilePluggedUnplugsIt() {
        HeadRig rig = CreateHeadRig();
        rig.PlayerHead.position = new Vector3(1f, -1f, 0f);
        rig.Head.OnGrab(null);
        rig.Head.OnAttract(new Vector2(1f, -1f + 0.95f));
        rig.Head.Step(0.02f);
        Assert.IsTrue(rig.Link.IsConnected);

        rig.Head.OnGrab(null);

        Assert.IsFalse(rig.Link.IsConnected);
        Assert.IsTrue(rig.Head.IsHeld);
    }

    // ---- Animations ----

    [Test]
    public void ChargeGlow_PulsesOnThePluggedHeadThenHides() {
        HeadRig rig = CreateHeadRig();
        rig.PlayerHead.position = new Vector3(1f, -1f, 0f);
        rig.Head.OnGrab(null);
        rig.Head.OnAttract(new Vector2(1f, -1f + 0.95f));
        rig.Head.Step(0.02f);
        Assert.IsTrue(rig.Link.IsConnected);

        rig.Head.PlayChargePulse(1f);
        rig.Head.Step(0.5f);
        Assert.AreEqual(1f, rig.Head.ChargeGlowAlpha, 0.01f, "Fully visible halfway through the pulse.");

        rig.Head.Step(0.6f);
        rig.Head.Step(0.02f);
        Assert.AreEqual(0f, rig.Head.ChargeGlowAlpha, 0.001f, "Hidden once the pulse is over.");
    }

    [Test]
    public void ChargeGlow_LastPulsePlaysToItsEndWhenTheHeadUnplugs() {
        HeadRig rig = CreateHeadRig();
        rig.PlayerHead.position = new Vector3(1f, -1f, 0f);
        rig.Head.OnGrab(null);
        rig.Head.OnAttract(new Vector2(1f, -1f + 0.95f));
        rig.Head.Step(0.02f);
        Assert.IsTrue(rig.Link.IsConnected);

        rig.Head.PlayChargePulse(1f);
        rig.Head.Step(0.1f);
        rig.Link.Detach(); // End of the procedure: the head unplugs right after the last cube.
        rig.Head.Step(0.4f);
        Assert.Greater(rig.Head.ChargeGlowAlpha, 0.5f, "The last glow is not cut by the unplug.");

        rig.Head.Step(0.6f);
        rig.Head.Step(0.02f);
        Assert.AreEqual(0f, rig.Head.ChargeGlowAlpha, 0.001f);
    }

    [Test]
    public void ChargeGlow_StaysHiddenWhenNotPlugged() {
        HeadRig rig = CreateHeadRig();

        rig.Head.PlayChargePulse(1f);
        rig.Head.Step(0.5f);

        Assert.AreEqual(0f, rig.Head.ChargeGlowAlpha, 0.001f);
    }

    [Test]
    public void AnimationSprites_LoadAndAreCenteredOnTheirObject() {
        foreach (string path in new[] { "Menu/Screen/CollectColorCube", "Menu/Screen/CollectingCubePlayerHead" }) {
            Sprite[] sprites = Resources.LoadAll<Sprite>(path);
            Assert.IsNotEmpty(sprites, path);

            var root = new GameObject(path);
            created.Add(root);
            root.transform.position = new Vector3(3f, -2f, 0f);
            SpriteRenderer renderer = ColorCubeSlot.CreateCenteredSprite(root.transform, sprites[0], 30);

            AssertVector(root.transform.position, renderer.bounds.center, $"{path} centered");
            Assert.AreEqual(0f, renderer.color.a, 0.001f, $"{path} starts transparent");
        }
    }

    // ---- Procedure ----

    [Test]
    public void Procedure_AppliesCubesInTurnThenDetaches() {
        LaboratoryProgress progress = ProgressWithStoredCubes(
            (LaboratoryCubeType.MaxEnergy, 2), (LaboratoryCubeType.MaxHealth, 1));
        ColorCubeMachine machine = CreateProcedureMachine(progress, out UpgradeMachineLever lever, out UpgradeMachineHeadLink link, out List<LaboratoryCubeType> applied);

        lever.SetPull(1f);
        Assert.AreEqual(ColorCubeMachine.ProcedureState.Transferring, machine.State, "The lever starts the procedure.");

        machine.TickProcedure();
        machine.TickProcedure();
        machine.TickProcedure();

        CollectionAssert.AreEqual(
            new[] { LaboratoryCubeType.MaxEnergy, LaboratoryCubeType.MaxHealth, LaboratoryCubeType.MaxEnergy },
            applied);
        Assert.AreEqual(0, progress.ColorMachineTotal, "Counters back to 0.");
        Assert.AreEqual(ColorCubeMachine.ProcedureState.Idle, machine.State);
        Assert.IsFalse(link.IsConnected, "The head detaches at the end.");
    }

    [Test]
    public void Procedure_NeedsTheHeadConnected() {
        LaboratoryProgress progress = ProgressWithStoredCubes((LaboratoryCubeType.AttackDamage, 1));
        ColorCubeMachine machine = CreateProcedureMachine(progress, out _, out UpgradeMachineHeadLink link, out List<LaboratoryCubeType> applied);
        link.Detach();

        Assert.IsFalse(machine.TryStartProcedure());
        Assert.AreEqual(1, progress.ColorMachineTotal);
        Assert.IsEmpty(applied);
    }

    [Test]
    public void Procedure_DisconnectionKeepsTheRemainingCubes() {
        LaboratoryProgress progress = ProgressWithStoredCubes((LaboratoryCubeType.EnergyRecharge, 3));
        ColorCubeMachine machine = CreateProcedureMachine(progress, out _, out UpgradeMachineHeadLink link, out List<LaboratoryCubeType> applied);
        Transform head = (Transform)typeof(UpgradeMachineHeadLink)
            .GetField("playerHead", BindingFlags.Instance | BindingFlags.NonPublic)
            .GetValue(link);

        Assert.IsTrue(machine.TryStartProcedure());
        machine.TickProcedure();
        head.position = new Vector3(10f, 0f, 0f);
        link.UpdateConnection();
        machine.TickProcedure();

        Assert.AreEqual(1, applied.Count);
        Assert.AreEqual(2, progress.GetColorMachineCount(LaboratoryCubeType.EnergyRecharge));
        Assert.AreEqual(ColorCubeMachine.ProcedureState.Idle, machine.State);
    }

    // ---- Helpers ----

    private sealed class HeadRig {
        public UpgradeMachineHead Head;
        public UpgradeMachineHeadLink Link;
        public Transform HeadArt;
        public Transform TubeEnd;
        public Transform TubeArtStart;
        public Transform TubeArtEnd;
        public Transform PlayerHead;
    }

    /// <summary>
    /// Machine rotated like the real one, tube anchor at the origin, head resting at (1, 0) with its mouth
    /// 0.5 below and the tube entering it at (0.8, 0.3). Max distance 2.
    /// </summary>
    private HeadRig CreateHeadRig() {
        var machine = new GameObject("Machine");
        created.Add(machine);
        machine.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);

        var anchor = new GameObject("TubeAnchor").transform;
        anchor.SetParent(machine.transform, false);
        anchor.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

        var headArt = new GameObject("Head").transform;
        headArt.SetParent(machine.transform, false);
        headArt.position = new Vector3(1f, 0f, 0f);

        // Tube art: markers on its two ends, to check where the stretched art goes.
        var tubeArt = new GameObject("Tube").transform;
        tubeArt.SetParent(machine.transform, false);
        var tubeArtStart = new GameObject("ArtStart").transform;
        tubeArtStart.SetParent(tubeArt, false);
        tubeArtStart.position = Vector3.zero;
        var tubeArtEnd = new GameObject("ArtEnd").transform;
        tubeArtEnd.SetParent(tubeArt, false);
        tubeArtEnd.position = new Vector3(0.8f, 0.3f, 0f);

        var linkObject = new GameObject("Link");
        linkObject.transform.SetParent(machine.transform, false);
        UpgradeMachineHeadLink link = linkObject.AddComponent<UpgradeMachineHeadLink>();
        link.Configure(anchor, 0.5f, 2f);
        var playerHead = new GameObject("PlayerHead");
        created.Add(playerHead);
        playerHead.transform.position = new Vector3(10f, 10f, 0f);
        link.SetPlayer(playerHead.transform, null);

        var grab = new GameObject("HeadGrab");
        grab.transform.SetParent(machine.transform, false);
        grab.transform.SetPositionAndRotation(new Vector3(1f, 0f, 0f), Quaternion.identity);
        grab.AddComponent<BoxCollider2D>();
        var mouth = new GameObject("HeadMouth").transform;
        mouth.SetParent(grab.transform, false);
        mouth.position = new Vector3(1f, -0.5f, 0f);
        var tubeEnd = new GameObject("TubeEnd").transform;
        tubeEnd.SetParent(grab.transform, false);
        tubeEnd.position = new Vector3(0.8f, 0.3f, 0f);
        UpgradeMachineHead head = grab.AddComponent<UpgradeMachineHead>();
        head.Configure(link, headArt, tubeArt, anchor, tubeEnd, mouth);

        return new HeadRig {
            Head = head,
            Link = link,
            HeadArt = headArt,
            TubeEnd = tubeEnd,
            TubeArtStart = tubeArtStart,
            TubeArtEnd = tubeArtEnd,
            PlayerHead = playerHead.transform
        };
    }

    private UpgradeMachineLever CreateLever(Transform visual, Transform pivot) {
        var go = new GameObject("LeverGrab");
        created.Add(go);
        go.AddComponent<BoxCollider2D>();
        UpgradeMachineLever lever = go.AddComponent<UpgradeMachineLever>();
        lever.Configure(visual, pivot, 1f);
        return lever;
    }

    private UpgradeMachineHeadLink CreateLink(out Transform playerHead) {
        var hook = new GameObject("HeadHook");
        created.Add(hook);
        var head = new GameObject("PlayerHead");
        created.Add(head);
        head.transform.position = new Vector3(5f, 0f, 0f);
        var go = new GameObject("HeadLink");
        created.Add(go);
        UpgradeMachineHeadLink link = go.AddComponent<UpgradeMachineHeadLink>();
        link.Configure(hook.transform, 0.5f, 2f, proximity: true);
        link.SetPlayer(head.transform, null);
        playerHead = head.transform;
        return link;
    }

    private ColorCubeMachine CreateProcedureMachine(
        LaboratoryProgress progress,
        out UpgradeMachineLever lever,
        out UpgradeMachineHeadLink link,
        out List<LaboratoryCubeType> applied) {
        var root = new GameObject("UpgradeStatsMachine");
        created.Add(root);
        ColorCubeMachine machine = root.AddComponent<ColorCubeMachine>();
        lever = CreateLever(null, null);
        link = CreateLink(out Transform head);
        head.position = Vector3.zero;
        link.UpdateConnection();
        Assert.IsTrue(link.IsConnected);

        machine.ConfigureProcedure(lever, link);
        machine.UseProgress(progress);
        var log = new List<LaboratoryCubeType>();
        machine.CubeApplier = type => {
            log.Add(type);
            return true;
        };
        applied = log;
        return machine;
    }

    private static LaboratoryProgress ProgressWithStoredCubes(params (LaboratoryCubeType type, int count)[] cubes) {
        var progress = new LaboratoryProgress();
        Assert.IsTrue(progress.TryBeginVisit(1));
        Assert.IsTrue(progress.TryFinalizeVisit());
        progress.ForceUnlockRoomForTesting(LaboratoryRoomId.ColorCubes);
        foreach ((LaboratoryCubeType type, int count) in cubes) {
            Assert.IsTrue(progress.TryStoreIncomingCube(type, count));
        }

        Assert.IsTrue(progress.TryBeginVisit(2));
        foreach ((LaboratoryCubeType type, int count) in cubes) {
            for (int i = 0; i < count; i++) {
                Assert.IsTrue(progress.TryStoreColorMachineCube(type));
            }
        }

        return progress;
    }

    private static void AssertVector(Vector3 expected, Vector3 actual, string message) {
        Assert.AreEqual(expected.x, actual.x, 0.001f, message + " (x)");
        Assert.AreEqual(expected.y, actual.y, 0.001f, message + " (y)");
        Assert.AreEqual(expected.z, actual.z, 0.001f, message + " (z)");
    }

    private LaboratoryCollectedCubeSpawner CreateSpawner(string name, LaboratoryCubeSpawnerRole role) {
        var go = new GameObject(name);
        created.Add(go);
        LaboratoryCollectedCubeSpawner spawner = go.AddComponent<LaboratoryCollectedCubeSpawner>();
        spawner.enabled = false; // Snapshot only: no spawn coroutine in Edit Mode.
        CubePickup prefab = CreateCube($"{name}_CubePrefab");
        spawner.Configure(go.transform, go.transform, prefab, prefab, prefab, prefab, prefab);
        spawner.SetRole(role);
        return spawner;
    }

    /// <summary>Second visit with the colored-cube room unlocked and free cubes of one type.</summary>
    private static LaboratoryProgress ProgressWithColorRoom(LaboratoryCubeType freeType, int amount) {
        var progress = new LaboratoryProgress();
        Assert.IsTrue(progress.TryBeginVisit(1));
        Assert.IsTrue(progress.TryFinalizeVisit());
        Assert.IsTrue(progress.TryStoreIncomingCube(LaboratoryCubeType.White));
        Assert.IsTrue(progress.TryBeginVisit(2));
        Assert.IsTrue(progress.TryDepositWhiteCube());
        Assert.IsTrue(progress.TryFinalizeVisit());
        Assert.IsTrue(progress.IsRoomUnlocked(LaboratoryRoomId.ColorCubes));
        Assert.IsTrue(progress.TryStoreIncomingCube(freeType, amount));
        Assert.IsTrue(progress.TryBeginVisit(3));
        return progress;
    }

    private DigitCounterDisplay CreateDisplay() {
        var go = new GameObject("Screen");
        created.Add(go);
        return go.AddComponent<DigitCounterDisplay>();
    }

    private ColorCubeSlot CreateSlot(LaboratoryCubeType type, DigitCounterDisplay display) {
        var go = new GameObject($"Slot_{type}");
        created.Add(go);
        go.AddComponent<BoxCollider2D>();
        ColorCubeSlot slot = go.AddComponent<ColorCubeSlot>();
        slot.Configure(type, display);
        return slot;
    }

    private CubePickup CreateCube(string name) {
        var go = new GameObject(name);
        created.Add(go);
        go.AddComponent<BoxCollider2D>();
        return go.AddComponent<CubePickup>();
    }

    private CubePickup CreateColoredCube(CubeUpgradeType type) {
        CubePickup cube = CreateCube($"{type}Cube");
        CubeUpgrade upgrade = cube.gameObject.AddComponent<CubeUpgrade>();
        typeof(CubeUpgrade)
            .GetField("upgradeType", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(upgrade, type);
        return cube;
    }
}
