using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// A worker moved out of its slot pauses its machine; the machine resumes when it is back.
/// </summary>
public class WorkerSlotPresenceTests
{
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
    public void AttachedWorker_StartsInSlot_MachineRuns()
    {
        FactoryMachine machine = CreateMachine();
        RobotBrainNew worker = CreateWorker("Worker");

        machine.AttachRobot(worker.gameObject);

        Assert.IsTrue(machine.IsWorkerInSlot);
        Assert.IsFalse(machine.IsPausedForAbsentWorker);
        Assert.IsTrue(CanSpawnNow(machine));
    }

    [Test]
    public void WorkerLeavesSlot_PausesMachine_WithoutReleasingWorker()
    {
        FactoryMachine machine = CreateMachine();
        RobotBrainNew worker = CreateWorker("Worker");
        machine.AttachRobot(worker.gameObject);
        var presenceEvents = new List<bool>();
        machine.OnWorkerSlotPresenceChanged += (_, inSlot) => presenceEvents.Add(inSlot);

        bool paused = machine.NotifyWorkerLeftSlot(worker);

        Assert.IsTrue(paused);
        Assert.IsTrue(machine.IsPausedForAbsentWorker);
        Assert.IsFalse(machine.IsWorkerInSlot);
        Assert.AreSame(worker, machine.CurrentWorker, "The worker stays assigned while away.");
        Assert.IsTrue(machine.IsOn);
        Assert.IsFalse(CanSpawnNow(machine), "No cube is produced while the worker is out of its slot.");
        CollectionAssert.AreEqual(new[] { false }, presenceEvents);
    }

    [Test]
    public void WorkerReturnsToSlot_ResumesMachine()
    {
        FactoryMachine machine = CreateMachine();
        RobotBrainNew worker = CreateWorker("Worker");
        machine.AttachRobot(worker.gameObject);
        machine.NotifyWorkerLeftSlot(worker);
        var presenceEvents = new List<bool>();
        machine.OnWorkerSlotPresenceChanged += (_, inSlot) => presenceEvents.Add(inSlot);

        bool resumed = machine.NotifyWorkerReturnedToSlot(worker);

        Assert.IsTrue(resumed);
        Assert.IsTrue(machine.IsWorkerInSlot);
        Assert.IsFalse(machine.IsPausedForAbsentWorker);
        Assert.IsTrue(CanSpawnNow(machine));
        CollectionAssert.AreEqual(new[] { true }, presenceEvents);
    }

    [Test]
    public void OtherRobot_CannotPauseOrResumeMachine()
    {
        FactoryMachine machine = CreateMachine();
        RobotBrainNew worker = CreateWorker("Worker");
        RobotBrainNew stranger = CreateWorker("Stranger");
        machine.AttachRobot(worker.gameObject);

        Assert.IsFalse(machine.NotifyWorkerLeftSlot(stranger));
        Assert.IsTrue(machine.IsWorkerInSlot);

        machine.NotifyWorkerLeftSlot(worker);
        Assert.IsFalse(machine.NotifyWorkerReturnedToSlot(stranger));
        Assert.IsTrue(machine.IsPausedForAbsentWorker);
    }

    [Test]
    public void RepeatedNotifications_AreIgnored()
    {
        FactoryMachine machine = CreateMachine();
        RobotBrainNew worker = CreateWorker("Worker");
        machine.AttachRobot(worker.gameObject);

        Assert.IsFalse(machine.NotifyWorkerReturnedToSlot(worker), "Already in slot.");
        Assert.IsTrue(machine.NotifyWorkerLeftSlot(worker));
        Assert.IsFalse(machine.NotifyWorkerLeftSlot(worker), "Already away.");
    }

    [Test]
    public void PowerOffWhileAway_ReleasesWorker_AndClearsPause()
    {
        FactoryMachine machine = CreateMachine();
        RobotBrainNew worker = CreateWorker("Worker");
        machine.AttachRobot(worker.gameObject);
        machine.NotifyWorkerLeftSlot(worker);

        machine.PowerOff();

        Assert.IsNull(machine.CurrentWorker);
        Assert.IsFalse(machine.IsPausedForAbsentWorker);
        Assert.IsFalse(machine.IsWorkerInSlot);
    }

    [Test]
    public void ShouldSteerBack_OnlyWhenAwayFreeAliveAndWorking()
    {
        Assert.IsTrue(WorkerSlotReturn.ShouldSteerBack(true, true, false, true, true, true));
        Assert.IsFalse(WorkerSlotReturn.ShouldSteerBack(false, true, false, true, true, true), "In slot.");
        Assert.IsFalse(WorkerSlotReturn.ShouldSteerBack(true, false, false, true, true, true), "Released by the machine.");
        Assert.IsFalse(WorkerSlotReturn.ShouldSteerBack(true, true, true, true, true, true), "Still held by the player.");
        Assert.IsFalse(WorkerSlotReturn.ShouldSteerBack(true, true, false, false, true, true), "Dead.");
        Assert.IsFalse(WorkerSlotReturn.ShouldSteerBack(true, true, false, true, false, true), "Busy with another task.");
        Assert.IsFalse(WorkerSlotReturn.ShouldSteerBack(true, true, false, true, true, false), "Still settling after release.");
    }

    [Test]
    public void SlotReturn_BeginAndEnd_TogglesAwayState()
    {
        FactoryMachine machine = CreateMachine();
        RobotBrainNew worker = CreateWorker("Worker");
        WorkerSlotReturn slotReturn = worker.gameObject.AddComponent<WorkerSlotReturn>();

        slotReturn.BeginReturn(machine, null, Vector3.zero);
        Assert.IsTrue(slotReturn.IsAwayFromSlot);
        Assert.AreSame(machine, slotReturn.Machine);

        slotReturn.EndReturn(stopBody: false);
        Assert.IsFalse(slotReturn.IsAwayFromSlot);
        Assert.IsNull(slotReturn.Machine);
    }

    private FactoryMachine CreateMachine()
    {
        var machineObject = new GameObject("WorkingDesk");
        created.Add(machineObject);
        machineObject.AddComponent<MeshRenderer>();
        FactoryMachine machine = machineObject.AddComponent<FactoryMachine>();

        var conveyorObject = new GameObject("Conveyor");
        created.Add(conveyorObject);
        CubeConveyorController conveyor = conveyorObject.AddComponent<CubeConveyorController>();
        typeof(FactoryMachine)
            .GetField("cubeConveyorController", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(machine, conveyor);
        return machine;
    }

    private RobotBrainNew CreateWorker(string name)
    {
        var workerObject = new GameObject(name);
        created.Add(workerObject);
        workerObject.AddComponent<RobotMemoryNew>();
        RobotHeartNew heart = workerObject.AddComponent<RobotHeartNew>();
        workerObject.AddComponent<RobotStateController>();
        RobotBrainNew brain = workerObject.AddComponent<RobotBrainNew>();
        heart.ConfigureRole(RobotRole.Worker);
        return brain;
    }

    private static bool CanSpawnNow(FactoryMachine machine)
    {
        MethodInfo method = typeof(FactoryMachine).GetMethod(
            "CanSpawnNow",
            BindingFlags.Instance | BindingFlags.NonPublic);
        return (bool)method.Invoke(machine, null);
    }
}
