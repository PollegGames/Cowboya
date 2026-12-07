using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Worker and Rest machines (playtest 2026-12-03, points 9 to 12): no cube from a stopped
/// machine, one worker per work slot, everyone leaves a Rest machine switched off, and a
/// resting guard never switches a machine back on.
/// </summary>
public class MachineShutdownAndSlotTests
{
    private readonly List<GameObject> created = new List<GameObject>();

    [SetUp]
    public void SetUp()
    {
        RobotNewPipelineRuntime.EnableEcosystemProbe = true;
        RobotNewPipelineRuntime.WorkerCycleValidationMode = true;
        RobotEcosystemProbe.Reset();
    }

    [TearDown]
    public void TearDown()
    {
        foreach (GameObject go in created)
        {
            if (go != null)
                Object.DestroyImmediate(go);
        }

        created.Clear();
        foreach (CubePickup cube in Object.FindObjectsByType<CubePickup>(FindObjectsSortMode.None))
            Object.DestroyImmediate(cube.gameObject);

        RobotEcosystemProbe.Reset();
    }

    // ---- 9. No production from a stopped Worker machine ----

    [Test]
    public void PowerOff_KeepsBeltCubeParked_AndSpawnsNothing()
    {
        FactoryMachine machine = CreateProducingMachine(out CubeConveyorController conveyor, out _);
        RobotBrainNew worker = CreateBareWorker("Worker");
        machine.AttachRobot(worker.gameObject);
        InvokeSpawn(machine);
        CubePickup cube = GetBeltCube(conveyor);
        Assert.IsNotNull(cube, "Precondition: the running machine put a cube on the belt.");
        int cubesBefore = CountCubes();

        machine.PowerOff();

        Assert.AreSame(cube, GetBeltCube(conveyor), "The cube stays on the belt instead of being released.");
        // The belt carries its cube (parented to the conveyor, not to the moving spawn point).
        Assert.AreSame(conveyor.transform, cube.transform.parent, "The cube is not dropped as a loose cube.");
        Assert.AreEqual(RigidbodyType2D.Kinematic, cube.GetComponent<Rigidbody2D>().bodyType);
        Assert.IsTrue(conveyor.IsPaused, "A switched-off machine stops its belt.");

        InvokeSpawn(machine);
        Assert.AreEqual(cubesBefore, CountCubes(), "A switched-off machine produces nothing.");
    }

    [Test]
    public void WorkerLeavingAndReturning_DoesNotPileUpCubes()
    {
        FactoryMachine machine = CreateProducingMachine(out CubeConveyorController conveyor, out _);
        RobotBrainNew worker = CreateBareWorker("Worker");
        machine.AttachRobot(worker.gameObject);
        InvokeSpawn(machine);
        CubePickup cube = GetBeltCube(conveyor);
        int cubesBefore = CountCubes();

        for (int i = 0; i < 3; i++)
        {
            machine.NotifyWorkerLeftSlot(worker);
            Assert.IsTrue(conveyor.IsPaused, "The belt stops while the worker is away.");
            machine.NotifyWorkerReturnedToSlot(worker);
            InvokeSpawn(machine);
        }

        Assert.AreSame(cube, GetBeltCube(conveyor), "The same cube resumes its course.");
        Assert.IsFalse(conveyor.IsPaused);
        Assert.AreEqual(cubesBefore, CountCubes(), "Pauses must not drop cubes nor spawn extra ones.");
    }

    // ---- 10. One worker per Worker machine slot ----

