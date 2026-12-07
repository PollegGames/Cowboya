using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Saved Workers and Security Guards become allies: recruitment, target choice, and no friendly fire.
/// </summary>
public class RobotAllyTests {
    // Far from the origin so objects leaked by other tests never fall within the ally search radii.
    private static readonly Vector2 Origin = new Vector2(5000f, 5000f);
    private readonly List<Object> created = new List<Object>();
    private RobotAllySettings settings;

    [SetUp]
    public void SetUp() {
        RobotAllyRegistry.Clear();
        SavedRobotAllyRecruiter.StopListening();
        settings = ScriptableObject.CreateInstance<RobotAllySettings>();
        settings.Configure(maxAllies: 4, follow: 2.5f, leash: 12f, gearRadius: 7f, defend: 6f, machineRadius: 6f);
        settings.DisableVisualCue();
        created.Add(settings);
    }

    [TearDown]
    public void TearDown() {
        SavedRobotAllyRecruiter.StopListening();
        RobotAllyRegistry.Clear();
        foreach (Object item in created) {
            if (item != null)
                Object.DestroyImmediate(item);
        }

        created.Clear();
    }

    // ---- Recruitment ----

    [Test]
    public void SavedWorker_BecomesAlly_AndPausesEnemyBrain() {
        RobotStateController worker = CreateRobot("Worker", RobotRole.Worker, Vector2.zero);
        RobotHeartNew heart = worker.GetComponent<RobotHeartNew>();
        RobotBrainNew brain = worker.GetComponent<RobotBrainNew>();

        RobotAllyController ally = SavedRobotAllyRecruiter.TryRecruit(worker, settings);

        Assert.IsNotNull(ally);
        Assert.IsTrue(ally.IsAlly);
        Assert.IsTrue(RobotAllegiance.IsAlly(worker));
        Assert.IsFalse(heart.enabled, "The enemy task stack must stop driving the body.");
        Assert.IsFalse(brain.enabled, "The enemy planner must stop.");
        Assert.AreEqual(1, RobotAllyRegistry.Count);
    }

    [Test]
    public void MarkAsSaved_WhileListening_RecruitsSecurityGuard() {
        RobotStateController guard = CreateRobot("Guard", RobotRole.SecurityGuard, Vector2.zero);
        SavedRobotAllyRecruiter.StartListening();

        guard.MarkAsSaved();

        Assert.IsTrue(RobotAllegiance.IsAlly(guard));
        Assert.AreEqual(RobotRole.SecurityGuard, guard.GetComponent<RobotAllyController>().Role);
    }

    [Test]
    public void SavedFollowerOrBoss_IsNotRecruited() {
        RobotStateController follower = CreateRobot("Follower", RobotRole.Follower, Vector2.zero);
        RobotStateController boss = CreateRobot("Boss", RobotRole.Boss, Vector2.zero);

        Assert.IsNull(SavedRobotAllyRecruiter.TryRecruit(follower, settings));
        Assert.IsNull(SavedRobotAllyRecruiter.TryRecruit(boss, settings));
        Assert.IsFalse(RobotAllegiance.IsAlly(follower));
        Assert.AreEqual(0, RobotAllyRegistry.Count);
    }

    [Test]
    public void DeadRobot_IsNotRecruited() {
        RobotStateController worker = CreateRobot("DeadWorker", RobotRole.Worker, Vector2.zero);
        worker.SetInitialDeadState();

        Assert.IsNull(SavedRobotAllyRecruiter.TryRecruit(worker, settings));
    }

    [Test]
    public void Recruitment_StopsAtMaxActiveAllies() {
        settings.Configure(maxAllies: 2, follow: 2.5f, leash: 12f, gearRadius: 7f, defend: 6f, machineRadius: 6f);

        Assert.IsNotNull(SavedRobotAllyRecruiter.TryRecruit(CreateRobot("W1", RobotRole.Worker, Vector2.zero), settings));
        Assert.IsNotNull(SavedRobotAllyRecruiter.TryRecruit(CreateRobot("W2", RobotRole.Worker, Vector2.zero), settings));
        RobotStateController third = CreateRobot("W3", RobotRole.Worker, Vector2.zero);

        Assert.IsNull(SavedRobotAllyRecruiter.TryRecruit(third, settings));
        Assert.IsFalse(RobotAllegiance.IsAlly(third));
        Assert.AreEqual(2, RobotAllyRegistry.Count);
    }

