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