    [Test]
    public void WorkerSlot_SecondWorkerConnectedByArrival_IsSentAway()
    {
        WorkerSlot slot = CreateWorkStation(out FactoryMachine machine, out RoomWaypoint workWaypoint, out RoomWaypoint restWaypoint);
        var owner = CreateRobot("Owner", RobotRole.Worker, workWaypoint, restWaypoint);
        var intruder = CreateRobot("Intruder", RobotRole.Worker, workWaypoint, restWaypoint);
        owner.heart.QueueTask(new RobotTask(RobotTaskType.GoToMachine, workWaypoint));
        InvokePrivate(slot, "OnTriggerEnter2D", owner.collider);
        intruder.heart.QueueTask(new RobotTask(RobotTaskType.GoToMachine, workWaypoint));
        InvokePrivate(slot, "OnTriggerEnter2D", intruder.collider);
        Assert.AreSame(owner.brain, machine.CurrentWorker);

        // Reaching the waypoint completes GoToMachine, which connects the robot in Memory
        // whatever the slot decided: the intruder starts working next to the owner.
        SimulateArrival(intruder, workWaypoint, RobotTaskType.WorkAtMachine);

        InvokePrivate(slot, "OnTriggerStay2D", intruder.collider);

        Assert.AreSame(owner.brain, machine.CurrentWorker, "The machine keeps its single worker.");
        Assert.IsFalse(intruder.brain.Memory.IsConnectedToMachine, "The second worker does not work here.");
        Assert.IsFalse(intruder.brain.Memory.AllAvailableWaypoints[workWaypoint]);
        Assert.IsTrue(owner.brain.Memory.IsConnectedToMachine);
    }

    [Test]
    public void WorkerSlot_OwnerAwayFromSlot_IntruderIsSentAway_OnTimedCheck()
    {
        WorkerSlot slot = CreateWorkStation(out FactoryMachine machine, out RoomWaypoint workWaypoint, out RoomWaypoint restWaypoint);
        var owner = CreateRobot("Owner", RobotRole.Worker, workWaypoint, restWaypoint);
        var intruder = CreateRobot("Intruder", RobotRole.Worker, workWaypoint, restWaypoint);
        owner.heart.QueueTask(new RobotTask(RobotTaskType.GoToMachine, workWaypoint));
        InvokePrivate(slot, "OnTriggerEnter2D", owner.collider);
        machine.NotifyWorkerLeftSlot(owner.brain);
        InvokePrivate(slot, "OnTriggerExit2D", owner.collider);

        // The intruder walked into the slot for another reason, then got a work task there.
        intruder.heart.QueueTask(new RobotTask(RobotTaskType.Idle));
        InvokePrivate(slot, "OnTriggerEnter2D", intruder.collider);
        SimulateArrival(intruder, workWaypoint, RobotTaskType.WorkAtMachine);

        slot.CheckRobotsInside();

        Assert.AreSame(owner.brain, machine.CurrentWorker, "The slot stays reserved for its worker.");
        Assert.IsFalse(intruder.brain.Memory.IsConnectedToMachine);
    }

    // ---- 11. Everyone leaves a Rest machine switched off ----

    [Test]
    public void RestingSlot_PowerOff_SendsAwayQueuedRobotsToo()
    {
        RestingSlot slot = CreateRestStation(out RestingMachine machine, out RoomWaypoint restWaypoint, out RoomWaypoint workWaypoint);
        var resting = CreateRobot("Resting", RobotRole.Worker, workWaypoint, restWaypoint);
        var waiting = CreateRobot("Waiting", RobotRole.Worker, workWaypoint, restWaypoint);
        resting.heart.QueueTask(new RobotTask(RobotTaskType.Rest));
        InvokePrivate(slot, "OnTriggerEnter2D", resting.collider);
        waiting.heart.QueueTask(new RobotTask(RobotTaskType.Rest));
        InvokePrivate(slot, "OnTriggerEnter2D", waiting.collider);
        Assert.AreSame(resting.brain, machine.CurrentWorker);
        SimulateArrival(waiting, restWaypoint, RobotTaskType.Rest);
        Assert.IsTrue(waiting.brain.Memory.IsConnectedToMachine, "Precondition: the queued robot waits at the machine.");

        machine.PowerOff();

        Assert.IsNull(machine.CurrentWorker);
        Assert.IsFalse(resting.brain.Memory.IsConnectedToMachine, "The resting robot leaves.");
        Assert.IsFalse(waiting.brain.Memory.IsConnectedToMachine, "The queued robot leaves too.");
        Assert.IsFalse(waiting.brain.Memory.AllAvailableWaypoints[restWaypoint]);
    }

    // ---- 12. A resting guard never switches a machine back on ----