    [Test]
    public void ReleaseAlly_RestoresEnemyBrain() {
        RobotStateController worker = CreateRobot("Worker", RobotRole.Worker, Vector2.zero);
        RobotAllyController ally = SavedRobotAllyRecruiter.TryRecruit(worker, settings);

        ally.ReleaseAlly();

        Assert.IsFalse(ally.IsAlly);
        Assert.IsTrue(worker.GetComponent<RobotHeartNew>().enabled);
        Assert.IsTrue(worker.GetComponent<RobotBrainNew>().enabled);
        Assert.AreEqual(0, RobotAllyRegistry.Count);
    }

    // ---- Decision rules ----

    [Test]
    public void Worker_PicksClosestGearNearPlayer_IgnoresGearFarFromPlayer() {
        var gears = new List<Vector2> { new Vector2(30f, 0f), new Vector2(4f, 0f), new Vector2(2f, 0f) };

        AllyIntent intent = RobotAllyDecision.ChooseWorkerIntent(Vector2.zero, new Vector2(3f, 0f), gears, settings);

        Assert.AreEqual(AllyIntentKind.CollectGear, intent.Kind);
        Assert.AreEqual(2, intent.TargetIndex, "Closest gear to the worker among those near the player.");
    }

    [Test]
    public void Worker_WithoutGear_FollowsWhenFar_IdlesWhenClose() {
        var none = new List<Vector2>();

        Assert.AreEqual(AllyIntentKind.Follow,
            RobotAllyDecision.ChooseWorkerIntent(Vector2.zero, new Vector2(6f, 0f), none, settings).Kind);
        Assert.AreEqual(AllyIntentKind.Idle,
            RobotAllyDecision.ChooseWorkerIntent(Vector2.zero, new Vector2(1f, 0f), none, settings).Kind);
    }

    [Test]
    public void Ally_BeyondLeash_ComesBackBeforeAnyTask() {
        var gears = new List<Vector2> { new Vector2(20f, 0f) };

        AllyIntent intent = RobotAllyDecision.ChooseWorkerIntent(Vector2.zero, new Vector2(20f, 1f), gears, settings);

        Assert.AreEqual(AllyIntentKind.Follow, intent.Kind);
    }

    [Test]
    public void Guard_DefendsPlayer_BeforeTurningMachinesOff() {
        var hostiles = new List<Vector2> { new Vector2(9f, 0f), new Vector2(4f, 0f) };
        var machines = new List<Vector2> { new Vector2(1f, 0f) };

        AllyIntent intent = RobotAllyDecision.ChooseGuardIntent(Vector2.zero, new Vector2(5f, 0f), hostiles, machines, settings);

        Assert.AreEqual(AllyIntentKind.AttackHostile, intent.Kind);
        Assert.AreEqual(1, intent.TargetIndex, "The hostile closest to the player is engaged first.");
    }

    [Test]
    public void Guard_WithoutHostileNearPlayer_TurnsOffNearbyMachine() {
        var hostiles = new List<Vector2> { new Vector2(40f, 0f) };
        var machines = new List<Vector2> { new Vector2(3f, 0f) };

        AllyIntent intent = RobotAllyDecision.ChooseGuardIntent(Vector2.zero, new Vector2(1f, 0f), hostiles, machines, settings);

        Assert.AreEqual(AllyIntentKind.TurnOffMachine, intent.Kind);
        Assert.AreEqual(0, intent.TargetIndex);
    }

    // ---- Allegiance and friendly fire ----

    [Test]
    public void HostileTarget_ExcludesPlayerAlliesWorkersAndDeadRobots() {
        RobotStateController player = CreatePlayer(Vector2.zero);
        RobotStateController otherAlly = CreateRobot("OtherAlly", RobotRole.SecurityGuard, Vector2.zero);
        SavedRobotAllyRecruiter.TryRecruit(otherAlly, settings);
        RobotStateController enemyWorker = CreateRobot("EnemyWorker", RobotRole.Worker, Vector2.zero);
        RobotStateController deadGuard = CreateRobot("DeadGuard", RobotRole.SecurityGuard, Vector2.zero);
        deadGuard.SetInitialDeadState();
        RobotStateController enemyGuard = CreateRobot("EnemyGuard", RobotRole.SecurityGuard, Vector2.zero);
        RobotStateController follower = CreateRobot("Follower", RobotRole.Follower, Vector2.zero);

        Assert.IsFalse(RobotAllegiance.IsHostileTarget(player, settings));
        Assert.IsFalse(RobotAllegiance.IsHostileTarget(otherAlly, settings));
        Assert.IsFalse(RobotAllegiance.IsHostileTarget(enemyWorker, settings));
        Assert.IsFalse(RobotAllegiance.IsHostileTarget(deadGuard, settings));
        Assert.IsTrue(RobotAllegiance.IsHostileTarget(enemyGuard, settings));
        Assert.IsTrue(RobotAllegiance.IsHostileTarget(follower, settings));
    }

