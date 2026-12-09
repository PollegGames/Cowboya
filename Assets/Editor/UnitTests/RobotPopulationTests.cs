using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// The level's robot population: registry by role and side, spawn through the host, despawn reasons.
/// </summary>
public class RobotPopulationTests {
    private readonly List<Object> created = new List<Object>();
    private readonly List<GameObject> released = new List<GameObject>();
    private FakeSpawnHost host;
    private RobotPopulation population;

    [SetUp]
    public void SetUp() {
        host = new FakeSpawnHost(this);
        population = new RobotPopulation(host, robot => released.Add(robot));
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
    }

    [Test]
    public void Spawn_BuildsThroughTheHostAndRegistersByRoleAndSide() {
        GameObject worker = population.Spawn(RobotRole.Worker, RobotSide.Enemy, RobotSpawnPlace.Anywhere, RobotSpawnReason.LevelSetup);
        population.Spawn(RobotRole.Worker, RobotSide.Enemy, RobotSpawnPlace.Anywhere, RobotSpawnReason.LevelSetup);
        population.Spawn(RobotRole.SecurityGuard, RobotSide.Ally, RobotSpawnPlace.At(Vector3.one), RobotSpawnReason.AllyRestored);

        Assert.IsNotNull(worker);
        Assert.AreEqual(3, host.Built.Count);
        Assert.AreEqual(3, population.Count);
        Assert.AreEqual(2, population.CountOf(RobotRole.Worker, RobotSide.Enemy));
        Assert.AreEqual(1, population.CountOf(RobotRole.SecurityGuard, RobotSide.Ally));
        Assert.AreEqual(0, population.CountOf(RobotRole.SecurityGuard, RobotSide.Enemy));
        Assert.AreEqual(2, population.CountOf(RobotSide.Enemy));
        Assert.AreEqual(1, population.CountOf(RobotSide.Ally));
    }

    [Test]
    public void Spawn_RemembersTheWaypointAsHome() {
        RoomWaypoint home = CreateObject("Home").AddComponent<RoomWaypoint>();

        GameObject worker = population.Spawn(RobotRole.Worker, RobotSide.Enemy, RobotSpawnPlace.At(home), RobotSpawnReason.LevelSetup);

        Assert.IsTrue(population.TryGetEntry(worker, out RobotPopulation.Entry entry));
        Assert.AreSame(home, entry.Home);
        Assert.AreEqual(RobotRole.Worker, entry.Role);
        Assert.AreEqual(RobotSpawnReason.LevelSetup, entry.SpawnReason);
    }