    [Test]
    public void SecurityManager_DoesNotSendRestingGuard_EvenIfItsPostStillNamesIt()
    {
        var managerObject = Track(new GameObject("MachineSecurityManager"));
        MachineSecurityManager manager = managerObject.AddComponent<MachineSecurityManager>();
        SecurityMachine post = Track(new GameObject("SecurityDesk")).AddComponent<SecurityMachine>();
        manager.RegisterSecurityMachine(post);
        RestingSlot restSlot = CreateRestStation(out RestingMachine restMachine, out RoomWaypoint restWaypoint, out RoomWaypoint workWaypoint);
        _ = restSlot;
        manager.RegisterRestingMachine(restMachine);

        var guard = CreateRobot("Guard", RobotRole.SecurityGuard, workWaypoint, restWaypoint);
        manager.RegisterGuard(guard.brain);
        post.AttachRobot(guard.brain.gameObject);
        Assert.AreSame(guard.brain, post.CurrentGuard);

        // The guard walked to the Rest machine on its own: the post still names it.
        SimulateArrival(guard, restWaypoint, RobotTaskType.Rest);

        restMachine.PowerOff();

        Assert.IsNull(guard.brain.Memory.PendingReactivationMachine, "A resting guard is not sent to reactivate.");
        Assert.AreEqual(1, manager.PendingReactivationJobCount, "The Rest machine waits for a free guard.");
        Assert.IsFalse(restMachine.IsOn);
    }

    [Test]
    public void ReactivationTrigger_RestingGuard_DoesNotPowerOn()
    {
        CreateRestStation(out RestingMachine restMachine, out RoomWaypoint restWaypoint, out RoomWaypoint workWaypoint);
        restMachine.PowerOff();
        GameObject triggerObject = Track(new GameObject("ReactiveZone"));
        MachineReactivationTrigger trigger = triggerObject.AddComponent<MachineReactivationTrigger>();
        SetPrivateField(trigger, "machine", restMachine);

        var guard = CreateRobot("Guard", RobotRole.SecurityGuard, workWaypoint, restWaypoint);
        guard.brain.Memory.SetLastVisitedPoint(restWaypoint);
        guard.brain.Memory.ChangeConnectionToMachine(true);
        guard.heart.QueueTask(new RobotTask(RobotTaskType.ReactivateMachine, restMachine));
        Assert.AreEqual(RobotTaskType.ReactivateMachine, guard.heart.CurrentTask.Type);

        InvokePrivate(trigger, "HandleEnter", guard.collider);

        Assert.IsFalse(restMachine.IsOn, "A guard resting at the machine must not switch it back on.");
    }

    [Test]
    public void ReactivationTrigger_GuardWithoutSecurityOrder_DoesNotPowerOn()
    {
        CreateRestStation(out RestingMachine restMachine, out RoomWaypoint restWaypoint, out RoomWaypoint workWaypoint);
        restMachine.PowerOff();
        GameObject triggerObject = Track(new GameObject("ReactiveZone"));
        MachineReactivationTrigger trigger = triggerObject.AddComponent<MachineReactivationTrigger>();
        SetPrivateField(trigger, "machine", restMachine);

        // A free guard walks past the off machine on its way home: no order from the security machine.
        var guard = CreateRobot("Guard", RobotRole.SecurityGuard, workWaypoint, restWaypoint);
        guard.heart.QueueTask(new RobotTask(RobotTaskType.ReturnHome, workWaypoint));
        Assert.IsTrue(MachineReactivationRules.CanReactivate(guard.brain));

        InvokePrivate(trigger, "HandleEnter", guard.collider);
        Assert.IsFalse(restMachine.IsOn, "Only a ReactivateMachine order from the security machine switches a machine on.");

        guard.heart.QueueTask(new RobotTask(RobotTaskType.ReactivateMachine, restMachine));
        InvokePrivate(trigger, "HandleEnter", guard.collider);
        Assert.IsTrue(restMachine.IsOn, "The dispatched guard switches the machine back on.");
    }