    [Test]
    public void GuardAlly_Think_TargetsEnemy_NeverPlayerOrOtherAlly() {
        RobotStateController player = CreatePlayer(Vector2.zero);
        RobotStateController guard = CreateRobot("AllyGuard", RobotRole.SecurityGuard, new Vector2(1f, 0f));
        RobotStateController otherAlly = CreateRobot("OtherAlly", RobotRole.Worker, new Vector2(0.5f, 0f));
        CreateRobot("EnemyWorker", RobotRole.Worker, new Vector2(1.5f, 0f));
        RobotStateController enemyGuard = CreateRobot("EnemyGuard", RobotRole.SecurityGuard, new Vector2(3f, 0f));
        RobotAllyController ally = SavedRobotAllyRecruiter.TryRecruit(guard, settings);
        SavedRobotAllyRecruiter.TryRecruit(otherAlly, settings);
        ally.SetPlayerOverride(player.transform);

        AllyIntent intent = ally.Think();

        Assert.AreEqual(AllyIntentKind.AttackHostile, intent.Kind);
        Assert.AreSame(enemyGuard, ally.CurrentTarget);
    }

    [Test]
    public void GuardAlly_Think_WithOnlyFriendsAround_DoesNotAttack() {
        RobotStateController player = CreatePlayer(Vector2.zero);
        RobotStateController guard = CreateRobot("AllyGuard", RobotRole.SecurityGuard, new Vector2(1f, 0f));
        RobotStateController otherAlly = CreateRobot("OtherAlly", RobotRole.SecurityGuard, new Vector2(0.5f, 0f));
        RobotAllyController ally = SavedRobotAllyRecruiter.TryRecruit(guard, settings);
        SavedRobotAllyRecruiter.TryRecruit(otherAlly, settings);
        ally.SetPlayerOverride(player.transform);

        AllyIntent intent = ally.Think();

        Assert.AreNotEqual(AllyIntentKind.AttackHostile, intent.Kind);
        // The Guard may head for a powered machine anywhere in the level (shutdown order), never for a friend.
        Assert.IsNotInstanceOf<RobotStateController>(ally.CurrentTarget);
    }

    [Test]
    public void GuardAlly_Think_TargetsPoweredMachineNearPlayer() {
        RobotStateController player = CreatePlayer(Vector2.zero);
        RobotStateController guard = CreateRobot("AllyGuard", RobotRole.SecurityGuard, new Vector2(1f, 0f));
        FactoryMachine machine = Track(new GameObject("Machine")).AddComponent<FactoryMachine>();
        machine.transform.position = Origin + new Vector2(3f, 0f);
        RobotAllyController ally = SavedRobotAllyRecruiter.TryRecruit(guard, settings);
        ally.SetPlayerOverride(player.transform);

        AllyIntent intent = ally.Think();

        Assert.AreEqual(AllyIntentKind.TurnOffMachine, intent.Kind);
        Assert.AreSame(machine, ally.CurrentTarget);
    }

    [Test]
    public void WorkerAlly_Think_TargetsGearNearPlayer() {
        RobotStateController player = CreatePlayer(Vector2.zero);
        RobotStateController worker = CreateRobot("AllyWorker", RobotRole.Worker, new Vector2(1f, 0f));
        GearPickup gear = Track(new GameObject("Gear")).AddComponent<GearPickup>();
        gear.transform.position = Origin + new Vector2(4f, 0f);
        RobotAllyController ally = SavedRobotAllyRecruiter.TryRecruit(worker, settings);
        ally.SetPlayerOverride(player.transform);

        AllyIntent intent = ally.Think();

        Assert.AreEqual(AllyIntentKind.CollectGear, intent.Kind);
        Assert.AreSame(gear, ally.CurrentTarget);
    }