    [Test]
    public void Spawn_WithoutHost_ReturnsNull() {
        var orphan = new RobotPopulation(null, robot => released.Add(robot));

        UnityEngine.TestTools.LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("no spawner"));
        Assert.IsNull(orphan.Spawn(RobotRole.Worker, RobotSide.Enemy, RobotSpawnPlace.Anywhere, RobotSpawnReason.LevelSetup));
        Assert.AreEqual(0, orphan.Count);
    }

    [Test]
    public void Spawn_WhenTheHostFails_RegistersNothing() {
        host.Fail = true;

        Assert.IsNull(population.Spawn(RobotRole.Worker, RobotSide.Enemy, RobotSpawnPlace.Anywhere, RobotSpawnReason.LevelSetup));
        Assert.AreEqual(0, population.Count);
    }

    [Test]
    public void Despawn_RemovesTheRobotAndCountsTheReason() {
        GameObject worker = population.Spawn(RobotRole.Worker, RobotSide.Enemy, RobotSpawnPlace.Anywhere, RobotSpawnReason.LevelSetup);

        population.Despawn(worker, RobotDespawnReason.Collected);

        Assert.IsFalse(population.Contains(worker));
        Assert.AreEqual(0, population.Count);
        Assert.AreEqual(1, population.DespawnCount(RobotDespawnReason.Collected));
        Assert.AreEqual(0, population.DespawnCount(RobotDespawnReason.Stuck));
    }

    [Test]
    public void Despawn_ReleasesTheBodyOnlyWhenStuckOrCollected() {
        Assert.IsTrue(RobotPopulation.ReleasesBody(RobotDespawnReason.Stuck));
        Assert.IsTrue(RobotPopulation.ReleasesBody(RobotDespawnReason.Collected));
        Assert.IsFalse(RobotPopulation.ReleasesBody(RobotDespawnReason.Dead), "A killed robot stays as a corpse.");
        Assert.IsFalse(RobotPopulation.ReleasesBody(RobotDespawnReason.ReleasedAlly));
        Assert.IsFalse(RobotPopulation.ReleasesBody(RobotDespawnReason.LevelUnloaded), "The scene destroys the bodies.");

        GameObject collected = population.Spawn(RobotRole.Worker, RobotSide.Enemy, RobotSpawnPlace.Anywhere, RobotSpawnReason.LevelSetup);
        GameObject killed = population.Spawn(RobotRole.Worker, RobotSide.Enemy, RobotSpawnPlace.Anywhere, RobotSpawnReason.LevelSetup);
        population.Despawn(collected, RobotDespawnReason.Collected);
        population.Despawn(killed, RobotDespawnReason.Dead);

        CollectionAssert.AreEqual(new[] { collected }, released);
    }

    [Test]
    public void Death_TakesTheRobotOutOfThePopulation_AndTheCorpseStays() {
        GameObject worker = population.Spawn(RobotRole.Worker, RobotSide.Enemy, RobotSpawnPlace.Anywhere, RobotSpawnReason.LevelSetup);

        worker.GetComponent<RobotStateController>().UpdateState(RobotState.Dead);

        Assert.IsFalse(population.Contains(worker));
        Assert.AreEqual(1, population.DespawnCount(RobotDespawnReason.Dead));
        CollectionAssert.IsEmpty(released, "The corpse waits for the Collector.");
    }

    [Test]
    public void CollectingACorpse_AfterDeath_IsCountedAndReleased() {
        GameObject worker = population.Spawn(RobotRole.Worker, RobotSide.Enemy, RobotSpawnPlace.Anywhere, RobotSpawnReason.LevelSetup);
        worker.GetComponent<RobotStateController>().UpdateState(RobotState.Dead);

        population.Despawn(worker, RobotDespawnReason.Collected);

        Assert.AreEqual(1, population.DespawnCount(RobotDespawnReason.Collected));
        CollectionAssert.AreEqual(new[] { worker }, released);
    }

    [Test]
    public void ChangeSide_MovesTheRobotAndCountsAReleasedAlly() {
        GameObject worker = population.Spawn(RobotRole.Worker, RobotSide.Enemy, RobotSpawnPlace.Anywhere, RobotSpawnReason.LevelSetup);

        population.ChangeSide(worker, RobotSide.Ally);
        Assert.AreEqual(1, population.CountOf(RobotRole.Worker, RobotSide.Ally));
        Assert.AreEqual(0, population.CountOf(RobotRole.Worker, RobotSide.Enemy));
        population.TryGetEntry(worker, out RobotPopulation.Entry recruited);
        Assert.AreEqual(RobotSpawnReason.Recruited, recruited.SpawnReason);

        population.ChangeSide(worker, RobotSide.Enemy);
        Assert.AreEqual(1, population.CountOf(RobotRole.Worker, RobotSide.Enemy));
        Assert.AreEqual(1, population.DespawnCount(RobotDespawnReason.ReleasedAlly));
        CollectionAssert.IsEmpty(released, "A released ally stays in the level.");
    }

    [Test]
    public void ChangeSide_IgnoresUnregisteredRobots() {
        GameObject stranger = CreateObject("Stranger");

        population.ChangeSide(stranger, RobotSide.Ally);

        Assert.IsFalse(population.Contains(stranger));
    }

    [Test]
    public void Clear_DespawnsEveryoneAsLevelUnloaded_WithoutReleasingBodies() {
        population.Spawn(RobotRole.Worker, RobotSide.Enemy, RobotSpawnPlace.Anywhere, RobotSpawnReason.LevelSetup);
        population.Spawn(RobotRole.Boss, RobotSide.Enemy, RobotSpawnPlace.Anywhere, RobotSpawnReason.LevelSetup);

        population.Clear();

        Assert.AreEqual(0, population.Count);
        Assert.AreEqual(2, population.DespawnCount(RobotDespawnReason.LevelUnloaded));
        CollectionAssert.IsEmpty(released);
    }

    [Test]
    public void DestroyedRobots_ArePrunedFromTheCounts() {
        GameObject worker = population.Spawn(RobotRole.Worker, RobotSide.Enemy, RobotSpawnPlace.Anywhere, RobotSpawnReason.LevelSetup);

        Object.DestroyImmediate(worker);

        Assert.AreEqual(0, population.CountOf(RobotRole.Worker, RobotSide.Enemy));
    }

    [Test]
    public void Current_IsClearedOnlyByItsOwnPopulation() {
        RobotPopulation.SetCurrent(population);
        RobotPopulation.ClearCurrent(new RobotPopulation(host));
        Assert.AreSame(population, RobotPopulation.Current);

        RobotPopulation.ClearCurrent(population);
        Assert.IsNull(RobotPopulation.Current);
    }

    // ---- Helpers ----

    private GameObject CreateObject(string objectName) {
        var gameObject = new GameObject(objectName);
        created.Add(gameObject);
        return gameObject;
    }

    private GameObject CreateRobot(RobotRole role) {
        GameObject robot = CreateObject("Robot " + role);
        robot.AddComponent<RobotMemoryNew>();
        robot.AddComponent<RobotHeartNew>().ConfigureRole(role);
        robot.AddComponent<RobotStateController>();
        return robot;
    }

    private sealed class FakeSpawnHost : IRobotSpawnHost {
        private readonly RobotPopulationTests owner;
        public readonly List<(RobotRole Role, RobotSide Side, RobotSpawnPlace Place, RobotSpawnReason Reason)> Built = new();
        public bool Fail;

        public FakeSpawnHost(RobotPopulationTests owner) {
            this.owner = owner;
        }

        public GameObject BuildRobot(RobotRole role, RobotSide side, RobotSpawnPlace place, RobotSpawnReason reason) {
            if (Fail)
                return null;

            Built.Add((role, side, place, reason));
            GameObject robot = owner.CreateRobot(role);
            robot.transform.position = place.HasPosition ? place.Position : place.Waypoint != null ? place.Waypoint.WorldPos : Vector3.zero;
            return robot;
        }
    }
}