    [Test]
    public void ReactivationRules_OnlyFreeLivingGuards()
    {
        CreateRestStation(out _, out RoomWaypoint restWaypoint, out RoomWaypoint workWaypoint);
        var guard = CreateRobot("Guard", RobotRole.SecurityGuard, workWaypoint, restWaypoint);
        var worker = CreateRobot("Worker", RobotRole.Worker, workWaypoint, restWaypoint);

        Assert.IsTrue(MachineReactivationRules.CanReactivate(guard.brain));
        Assert.IsFalse(MachineReactivationRules.CanReactivate(worker.brain), "Only guards reactivate.");

        guard.brain.Memory.SetLastVisitedPoint(restWaypoint);
        guard.brain.Memory.ChangeConnectionToMachine(true);
        Assert.IsTrue(MachineReactivationRules.IsResting(guard.brain));
        Assert.IsFalse(MachineReactivationRules.CanReactivate(guard.brain), "Connected to a Rest machine = resting.");

        guard.brain.Memory.ChangeConnectionToMachine(false);
        guard.heart.QueueTask(new RobotTask(RobotTaskType.Rest));
        Assert.IsFalse(MachineReactivationRules.CanReactivate(guard.brain), "A Rest task = resting.");
    }

    // ---- Helpers ----

    private GameObject Track(GameObject go)
    {
        created.Add(go);
        return go;
    }

    private FactoryMachine CreateProducingMachine(out CubeConveyorController conveyor, out Transform spawnPoint)
    {
        GameObject machineObject = Track(new GameObject("WorkingDesk"));
        FactoryMachine machine = machineObject.AddComponent<FactoryMachine>();

        GameObject cubeTemplate = Track(new GameObject("CubeTemplate"));
        cubeTemplate.AddComponent<CubePickup>();
        cubeTemplate.GetComponent<Rigidbody2D>().gravityScale = 0f;

        GameObject spawnerObject = Track(new GameObject("CubeSpawner"));
        CubeSpawner spawner = spawnerObject.AddComponent<CubeSpawner>();
        SetPrivateField(spawner, "normalCubePrefab", cubeTemplate.GetComponent<CubePickup>());

        GameObject conveyorObject = Track(new GameObject("Conveyor"));
        conveyor = conveyorObject.AddComponent<CubeConveyorController>();
        spawnPoint = new GameObject("SpawnPoint").transform;
        spawnPoint.SetParent(conveyorObject.transform);
        Transform exitPoint = new GameObject("ExitPoint").transform;
        exitPoint.SetParent(conveyorObject.transform);
        exitPoint.position = new Vector3(5f, 0f, 0f);
        SetPrivateField(conveyor, "spawnPoint", spawnPoint);
        SetPrivateField(conveyor, "exitPoint", exitPoint);
        SetPrivateField(conveyor, "cubeSpawner", spawner);

        SetPrivateField(machine, "cubeConveyorController", conveyor);
        InvokePrivate(machine, "SubscribeConveyorEvents");
        return machine;
    }

    private RobotBrainNew CreateBareWorker(string name)
    {
        GameObject workerObject = Track(new GameObject(name));
        workerObject.AddComponent<RobotMemoryNew>();
        RobotHeartNew heart = workerObject.AddComponent<RobotHeartNew>();
        workerObject.AddComponent<RobotStateController>();
        RobotBrainNew brain = workerObject.AddComponent<RobotBrainNew>();
        heart.ConfigureRole(RobotRole.Worker);
        return brain;
    }

    private WorkerSlot CreateWorkStation(out FactoryMachine machine, out RoomWaypoint workWaypoint, out RoomWaypoint restWaypoint)
    {
        GameObject machineObject = Track(new GameObject("WorkingDesk"));
        machine = machineObject.AddComponent<FactoryMachine>();
        workWaypoint = machineObject.AddComponent<RoomWaypoint>();
        workWaypoint.type = WaypointType.Work;
        workWaypoint.IsAvailable = true;
        restWaypoint = CreateWaypoint("RestWaypoint", WaypointType.Rest, new Vector3(6f, 0f, 0f));

        MachineWorkerManager manager = Track(new GameObject("MachineWorkerManager")).AddComponent<MachineWorkerManager>();
        manager.RegisterMachine(machine);

        WorkerSlot slot = Track(new GameObject("WorkerSlot")).AddComponent<WorkerSlot>();
        SetPrivateField(slot, "machine", machine);
        return slot;
    }