    [Test]
    public void AttackHitbox_NoFriendlyFire_BetweenPlayerAndAllies() {
        RobotStateController player = CreatePlayer(Vector2.zero);
        RobotStateController allyA = CreateRobot("AllyA", RobotRole.SecurityGuard, Vector2.zero);
        RobotStateController allyB = CreateRobot("AllyB", RobotRole.Worker, Vector2.zero);
        RobotStateController enemy = CreateRobot("Enemy", RobotRole.SecurityGuard, Vector2.zero);
        SavedRobotAllyRecruiter.TryRecruit(allyA, settings);
        SavedRobotAllyRecruiter.TryRecruit(allyB, settings);

        Assert.IsFalse(AttackHitbox.CanDamage(allyA, player), "An ally never hurts the player.");
        Assert.IsFalse(AttackHitbox.CanDamage(allyA, allyB), "Allies never hurt each other.");
        Assert.IsFalse(AttackHitbox.CanDamage(player, allyA), "The player's swings spare allies.");
        Assert.IsFalse(AttackHitbox.CanDamage(allyA, allyA));
        Assert.IsTrue(AttackHitbox.CanDamage(allyA, enemy));
        Assert.IsTrue(AttackHitbox.CanDamage(enemy, allyA));
        Assert.IsTrue(AttackHitbox.CanDamage(enemy, player));
    }

