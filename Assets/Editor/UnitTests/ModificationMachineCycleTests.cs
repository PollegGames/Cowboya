using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public class ModificationMachineCycleTests {
    private static ModificationMachineCycle CreateCycle() {
        return new ModificationMachineCycle(presenceSeconds: 0.3f, openSeconds: 0.4f, aspirateMaxSeconds: 1.2f,
            processSeconds: 1.5f, ejectSeconds: 0.9f, cooldownSeconds: 0.8f);
    }

    private static void RunUntil(ModificationMachineCycle cycle, ModificationMachinePhase phase, bool atEntry, bool swallowed) {
        for (int i = 0; i < 1000 && cycle.Phase != phase; i++) {
            cycle.Tick(0.05f, atEntry, swallowed);
        }

        Assert.AreEqual(phase, cycle.Phase);
    }

    [Test]
    public void WithoutCartridge_LightsAreOffAndThePlayerIsIgnored() {
        ModificationMachineCycle cycle = CreateCycle();

        cycle.Tick(5f, playerAtEntry: true, playerSwallowed: false);

        Assert.AreEqual(ModificationMachinePhase.Empty, cycle.Phase);
        Assert.AreEqual(ModificationMachineLight.None, cycle.Light);
        Assert.IsFalse(cycle.EntryOpen);
    }

    [Test]
    public void PluggingTheCartridge_MakesTheLeftDoorAvailableInGreen() {
        ModificationMachineCycle cycle = CreateCycle();

        Assert.IsTrue(cycle.InsertCartridge());

        Assert.AreEqual(ModificationMachinePhase.Ready, cycle.Phase);
        Assert.AreEqual(ModificationMachineLight.Green, cycle.Light);
        Assert.IsFalse(cycle.InsertCartridge(), "only one cartridge fits");
    }

    [Test]
    public void PlayerPassingBriefly_DoesNotOpenTheDoor() {
        ModificationMachineCycle cycle = CreateCycle();
        cycle.InsertCartridge();

        cycle.Tick(0.2f, playerAtEntry: true, playerSwallowed: false);
        cycle.Tick(0.2f, playerAtEntry: false, playerSwallowed: false);
        cycle.Tick(0.2f, playerAtEntry: true, playerSwallowed: false);

        Assert.AreEqual(ModificationMachinePhase.Ready, cycle.Phase);
    }

    [Test]
    public void FullCycle_GoesThroughTheLeftDoorAndOutTheRightDoor() {
        ModificationMachineCycle cycle = CreateCycle();
        var phases = new List<ModificationMachinePhase>();
        cycle.PhaseChanged += (_, next) => phases.Add(next);
        cycle.InsertCartridge();

        RunUntil(cycle, ModificationMachinePhase.Opening, atEntry: true, swallowed: false);
        Assert.IsTrue(cycle.EntryOpen);
        Assert.AreEqual(ModificationMachineLight.Orange, cycle.Light);

        RunUntil(cycle, ModificationMachinePhase.Aspirating, atEntry: true, swallowed: false);
        Assert.IsTrue(cycle.HoldsPlayer);
        Assert.IsTrue(cycle.EntryOpen);

        cycle.Tick(0.05f, playerAtEntry: false, playerSwallowed: true);
        Assert.AreEqual(ModificationMachinePhase.Processing, cycle.Phase);
        Assert.IsTrue(cycle.PlayerInside);
        Assert.IsFalse(cycle.EntryOpen);
        Assert.IsFalse(cycle.ExitOpen);

        RunUntil(cycle, ModificationMachinePhase.Ejecting, atEntry: false, swallowed: false);
        Assert.IsTrue(cycle.ExitOpen);
        Assert.IsTrue(cycle.HoldsPlayer);
        Assert.AreEqual(ModificationMachineLight.Red, cycle.Light);

        RunUntil(cycle, ModificationMachinePhase.Cooldown, atEntry: false, swallowed: false);
        Assert.IsFalse(cycle.HoldsPlayer);
        Assert.IsFalse(cycle.ExitOpen);

        RunUntil(cycle, ModificationMachinePhase.Ready, atEntry: false, swallowed: false);
        Assert.AreEqual(ModificationMachineLight.Green, cycle.Light);

        CollectionAssert.AreEqual(new[] {
            ModificationMachinePhase.Ready,
            ModificationMachinePhase.Opening,
            ModificationMachinePhase.Aspirating,
            ModificationMachinePhase.Processing,
            ModificationMachinePhase.Ejecting,
            ModificationMachinePhase.Cooldown,
            ModificationMachinePhase.Ready,
        }, phases);
    }

    [Test]
    public void AspirationNeverBlocks_ThePlayerIsSwallowedAfterTheMaximumTime() {
        ModificationMachineCycle cycle = CreateCycle();
        cycle.InsertCartridge();
        RunUntil(cycle, ModificationMachinePhase.Aspirating, atEntry: true, swallowed: false);

        cycle.Tick(1.3f, playerAtEntry: false, playerSwallowed: false);

        Assert.AreEqual(ModificationMachinePhase.Processing, cycle.Phase);
    }

    [Test]
    public void Cartridge_CanBePulledOutOnlyWhileWaiting() {
        ModificationMachineCycle cycle = CreateCycle();
        cycle.InsertCartridge();
        RunUntil(cycle, ModificationMachinePhase.Aspirating, atEntry: true, swallowed: false);

        Assert.IsFalse(cycle.CanRemoveCartridge);
        Assert.IsFalse(cycle.RemoveCartridge());

        RunUntil(cycle, ModificationMachinePhase.Ready, atEntry: false, swallowed: false);
        Assert.IsTrue(cycle.RemoveCartridge());
        Assert.AreEqual(ModificationMachinePhase.Empty, cycle.Phase);
        Assert.AreEqual(ModificationMachineLight.None, cycle.Light);
    }

    [Test]
    public void LitIndex_FollowsTheDrawnOrderGreenOrangeRed() {
        Assert.AreEqual(-1, ModificationMachine.LitIndex(ModificationMachineLight.None));
        Assert.AreEqual(0, ModificationMachine.LitIndex(ModificationMachineLight.Green));
        Assert.AreEqual(1, ModificationMachine.LitIndex(ModificationMachineLight.Orange));
        Assert.AreEqual(2, ModificationMachine.LitIndex(ModificationMachineLight.Red));
    }

    [Test]
    public void ReleasedCartridge_KeepsItsDirectionButNeverFliesOff() {
        Vector2 limited = ModificationCartridge.LimitReleaseVelocity(new Vector2(30f, 40f), 4f);

        Assert.AreEqual(4f, limited.magnitude, 1e-4f);
        Assert.AreEqual(0.6f, limited.normalized.x, 1e-4f);
        Assert.AreEqual(new Vector2(1f, -2f), ModificationCartridge.LimitReleaseVelocity(new Vector2(1f, -2f), 4f), "slow drops untouched");
    }

    [Test]
    public void PluggedCartridge_IsPulledOutOnlyByANewGrabPress() {
        Assert.IsFalse(ModificationCartridge.IsNewPress(4, 7, 4, 7), "button still held since the plug");
        Assert.IsTrue(ModificationCartridge.IsNewPress(4, 7, 9, 7), "left grab pressed again");
        Assert.IsTrue(ModificationCartridge.IsNewPress(4, 7, 4, 10), "right grab pressed again");
    }

    [Test]
    public void DefaultCycle_LastsLongEnoughToFollowTheLights() {
        var cycle = new ModificationMachineCycle();
        cycle.InsertCartridge();
        float total = 0f;
        while (cycle.Phase != ModificationMachinePhase.Cooldown && total < 60f) {
            cycle.Tick(0.05f, playerAtEntry: true, playerSwallowed: false);
            total += 0.05f;
        }

        Assert.GreaterOrEqual(total, 8f, "from the player at the door to the exit, each light stays on long enough to be seen");
    }

    [Test]
    public void IsInsideRect_UsesTheDoorSizeAroundItsMiddle() {
        Vector2 center = new Vector2(10f, 2f);
        Vector2 size = new Vector2(2f, 3f);

        Assert.IsTrue(ModificationMachine.IsInsideRect(new Vector2(10.9f, 3.4f), center, size));
        Assert.IsFalse(ModificationMachine.IsInsideRect(new Vector2(11.1f, 2f), center, size));
        Assert.IsFalse(ModificationMachine.IsInsideRect(new Vector2(10f, 0.4f), center, size));
    }

    [Test]
    public void LiftAboveGround_FeetInTheFloor_RaisesThemJustAboveIt() {
        // Ejected wheels at the foot tip, inside the floor slab (top 1.79): the player goes up so they sit on it.
        Assert.AreEqual(0.97f, ModificationMachine.LiftAboveGround(lowestPoint: 0.87f, groundTop: 1.79f, clearance: 0.05f), 1e-4f);
    }

    [Test]
    public void LiftAboveGround_AlreadyAboveTheGround_DoesNotMove() {
        Assert.AreEqual(0f, ModificationMachine.LiftAboveGround(lowestPoint: 2.5f, groundTop: 1.79f, clearance: 0.05f));
    }
}
