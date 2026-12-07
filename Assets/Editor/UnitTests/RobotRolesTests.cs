using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Robot roles (A_Corriger 2026-12-05/06, points 33, 34 and 37):
/// ally Security Guards switch the level's machines off in order (Spawn, Security, Worker),
/// ally Workers bring cubes to the start room's collector and do nothing at the laboratory,
/// and the factory's Workers keep producing whatever the alarm state.
/// </summary>
public class RobotRolesTests {
    // Far from the origin so objects leaked by other tests never fall within the ally search radii.
    private static readonly Vector2 Origin = new Vector2(-7000f, 6000f);
    private readonly List<Object> created = new List<Object>();
    private RobotAllySettings settings;

    [SetUp]
    public void SetUp() {
        RobotAllyRegistry.Clear();
        SavedRobotAllyRecruiter.StopListening();
        settings = ScriptableObject.CreateInstance<RobotAllySettings>();
        settings.Configure(maxAllies: 4, follow: 2.5f, leash: 12f, gearRadius: 7f, defend: 6f, machineRadius: 6f);
        settings.ConfigureRoles(machinesAnywhere: true, cubeRadius: 10f);
        settings.DisableVisualCue();
        created.Add(settings);
    }

    [TearDown]
    public void TearDown() {
        SavedRobotAllyRecruiter.StopListening();
        RobotAllyRegistry.Clear();
        for (int i = created.Count - 1; i >= 0; i--) {
            if (created[i] != null)
                Object.DestroyImmediate(created[i]);
        }

        created.Clear();
    }

    // ---- 34. Security: machine shutdown order ----

    [Test]
    public void ShutdownRank_SpawnThenSecurityThenWorker() {
        Assert.Less(RobotAllyDecision.MachineShutdownRank(MachineType.SpawningMachine),
            RobotAllyDecision.MachineShutdownRank(MachineType.SecurityMachine));
        Assert.Less(RobotAllyDecision.MachineShutdownRank(MachineType.SecurityMachine),
            RobotAllyDecision.MachineShutdownRank(MachineType.WorkStation));
        Assert.Less(RobotAllyDecision.MachineShutdownRank(MachineType.WorkStation),
            RobotAllyDecision.MachineShutdownRank(MachineType.RestStation));
    }

    [Test]
    public void Guard_TurnsOffSpawnMachinesFirst_ThenSecurity_ThenWorker_WhateverTheDistance() {
        var positions = new List<Vector2> { new Vector2(1f, 0f), new Vector2(30f, 0f), new Vector2(80f, 0f) };
        var types = new List<MachineType> { MachineType.WorkStation, MachineType.SecurityMachine, MachineType.SpawningMachine };
        var noHostile = new List<Vector2>();

        AllyIntent first = RobotAllyDecision.ChooseGuardIntent(Vector2.zero, Vector2.zero, noHostile, positions, types, settings);
        Assert.AreEqual(AllyIntentKind.TurnOffMachine, first.Kind);
        Assert.AreEqual(2, first.TargetIndex, "The Spawn machine goes first, even far away.");

        positions.RemoveAt(2);
        types.RemoveAt(2);
        AllyIntent second = RobotAllyDecision.ChooseGuardIntent(Vector2.zero, Vector2.zero, noHostile, positions, types, settings);
        Assert.AreEqual(1, second.TargetIndex, "Then the Security machine.");

        positions.RemoveAt(1);
        types.RemoveAt(1);
        AllyIntent third = RobotAllyDecision.ChooseGuardIntent(Vector2.zero, Vector2.zero, noHostile, positions, types, settings);
        Assert.AreEqual(0, third.TargetIndex, "The Worker machine comes last.");
    }

    [Test]
    public void Guard_WithinOneType_TakesTheClosestMachine() {
        var positions = new List<Vector2> { new Vector2(40f, 0f), new Vector2(-5f, 0f), new Vector2(2f, 0f) };
        var types = new List<MachineType> { MachineType.SpawningMachine, MachineType.SpawningMachine, MachineType.WorkStation };

        AllyIntent intent = RobotAllyDecision.ChooseGuardIntent(
            Vector2.zero, Vector2.zero, new List<Vector2>(), positions, types, settings);

        Assert.AreEqual(1, intent.TargetIndex);
    }

    [Test]
    public void Guard_OnShutdownErrand_KeepsGoingBeyondTheLeash() {
        var positions = new List<Vector2> { new Vector2(60f, 0f) };
        var types = new List<MachineType> { MachineType.SecurityMachine };

        AllyIntent intent = RobotAllyDecision.ChooseGuardIntent(
            new Vector2(40f, 0f), Vector2.zero, new List<Vector2>(), positions, types, settings);

        Assert.AreEqual(AllyIntentKind.TurnOffMachine, intent.Kind);
    }

