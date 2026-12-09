using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// The replacement-rule table of the population and how the population applies it.
/// </summary>
public class RobotReplacementRulesTests {
    private static readonly RobotRole[] EnemyRolesButBoss = {
        RobotRole.SecurityGuard, RobotRole.WorkerSpawner, RobotRole.Follower,
        RobotRole.Collector, RobotRole.WorkerCollector, RobotRole.SecurityReception
    };

    private readonly List<Object> created = new List<Object>();
    private readonly List<GameObject> released = new List<GameObject>();
    private readonly List<(RobotRole Role, RobotSide Side, RobotSpawnPlace Place, RobotSpawnReason Reason)> built = new();
    private RobotPopulation population;

    [SetUp]
    public void SetUp() {
        population = new RobotPopulation(new FakeSpawnHost(this), robot => released.Add(robot));
    }

    [TearDown]
    public void TearDown() {
        RobotPopulation.ClearCurrent(population);
        foreach (Object item in created) {
            if (item != null)
                Object.DestroyImmediate(item);
        }

        created.Clear();
        released.Clear();
        built.Clear();
    }

    // ---- The table ----

    [Test]
    public void StuckEnemyWorker_IsReplacedAtItsHome() {
        Assert.AreEqual(RobotReplacement.SameRoleAtHome,
            RobotReplacementRules.Decide(RobotRole.Worker, RobotSide.Enemy, RobotDespawnReason.Stuck));
    }

    [Test]
    public void OtherStuckEnemies_KeepTodaysWorkerAtARandomPoint() {
        foreach (RobotRole role in EnemyRolesButBoss)
            Assert.AreEqual(RobotReplacement.WorkerAnywhere,
                RobotReplacementRules.Decide(role, RobotSide.Enemy, RobotDespawnReason.Stuck), role.ToString());
    }

    [Test]
    public void KilledCollectedReleasedOrUnloaded_AreNeverReplaced() {
        RobotDespawnReason[] reasons = {
            RobotDespawnReason.Dead, RobotDespawnReason.Collected,
            RobotDespawnReason.ReleasedAlly, RobotDespawnReason.LevelUnloaded
        };
        foreach (RobotDespawnReason reason in reasons) {
            Assert.AreEqual(RobotReplacement.None,
                RobotReplacementRules.Decide(RobotRole.Worker, RobotSide.Enemy, reason), reason.ToString());
        }
    }

    [Test]
    public void BossAndAllies_AreNeverReplaced() {
        foreach (RobotDespawnReason reason in System.Enum.GetValues(typeof(RobotDespawnReason))) {
            Assert.AreEqual(RobotReplacement.None,
                RobotReplacementRules.Decide(RobotRole.Boss, RobotSide.Enemy, reason), "Boss " + reason);
            Assert.AreEqual(RobotReplacement.None,
                RobotReplacementRules.Decide(RobotRole.Worker, RobotSide.Ally, reason), "Ally " + reason);
            Assert.AreEqual(RobotReplacement.None,
                RobotReplacementRules.Decide(RobotRole.SecurityGuard, RobotSide.Ally, reason), "Ally guard " + reason);
        }
    }

    [Test]
    public void BossAndAllies_StayWhenStuck_OtherEnemiesLeave() {
        Assert.IsFalse(RobotReplacementRules.LeavesWhenStuck(RobotRole.Boss, RobotSide.Enemy));
        Assert.IsFalse(RobotReplacementRules.LeavesWhenStuck(RobotRole.Worker, RobotSide.Ally));
        Assert.IsTrue(RobotReplacementRules.LeavesWhenStuck(RobotRole.Worker, RobotSide.Enemy));
        foreach (RobotRole role in EnemyRolesButBoss)
            Assert.IsTrue(RobotReplacementRules.LeavesWhenStuck(role, RobotSide.Enemy), role.ToString());
    }

    [Test]
    public void BodyMaintenanceGuards_FollowTheTable() {
        Assert.IsFalse(RobotBodyMaintenance.ShouldRespawnWhenStuck(isBoss: true));
        Assert.IsTrue(RobotBodyMaintenance.ShouldRespawnWhenStuck(isBoss: false));
        Assert.IsFalse(RobotBodyMaintenance.ShouldRespawnWhenStuck(isBoss: false, isAlly: true));
    }

    // ---- The population applies it ----