    private RestingSlot CreateRestStation(out RestingMachine machine, out RoomWaypoint restWaypoint, out RoomWaypoint workWaypoint)
    {
        GameObject machineObject = Track(new GameObject("RestingDesk"));
        machine = machineObject.AddComponent<RestingMachine>();
        restWaypoint = machineObject.AddComponent<RoomWaypoint>();
        restWaypoint.type = WaypointType.Rest;
        restWaypoint.IsAvailable = true;
        workWaypoint = CreateWaypoint("WorkWaypoint", WaypointType.Work, new Vector3(-6f, 0f, 0f));

        RestingSlot slot = Track(new GameObject("RestingSlot")).AddComponent<RestingSlot>();
        SetPrivateField(slot, "machine", machine);
        SetPrivateField(slot, "logSlotDecisions", false);
        return slot;
    }

    private RoomWaypoint CreateWaypoint(string name, WaypointType type, Vector3 position)
    {
        GameObject go = Track(new GameObject(name));
        go.transform.position = position;
        RoomWaypoint waypoint = go.AddComponent<RoomWaypoint>();
        waypoint.type = type;
        waypoint.IsAvailable = true;
        return waypoint;
    }

    private (RobotBrainNew brain, RobotHeartNew heart, Collider2D collider) CreateRobot(
        string name, RobotRole role, params RoomWaypoint[] knownWaypoints)
    {
        GameObject robot = Track(new GameObject(name));
        robot.AddComponent<RobotMemoryNew>();
        RobotHeartNew heart = robot.AddComponent<RobotHeartNew>();
        RobotBrainNew brain = robot.AddComponent<RobotBrainNew>();
        Collider2D collider = robot.AddComponent<BoxCollider2D>();

        InvokePrivate(heart, "Awake");
        InvokePrivate(brain, "Awake");
        InvokePrivate(brain, "OnEnable");
        InvokePrivate(heart, "OnEnable");

        heart.ConfigureRole(role, resetStack: true);
        brain.Memory.InitializeWaypointAvailability(knownWaypoints);
        return (brain, heart, collider);
    }

    /// <summary>What the Heart does when GoToMachine completes on arrival, then the next task.</summary>
    private static void SimulateArrival(
        (RobotBrainNew brain, RobotHeartNew heart, Collider2D collider) robot,
        RoomWaypoint waypoint,
        RobotTaskType nextTask)
    {
        robot.brain.Memory.SetLastVisitedPoint(waypoint);
        robot.brain.Memory.ChangeConnectionToMachine(true);
        if (robot.heart.CurrentTask == null || robot.heart.CurrentTask.Type != nextTask)
            robot.heart.QueueTask(new RobotTask(nextTask, waypoint));
        Assert.AreEqual(nextTask, robot.heart.CurrentTask.Type, "Precondition: task after arrival.");
    }

    private static CubePickup GetBeltCube(CubeConveyorController conveyor)
    {
        FieldInfo field = typeof(CubeConveyorController).GetField("currentCube", BindingFlags.Instance | BindingFlags.NonPublic);
        return (CubePickup)field.GetValue(conveyor);
    }

    private static int CountCubes() => Object.FindObjectsByType<CubePickup>(FindObjectsSortMode.None).Length;

    private static void InvokeSpawn(FactoryMachine machine) => InvokePrivate(machine, "SpawnCubeIfPossible");

    private static void SetPrivateField(object target, string fieldName, object value)
    {
        FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.IsNotNull(field, $"Field '{fieldName}' not found on {target.GetType().Name}.");
        field.SetValue(target, value);
    }

    private static void InvokePrivate(object target, string methodName, params object[] args)
    {
        MethodInfo method = target.GetType().GetMethod(methodName, BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.IsNotNull(method, $"Method '{methodName}' not found on {target.GetType().Name}.");
        method.Invoke(target, args);
    }
}