    [Test]
    public void Guard_NearThePlayer_DefendsBeforeSwitchingMachinesOff() {
        var hostiles = new List<Vector2> { new Vector2(3f, 0f) };
        var positions = new List<Vector2> { new Vector2(1f, 0f) };
        var types = new List<MachineType> { MachineType.SpawningMachine };

        AllyIntent intent = RobotAllyDecision.ChooseGuardIntent(Vector2.zero, Vector2.zero, hostiles, positions, types, settings);

        Assert.AreEqual(AllyIntentKind.AttackHostile, intent.Kind);
    }

    [Test]
    public void Guard_NearPlayerScope_KeepsTheOrderWithinTheRadius() {
        settings.ConfigureRoles(machinesAnywhere: false, cubeRadius: 10f);
        var positions = new List<Vector2> { new Vector2(2f, 0f), new Vector2(4f, 0f), new Vector2(50f, 0f) };
        var types = new List<MachineType> { MachineType.WorkStation, MachineType.SecurityMachine, MachineType.SpawningMachine };

        AllyIntent intent = RobotAllyDecision.ChooseGuardIntent(
            Vector2.zero, Vector2.zero, new List<Vector2>(), positions, types, settings);

        Assert.AreEqual(1, intent.TargetIndex, "The far Spawn machine is out of scope; Security beats Worker nearby.");
    }

    [Test]
    public void GuardAlly_Think_FollowsTheShutdownOrder_OnRealMachines() {
        RobotStateController player = CreatePlayer(Vector2.zero);
        RobotStateController guard = CreateRobot("AllyGuard", RobotRole.SecurityGuard, new Vector2(1f, 0f));
        BaseMachine worker = CreateMachine<FactoryMachine>("WorkerMachine", MachineType.WorkStation, new Vector2(2f, 0f));
        BaseMachine security = CreateMachine<SecurityMachine>("SecurityMachine", MachineType.SecurityMachine, new Vector2(20f, 0f));
        BaseMachine spawn = CreateMachine<SpawningMachine>("SpawnMachine", MachineType.SpawningMachine, new Vector2(40f, 0f));
        RobotAllyController ally = SavedRobotAllyRecruiter.TryRecruit(guard, settings);
        ally.SetPlayerOverride(player.transform);

        Assert.AreEqual(AllyIntentKind.TurnOffMachine, ally.Think().Kind);
        Assert.AreSame(spawn, ally.CurrentTarget, "Spawn machines first.");

        SetField(typeof(BaseMachine), spawn, "isOn", false);
        ally.Think();
        Assert.AreSame(security, ally.CurrentTarget, "Then Security machines.");

        SetField(typeof(BaseMachine), security, "isOn", false);
        ally.Think();
        Assert.AreSame(worker, ally.CurrentTarget, "Worker machines last.");
    }

    // ---- 33. Worker allies bring cubes to the start room's collector ----

    [Test]
    public void Worker_WithACubeInHand_DeliversItEvenFarFromThePlayer() {
        var collector = new Vector2(-50f, 0f);

        AllyIntent intent = RobotAllyDecision.ChooseWorkerIntent(
            new Vector2(30f, 0f), Vector2.zero, new List<Vector2>(), true, collector, new List<Vector2>(), settings);

        Assert.AreEqual(AllyIntentKind.DeliverCube, intent.Kind);
        Assert.AreEqual(collector, intent.Destination);
    }

    [Test]
    public void Worker_FetchesTheClosestCubeNearThePlayer_BeforeGears() {
        var cubes = new List<Vector2> { new Vector2(40f, 0f), new Vector2(6f, 0f), new Vector2(3f, 0f) };
        var gears = new List<Vector2> { new Vector2(1f, 0f) };

        AllyIntent intent = RobotAllyDecision.ChooseWorkerIntent(
            Vector2.zero, new Vector2(2f, 0f), cubes, false, new Vector2(-20f, 0f), gears, settings);

        Assert.AreEqual(AllyIntentKind.FetchCube, intent.Kind);
        Assert.AreEqual(2, intent.TargetIndex);
    }