    [Test]
    public void StuckWorker_ComesBackAtItsHome_AndItsBodyIsReleased() {
        RoomWaypoint home = CreateObject("Work point").AddComponent<RoomWaypoint>();
        GameObject worker = population.Spawn(RobotRole.Worker, RobotSide.Enemy, RobotSpawnPlace.At(home), RobotSpawnReason.LevelSetup);
        built.Clear();

        population.Despawn(worker, RobotDespawnReason.Stuck);

        Assert.AreEqual(1, built.Count);
        Assert.AreEqual(RobotRole.Worker, built[0].Role);
        Assert.AreSame(home, built[0].Place.Waypoint);
        Assert.AreEqual(RobotSpawnReason.Replacement, built[0].Reason);
        CollectionAssert.AreEqual(new[] { worker }, released);
        Assert.AreEqual(1, population.CountOf(RobotRole.Worker, RobotSide.Enemy), "The replacement takes its place.");
    }

    [Test]
    public void StuckWorkerWithoutHome_ComesBackAnywhere() {
        GameObject worker = population.Spawn(RobotRole.Worker, RobotSide.Enemy, RobotSpawnPlace.Anywhere, RobotSpawnReason.Replacement);
        built.Clear();

        population.Despawn(worker, RobotDespawnReason.Stuck);

        Assert.AreEqual(1, built.Count);
        Assert.IsTrue(built[0].Place.IsAnywhere);
    }

    [Test]
    public void StuckGuard_IsStillReplacedByAWorkerAnywhere() {
        RoomWaypoint post = CreateObject("Security point").AddComponent<RoomWaypoint>();
        GameObject guard = population.Spawn(RobotRole.SecurityGuard, RobotSide.Enemy, RobotSpawnPlace.At(post), RobotSpawnReason.LevelSetup);
        built.Clear();

        population.Despawn(guard, RobotDespawnReason.Stuck);

        Assert.AreEqual(1, built.Count);
        Assert.AreEqual(RobotRole.Worker, built[0].Role);
        Assert.IsTrue(built[0].Place.IsAnywhere);
    }

    [Test]
    public void KilledWorker_IsNotReplaced() {
        GameObject worker = population.Spawn(RobotRole.Worker, RobotSide.Enemy, RobotSpawnPlace.Anywhere, RobotSpawnReason.LevelSetup);
        built.Clear();

        worker.GetComponent<RobotStateController>().UpdateState(RobotState.Dead);
        population.Despawn(worker, RobotDespawnReason.Collected);

        CollectionAssert.IsEmpty(built);
        Assert.AreEqual(0, population.CountOf(RobotRole.Worker, RobotSide.Enemy));
    }

    [Test]
    public void StuckWorker_ThroughBodyMaintenance_UsesThePopulation() {
        RoomWaypoint home = CreateObject("Work point").AddComponent<RoomWaypoint>();
        GameObject worker = population.Spawn(RobotRole.Worker, RobotSide.Enemy, RobotSpawnPlace.At(home), RobotSpawnReason.LevelSetup);
        RobotBodyMaintenance maintenance = worker.AddComponent<RobotBodyMaintenance>();
        RobotPopulation.SetCurrent(population);
        built.Clear();

        maintenance.OnStuck(maintenance, isBoss: false);

        Assert.AreEqual(1, population.DespawnCount(RobotDespawnReason.Stuck));
        Assert.AreEqual(1, built.Count);
        Assert.AreSame(home, built[0].Place.Waypoint);
        CollectionAssert.AreEqual(new[] { worker }, released);
    }

    [Test]
    public void StuckBoss_ThroughBodyMaintenance_StaysInThePopulation() {
        GameObject boss = population.Spawn(RobotRole.Boss, RobotSide.Enemy, RobotSpawnPlace.Anywhere, RobotSpawnReason.LevelSetup);
        RobotBodyMaintenance maintenance = boss.AddComponent<RobotBodyMaintenance>();
        RobotPopulation.SetCurrent(population);
        built.Clear();

        maintenance.OnStuck(maintenance, isBoss: true);

        Assert.IsTrue(population.Contains(boss));
        CollectionAssert.IsEmpty(built);
        CollectionAssert.IsEmpty(released);
    }

    // ---- Helpers ----

    private GameObject CreateObject(string objectName) {
        var gameObject = new GameObject(objectName);
        created.Add(gameObject);
        return gameObject;
    }

    private sealed class FakeSpawnHost : IRobotSpawnHost {
        private readonly RobotReplacementRulesTests owner;

        public FakeSpawnHost(RobotReplacementRulesTests owner) {
            this.owner = owner;
        }

        public GameObject BuildRobot(RobotRole role, RobotSide side, RobotSpawnPlace place, RobotSpawnReason reason) {
            owner.built.Add((role, side, place, reason));
            GameObject robot = owner.CreateObject("Robot " + role);
            robot.AddComponent<RobotMemoryNew>();
            robot.AddComponent<RobotHeartNew>().ConfigureRole(role);
            robot.AddComponent<RobotStateController>();
            return robot;
        }
    }
}