    [Test]
    public void AllyDeath_IsNotCountedAsPlayerKill() {
        var victory = ScriptableObject.CreateInstance<VictorySetup>();
        created.Add(victory);
        FactoryManager manager = Track(new GameObject("FactoryManager")).AddComponent<FactoryManager>();
        typeof(FactoryManager)
            .GetField("victorySetup", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(manager, victory);
        MethodInfo handleKilled = typeof(FactoryManager)
            .GetMethod("HandleRobotKilled", BindingFlags.Instance | BindingFlags.NonPublic);
        RobotStateController ally = CreateRobot("Ally", RobotRole.Worker, Vector2.zero);
        SavedRobotAllyRecruiter.TryRecruit(ally, settings);
        RobotStateController enemy = CreateRobot("Enemy", RobotRole.Worker, Vector2.zero);

        handleKilled.Invoke(manager, new object[] { ally });
        Assert.AreEqual(0, victory.currentKilled);

        handleKilled.Invoke(manager, new object[] { enemy });
        Assert.AreEqual(1, victory.currentKilled);
    }

    // ---- Guard ally hunts the boss ----

    [Test]
    public void GuardAlly_GoesForTheBoss_EvenFarFromThePlayer() {
        var noHostile = new List<Vector2>();
        var bosses = new List<Vector2> { new Vector2(80f, 0f) };

        AllyIntent intent = RobotAllyDecision.ChooseGuardIntent(
            Vector2.zero, new Vector2(-30f, 0f), noHostile, bosses, null, null, settings);

        Assert.AreEqual(AllyIntentKind.AttackBoss, intent.Kind);
        Assert.AreEqual(0, intent.TargetIndex);
    }

    [Test]
    public void GuardAlly_DefendsThePlayer_BeforeHuntingTheBoss() {
        var hostiles = new List<Vector2> { new Vector2(2f, 0f) };
        var bosses = new List<Vector2> { new Vector2(80f, 0f) };

        AllyIntent intent = RobotAllyDecision.ChooseGuardIntent(
            Vector2.zero, Vector2.zero, hostiles, bosses, null, null, settings);

        Assert.AreEqual(AllyIntentKind.AttackHostile, intent.Kind);
    }

    [Test]
    public void GuardAlly_TargetsOnlyALivingEnemyBoss() {
        RobotStateController boss = CreateRobot("Boss", RobotRole.Boss, Vector2.zero);
        RobotStateController guard = CreateRobot("Guard", RobotRole.SecurityGuard, Vector2.zero);

        Assert.IsTrue(RobotAllyController.IsLivingBoss(boss));
        Assert.IsFalse(RobotAllyController.IsLivingBoss(guard));

        boss.SetInitialDeadState();
        Assert.IsFalse(RobotAllyController.IsLivingBoss(boss), "A dead boss is left alone.");
    }

    [Test]
    public void GuardAlly_HitsTheBoss_ButNeverAWorker() {
        RobotStateController guard = CreateRobot("AllyGuard", RobotRole.SecurityGuard, Vector2.zero);
        RobotStateController boss = CreateRobot("Boss", RobotRole.Boss, new Vector2(2f, 0f));
        RobotStateController worker = CreateRobot("EnemyWorker", RobotRole.Worker, new Vector2(1f, 0f));
        Assert.IsNotNull(SavedRobotAllyRecruiter.TryRecruit(guard, settings));

        Assert.IsTrue(AttackHitbox.CanDamage(guard, boss));
        Assert.IsFalse(AttackHitbox.CanDamage(guard, worker), "A Worker standing in the swing is not hurt.");
        Assert.IsTrue(AttackHitbox.CanDamage(boss, worker), "Enemies keep their own rules.");
    }

    // ---- Security Guard rescue ----

    [Test]
    public void RescueRule_GuardWithoutPoweredMachine_IsSavedEvenWhileChasing() {
        Assert.IsTrue(FollowEnemyTriggerHandler.IsRescuable(
            RobotRole.SecurityGuard, RobotTaskType.ChasePlayer, BrainOption.MachineUnavailable | BrainOption.PlayerDetected));
        Assert.IsFalse(FollowEnemyTriggerHandler.IsRescuable(
            RobotRole.SecurityGuard, RobotTaskType.ChasePlayer, BrainOption.PlayerDetected),
            "A guard that still has a powered machine is not out of work.");
        Assert.IsFalse(FollowEnemyTriggerHandler.IsRescuable(
            RobotRole.Worker, RobotTaskType.Flee, BrainOption.MachineUnavailable),
            "Workers are saved when they head home.");
        Assert.IsTrue(FollowEnemyTriggerHandler.IsRescuable(RobotRole.Worker, RobotTaskType.ReturnHome, BrainOption.None));
        Assert.IsFalse(FollowEnemyTriggerHandler.IsRescuable(RobotRole.Boss, RobotTaskType.ReturnHome, BrainOption.None));
    }

    [Test]
    public void RescueRoom_AnywhereBetweenTheDoorsCounts() {
        var waypoints = new List<RoomWaypoint>();
        foreach (float x in new[] { 3.5f, 23.4f, 42.3f }) {
            GameObject waypointObject = Track(new GameObject("Waypoint"));
            waypointObject.transform.position = new Vector3(x, 58.5f, 0f);
            waypoints.Add(waypointObject.AddComponent<RoomWaypoint>());
        }

        Assert.IsTrue(FollowEnemyTriggerHandler.IsInsideRoom(new Vector2(36f, 59.4f), waypoints),
            "A guard stopped at the player near the door is in the start room.");
        Assert.IsFalse(FollowEnemyTriggerHandler.IsInsideRoom(new Vector2(45f, 59f), waypoints), "Past the door.");
        Assert.IsFalse(FollowEnemyTriggerHandler.IsInsideRoom(new Vector2(20f, 47f), waypoints), "Floor below.");
    }

    [Test]
    public void SecurityGuardPrefab_CanBeSaved() {
        GameObject prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Resources/Prefabs/Robots/SecurityGuard/SecurityGuard.prefab");
        Assert.IsNotNull(prefab);

        FollowEnemyTriggerHandler handler = prefab.GetComponent<FollowEnemyTriggerHandler>();
        Assert.IsNotNull(handler, "Without the rescue handler a Security Guard can never be saved.");
        Assert.IsNotNull(handler.roomsZone, "The rescue handler needs the zone that detects the rooms.");
        Assert.AreNotEqual(0, handler.roomsZone.detectionLayer.value);
    }

    // ---- Saved robots stay saved ----

    [Test]
    public void StuckAlly_IsNotRecycledIntoThePool() {
        RobotStateController worker = CreateRobot("StuckWorker", RobotRole.Worker, Vector2.zero);
        RobotAllyController ally = SavedRobotAllyRecruiter.TryRecruit(worker, settings);
        RobotBodyMaintenance maintenance = worker.gameObject.AddComponent<RobotBodyMaintenance>();

        Assert.IsFalse(RobotBodyMaintenance.ShouldRespawnWhenStuck(isBoss: false, isAlly: true));
        maintenance.OnStuck(worker, isBoss: false);

        Assert.IsTrue(worker.gameObject.activeSelf, "A stuck ally stays in the level.");
        Assert.IsTrue(ally.IsAlly, "A stuck ally stays an ally (it would come back as an enemy to save again).");
    }

    [Test]
    public void SavedRobot_StaysSaved_AfterFaintingAndStandingUp() {
        RobotStateController worker = CreateRobot("SavedWorker", RobotRole.Worker, Vector2.zero);
        worker.MarkAsSaved();

        worker.UpdateState(RobotState.Faint);
        worker.UpdateState(RobotState.Alive);

        Assert.IsTrue(worker.IsSaved, "Fainting does not make a saved robot savable again.");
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

    private GameObject Track(GameObject gameObject) {
        created.Add(gameObject);
        return gameObject;
    }
}