    [Test]
    public void Worker_FetchesACubeNearItself_EvenFarFromThePlayer() {
        settings.ConfigureRoles(machinesAnywhere: true, cubeRadius: 6f);
        var self = new Vector2(10f, 0f);
        var cubes = new List<Vector2> { new Vector2(14f, 0f) };

        AllyIntent intent = RobotAllyDecision.ChooseWorkerIntent(
            self, Vector2.zero, cubes, false, new Vector2(-20f, 0f), new List<Vector2>(), settings);

        Assert.AreEqual(AllyIntentKind.FetchCube, intent.Kind);
        Assert.AreEqual(0, intent.TargetIndex);
    }

    [Test]
    public void Worker_IgnoresCubesFarFromBothItselfAndThePlayer() {
        settings.ConfigureRoles(machinesAnywhere: true, cubeRadius: 6f);
        var self = new Vector2(10f, 0f);
        var cubes = new List<Vector2> { new Vector2(30f, 0f), new Vector2(-8f, 0f) };

        AllyIntent intent = RobotAllyDecision.ChooseWorkerIntent(
            self, Vector2.zero, cubes, false, new Vector2(-20f, 0f), new List<Vector2>(), settings);

        Assert.AreNotEqual(AllyIntentKind.FetchCube, intent.Kind);
    }

    [Test]
    public void Worker_WithoutCollector_LeavesCubes_AndPicksGears() {
        var cubes = new List<Vector2> { new Vector2(1f, 0f) };
        var gears = new List<Vector2> { new Vector2(2f, 0f) };

        AllyIntent intent = RobotAllyDecision.ChooseWorkerIntent(Vector2.zero, Vector2.zero, cubes, false, null, gears, settings);

        Assert.AreEqual(AllyIntentKind.CollectGear, intent.Kind);
    }

    [Test]
    public void WorkerAlly_Think_TargetsLooseCube_AndTheStartRoomCollector() {
        RobotStateController player = CreatePlayer(Vector2.zero);
        RobotStateController worker = CreateRobot("AllyWorker", RobotRole.Worker, new Vector2(1f, 0f));
        CubeCollector startCollector = CreateCollector("StartCollector", new Vector2(-30f, 0f), UsageType.Start);
        CreateCollector("EndCollector", new Vector2(2f, 0f), UsageType.End);
        CubePickup cube = CreateCube(new Vector2(4f, 0f));
        RobotAllyController ally = SavedRobotAllyRecruiter.TryRecruit(worker, settings);
        ally.SetPlayerOverride(player.transform);
        ally.LaboratoryOverride = false;

        Assert.AreEqual(AllyIntentKind.FetchCube, ally.Think().Kind);
        Assert.AreSame(cube, ally.CurrentTarget);

        Assert.IsTrue(ally.TakeCube(cube));
        Assert.AreSame(cube, ally.CarriedCube);

        Assert.AreEqual(AllyIntentKind.DeliverCube, ally.Think().Kind);
        Assert.AreSame(startCollector, ally.CurrentTarget, "The start room's collector wins over a closer one.");
    }

    [Test]
    public void WorkerAlly_DeliverCube_HandsTheCubeToTheCollector() {
        RobotStateController worker = CreateRobot("AllyWorker", RobotRole.Worker, Vector2.zero);
        CubeCollector collector = CreateCollector("StartCollector", new Vector2(1f, 0f), UsageType.Start);
        CubePickup cube = CreateCube(new Vector2(0.5f, 0f));
        RobotAllyController ally = SavedRobotAllyRecruiter.TryRecruit(worker, settings);
        Assert.IsTrue(ally.TakeCube(cube));

        UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
        try {
            ally.DeliverCube(collector);
        } finally {
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = false;
        }

        Assert.IsNull(ally.CarriedCube, "The Worker lets the cube go.");
        if (cube != null) {
            // No RunProgressManager in Edit Mode: the collector refuses it, the cube lies on the collector.
            Assert.IsFalse(cube.IsHeld);
            Assert.AreEqual((Vector2)collector.transform.position, (Vector2)cube.transform.position);
        }
    }

    [Test]
    public void WorkerAlly_IgnoresCubesHeldOrClaimedByOthers() {
        CubePickup held = CreateCube(Vector2.zero);
        Rigidbody2D heldBody = held.GetComponent<Rigidbody2D>();
        held.AttachToCarrier(Track(new GameObject("Hand")).transform);
        Assert.IsNotNull(heldBody);

        CubePickup claimed = CreateCube(Vector2.zero);
        WhiteCubeCargo cargo = claimed.gameObject.AddComponent<WhiteCubeCargo>();
        Assert.IsTrue(cargo.TryClaim(claimed, out _));

        CubePickup loose = CreateCube(Vector2.zero);

        Assert.IsFalse(RobotAllyController.IsFetchableCube(held));
        Assert.IsFalse(RobotAllyController.IsFetchableCube(claimed));
        Assert.IsTrue(RobotAllyController.IsFetchableCube(loose));
    }

    [Test]
    public void Allies_AtTheLaboratory_StayWhereTheyAre() {
        RobotStateController player = CreatePlayer(new Vector2(8f, 0f));
        RobotStateController worker = CreateRobot("AllyWorker", RobotRole.Worker, Vector2.zero);
        RobotStateController guard = CreateRobot("AllyGuard", RobotRole.SecurityGuard, Vector2.zero);
        CreateCollector("StartCollector", new Vector2(-3f, 0f), UsageType.Start);
        CreateCube(new Vector2(2f, 0f));
        CreateMachine<SpawningMachine>("SpawnMachine", MachineType.SpawningMachine, new Vector2(3f, 0f));
        RobotAllyController workerAlly = SavedRobotAllyRecruiter.TryRecruit(worker, settings);
        RobotAllyController guardAlly = SavedRobotAllyRecruiter.TryRecruit(guard, settings);
        workerAlly.SetPlayerOverride(player.transform);
        guardAlly.SetPlayerOverride(player.transform);
        workerAlly.LaboratoryOverride = true;
        guardAlly.LaboratoryOverride = true;

        Assert.AreEqual(AllyIntentKind.Idle, workerAlly.Think().Kind);
        Assert.AreEqual(AllyIntentKind.Idle, guardAlly.Think().Kind);
    }

    // ---- 37. Workers always work: production never depends on the alarm ----

    [Test]
    public void FactoryMachine_HasNoDependencyOnTheFactoryAlarm() {
        foreach (FieldInfo field in typeof(FactoryMachine).GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)) {
            Assert.AreNotEqual(typeof(FactoryAlarmStatus), field.FieldType,
                $"FactoryMachine.{field.Name}: Worker production must not depend on the alarm.");
        }
    }

    [Test]
    public void FactoryMachine_KeepsProducing_ThroughEveryAlarmState() {
        FactoryAlarmStatus alarm = ScriptableObject.CreateInstance<FactoryAlarmStatus>();
        created.Add(alarm);
        FactoryMachine machine = CreateProducingMachine(out CubeConveyorController conveyor);
        RobotBrainNew worker = CreateBareWorker("Worker");
        machine.AttachRobot(worker.gameObject);
        InvokePrivate(machine, "SpawnCubeIfPossible");
        Assert.IsNotNull(conveyor.CurrentCube, "Precondition: the machine runs with its worker in the slot.");

        foreach (AlarmState state in new[] { AlarmState.Wanted, AlarmState.Normal, AlarmState.Revolt, AlarmState.Lockdown, AlarmState.Normal }) {
            alarm.CurrentAlarmState = state;
            Assert.IsFalse(conveyor.IsPaused, $"Alarm {state} must not stop the Worker.");
        }

        alarm.ResetForLevel();
        Assert.IsFalse(conveyor.IsPaused, "A level reset of the alarm must not stop the Worker either.");
    }

    [Test]
    public void FactoryMachine_StopsOnlyWhenOff_OrWhenTheWorkerLeavesItsSlot() {
        FactoryMachine machine = CreateProducingMachine(out CubeConveyorController conveyor);
        RobotBrainNew worker = CreateBareWorker("Worker");
        machine.AttachRobot(worker.gameObject);
        InvokePrivate(machine, "SpawnCubeIfPossible");

        machine.NotifyWorkerLeftSlot(worker);
        Assert.IsTrue(conveyor.IsPaused, "Paused while the worker is out of its slot.");
        machine.NotifyWorkerReturnedToSlot(worker);
        Assert.IsFalse(conveyor.IsPaused, "Resumes when the worker comes back on its own.");

        machine.PowerOff();
        Assert.IsTrue(conveyor.IsPaused, "A switched-off machine stops.");
    }

    // ---- Helpers ----

    private RobotStateController CreateRobot(string name, RobotRole role, Vector2 position) {
        GameObject robot = Track(new GameObject(name));
        robot.transform.position = Origin + position;
        robot.AddComponent<RobotMemoryNew>();
        RobotHeartNew heart = robot.AddComponent<RobotHeartNew>();
        RobotStateController state = robot.AddComponent<RobotStateController>();
        robot.AddComponent<RobotBrainNew>();
        heart.ConfigureRole(role, resetStack: false);
        return state;
    }

    private RobotStateController CreatePlayer(Vector2 position) {
        GameObject player = Track(new GameObject("Player"));
        player.transform.position = Origin + position;
        RobotStateController state = player.AddComponent<RobotStateController>();
        player.AddComponent<PlayerBrain>();
        return state;
    }

    private T CreateMachine<T>(string name, MachineType type, Vector2 position) where T : BaseMachine {
        GameObject machineObject = Track(new GameObject(name));
        machineObject.transform.position = Origin + position;
        machineObject.AddComponent<MeshRenderer>();
        T machine = machineObject.AddComponent<T>();
        SetField(typeof(BaseMachine), machine, "machineType", type);
        return machine;
    }

    private CubeCollector CreateCollector(string name, Vector2 position, UsageType usage) {
        GameObject roomObject = Track(new GameObject(name + "Room"));
        RoomManager room = roomObject.AddComponent<RoomManager>();
        room.roomProperties = roomObject.AddComponent<RoomProperties>();
        room.roomProperties.usageType = usage;

        GameObject collectorObject = new GameObject(name);
        collectorObject.transform.SetParent(roomObject.transform);
        collectorObject.transform.position = Origin + position;
        collectorObject.AddComponent<BoxCollider2D>();
        return collectorObject.AddComponent<CubeCollector>();
    }

    private CubePickup CreateCube(Vector2 position) {
        GameObject cubeObject = Track(new GameObject("Cube"));
        cubeObject.transform.position = Origin + position;
        cubeObject.AddComponent<BoxCollider2D>();
        CubePickup cube = cubeObject.AddComponent<CubePickup>();
        cubeObject.GetComponent<Rigidbody2D>().gravityScale = 0f;
        // Awake does not run in Edit Mode: it caches the body and the joint used by the grab.
        InvokePrivate(cube, "Awake");
        return cube;
    }

    private FactoryMachine CreateProducingMachine(out CubeConveyorController conveyor) {
        GameObject machineObject = Track(new GameObject("WorkingDesk"));
        FactoryMachine machine = machineObject.AddComponent<FactoryMachine>();

        GameObject cubeTemplate = Track(new GameObject("CubeTemplate"));
        cubeTemplate.AddComponent<CubePickup>();
        cubeTemplate.GetComponent<Rigidbody2D>().gravityScale = 0f;

        GameObject spawnerObject = Track(new GameObject("CubeSpawner"));
        CubeSpawner spawner = spawnerObject.AddComponent<CubeSpawner>();
        SetField(typeof(CubeSpawner), spawner, "normalCubePrefab", cubeTemplate.GetComponent<CubePickup>());

        GameObject conveyorObject = Track(new GameObject("Conveyor"));
        conveyor = conveyorObject.AddComponent<CubeConveyorController>();
        Transform spawnPoint = new GameObject("SpawnPoint").transform;
        spawnPoint.SetParent(conveyorObject.transform);
        Transform exitPoint = new GameObject("ExitPoint").transform;
        exitPoint.SetParent(conveyorObject.transform);
        exitPoint.position = new Vector3(5f, 0f, 0f);
        SetField(typeof(CubeConveyorController), conveyor, "spawnPoint", spawnPoint);
        SetField(typeof(CubeConveyorController), conveyor, "exitPoint", exitPoint);
        SetField(typeof(CubeConveyorController), conveyor, "cubeSpawner", spawner);

        SetField(typeof(FactoryMachine), machine, "cubeConveyorController", conveyor);
        InvokePrivate(machine, "SubscribeConveyorEvents");
        return machine;
    }

    private RobotBrainNew CreateBareWorker(string name) {
        GameObject workerObject = Track(new GameObject(name));
        workerObject.AddComponent<RobotMemoryNew>();
        RobotHeartNew heart = workerObject.AddComponent<RobotHeartNew>();
        workerObject.AddComponent<RobotStateController>();
        RobotBrainNew brain = workerObject.AddComponent<RobotBrainNew>();
        heart.ConfigureRole(RobotRole.Worker);
        return brain;
    }

    private GameObject Track(GameObject gameObject) {
        created.Add(gameObject);
        return gameObject;
    }

    private static void SetField(System.Type type, object target, string name, object value) {
        FieldInfo field = type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        Assert.IsNotNull(field, $"Missing field {type.Name}.{name}");
        field.SetValue(target, value);
    }

    private static void InvokePrivate(object target, string methodName) {
        MethodInfo method = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(method, $"Missing method {target.GetType().Name}.{methodName}");
        method.Invoke(target, null);
    }
}
