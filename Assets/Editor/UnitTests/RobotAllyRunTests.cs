using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Allies walk through the player (no physics between them) and stay with the player for the whole run.
/// </summary>
public class RobotAllyRunTests {
    // Far from the origin so objects leaked by other tests never interfere.
    private static readonly Vector3 Origin = new Vector3(6000f, 6000f, 0f);
    private readonly List<Object> created = new List<Object>();
    private RobotAllySettings settings;

    [SetUp]
    public void SetUp() {
        RobotAllyRegistry.Clear();
        RobotAllyRunRoster.Clear();
        SavedRobotAllyRecruiter.StopListening();
        settings = ScriptableObject.CreateInstance<RobotAllySettings>();
        settings.Configure(maxAllies: 4, follow: 2.5f, leash: 12f, gearRadius: 7f, defend: 6f, machineRadius: 6f);
        settings.DisableVisualCue();
        created.Add(settings);
    }

    [TearDown]
    public void TearDown() {
        foreach (Object item in created) {
            if (item != null)
                Object.DestroyImmediate(item);
        }

        created.Clear();
        RobotAllyRegistry.Clear();
        RobotAllyRunRoster.Clear();
    }

    // ---- 18. No collision between the player and its allies ----

    [Test]
    public void BecomeAlly_IgnoresCollisions_BetweenEveryPlayerAndAllyCollider() {
        GameObject player = CreatePlayerRagdoll(out List<Collider2D> playerSolids, out Collider2D playerTrigger);
        RobotStateController robot = CreateRobot("Worker", RobotRole.Worker, Vector3.zero);
        List<Collider2D> allySolids = AddBodyColliders(robot.gameObject, 2, out Collider2D allyTrigger);
        Collider2D floor = Track(new GameObject("Floor")).AddComponent<BoxCollider2D>();

        RobotAllyController ally = robot.gameObject.AddComponent<RobotAllyController>();
        ally.SetPlayerOverride(player.transform.GetChild(0));
        Assert.IsTrue(ally.BecomeAlly(settings));

        Assert.AreSame(player, ally.PlayerWithIgnoredCollisions);
        foreach (Collider2D allyCollider in allySolids) {
            foreach (Collider2D playerCollider in playerSolids)
                Assert.IsTrue(Physics2D.GetIgnoreCollision(allyCollider, playerCollider), $"{allyCollider.name} must pass through {playerCollider.name}.");

            Assert.IsFalse(Physics2D.GetIgnoreCollision(allyCollider, floor), "The ally keeps its collisions with the level.");
            Assert.IsFalse(Physics2D.GetIgnoreCollision(allyCollider, playerTrigger), "Player triggers are left alone.");
        }

        foreach (Collider2D playerCollider in playerSolids)
            Assert.IsFalse(Physics2D.GetIgnoreCollision(allyTrigger, playerCollider), "Ally triggers are left alone.");
    }

    [Test]
    public void ReleaseAlly_RestoresCollisions_WithThePlayer() {
        GameObject player = CreatePlayerRagdoll(out List<Collider2D> playerSolids, out _);
        RobotStateController robot = CreateRobot("Guard", RobotRole.SecurityGuard, Vector3.zero);
        List<Collider2D> allySolids = AddBodyColliders(robot.gameObject, 2, out _);
        RobotAllyController ally = robot.gameObject.AddComponent<RobotAllyController>();
        ally.SetPlayerOverride(player.transform);
        ally.BecomeAlly(settings);

        ally.ReleaseAlly();

        Assert.IsNull(ally.PlayerWithIgnoredCollisions);
        foreach (Collider2D allyCollider in allySolids) {
            foreach (Collider2D playerCollider in playerSolids)
                Assert.IsFalse(Physics2D.GetIgnoreCollision(allyCollider, playerCollider));
        }
    }

    // ---- 19. Allies stay with the player for the whole run ----

    [Test]
    public void Recruitment_AddsAllyToRunRoster_WithItsRole() {
        RobotStateController worker = CreateRobot("Worker", RobotRole.Worker, Vector3.zero);
        RobotStateController guard = CreateRobot("Guard", RobotRole.SecurityGuard, Vector3.zero);

        SavedRobotAllyRecruiter.TryRecruit(worker, settings);
        SavedRobotAllyRecruiter.TryRecruit(guard, settings);

        CollectionAssert.AreEqual(new[] { RobotRole.Worker, RobotRole.SecurityGuard }, RobotAllyRunRoster.GetRoles());
    }

    [Test]
    public void SceneUnload_KeepsAllies_AndNextLevelRestoresThemNearPlayer() {
        RobotStateController worker = CreateRobot("Worker", RobotRole.Worker, Vector3.zero);
        RobotStateController guard = CreateRobot("Guard", RobotRole.SecurityGuard, Vector3.zero);
        SavedRobotAllyRecruiter.TryRecruit(worker, settings);
        SavedRobotAllyRecruiter.TryRecruit(guard, settings);
        List<int> ids = RobotAllyRunRoster.GetIds();

        // The level ends: its robots are destroyed with the scene.
        Object.DestroyImmediate(worker.gameObject);
        Object.DestroyImmediate(guard.gameObject);
        Assert.AreEqual(0, RobotAllyRegistry.Count);
        Assert.AreEqual(2, RobotAllyRunRoster.Count, "Unloading the scene must not lose the run's allies.");

        // The next level starts.
        Vector3 playerPosition = Origin + new Vector3(30f, 2f, 0f);
        var spawner = new FakeAllySpawner(this);
        List<RobotAllyController> restored = RobotAllyRunRestorer.Restore(spawner, playerPosition, settings);

        Assert.AreEqual(2, restored.Count);
        CollectionAssert.AreEqual(new[] { RobotRole.Worker, RobotRole.SecurityGuard }, spawner.SpawnedRoles);
        Assert.AreEqual(RobotRole.Worker, restored[0].Role);
        Assert.AreEqual(RobotRole.SecurityGuard, restored[1].Role);
        foreach (RobotAllyController ally in restored) {
            Assert.IsTrue(ally.IsAlly);
            Assert.LessOrEqual(Vector3.Distance(ally.transform.position, playerPosition), 2f * RobotAllyRunRestorer.Spacing);
        }

        Assert.AreEqual(2, RobotAllyRegistry.Count);
        CollectionAssert.AreEqual(ids, RobotAllyRunRoster.GetIds(), "Restored allies keep their roster entry instead of adding new ones.");
    }

    [Test]
    public void AlliesFollow_AcrossSeveralLevels() {
        SavedRobotAllyRecruiter.TryRecruit(CreateRobot("Worker", RobotRole.Worker, Vector3.zero), settings);
        var spawner = new FakeAllySpawner(this);

        for (int level = 0; level < 3; level++) {
            foreach (RobotAllyController ally in new List<RobotAllyController>(RobotAllyRegistry.Allies))
                Object.DestroyImmediate(ally.gameObject);

            List<RobotAllyController> restored = RobotAllyRunRestorer.Restore(spawner, Origin, settings);
            Assert.AreEqual(1, restored.Count, $"Level {level + 2}");
            Assert.AreEqual(1, RobotAllyRunRoster.Count);
        }
    }

    [Test]
    public void ReleasedOrDeadAlly_LeavesTheRun() {
        RobotStateController worker = CreateRobot("Worker", RobotRole.Worker, Vector3.zero);
        RobotStateController guard = CreateRobot("Guard", RobotRole.SecurityGuard, Vector3.zero);
        RobotAllyController workerAlly = SavedRobotAllyRecruiter.TryRecruit(worker, settings);
        RobotAllyController guardAlly = SavedRobotAllyRecruiter.TryRecruit(guard, settings);

        workerAlly.ReleaseAlly();
        Assert.AreEqual(1, RobotAllyRunRoster.Count);

        guard.UpdateState(RobotState.Dead);
        typeof(RobotAllyController).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(guardAlly, null);
        Assert.AreEqual(0, RobotAllyRunRoster.Count, "A dead ally does not come back in the next level.");
    }

    [Test]
    public void Restore_WithoutSpawner_KeepsAlliesForTheNextLevel() {
        SavedRobotAllyRecruiter.TryRecruit(CreateRobot("Worker", RobotRole.Worker, Vector3.zero), settings);
        Object.DestroyImmediate(RobotAllyRegistry.Allies[0].gameObject);

        List<RobotAllyController> restored = RobotAllyRunRestorer.Restore(null, Origin, settings);

        Assert.AreEqual(0, restored.Count);
        Assert.AreEqual(1, RobotAllyRunRoster.Count);
    }

    [Test]
    public void RestartLevel_RevertsToTheAlliesOfTheLevelStart() {
        SavedRobotAllyRecruiter.TryRecruit(CreateRobot("Worker", RobotRole.Worker, Vector3.zero), settings);
        RobotAllyRunRoster.BeginLevel();
        SavedRobotAllyRecruiter.TryRecruit(CreateRobot("Guard", RobotRole.SecurityGuard, Vector3.zero), settings);
        Assert.AreEqual(2, RobotAllyRunRoster.Count);

        RobotAllyRunRoster.RevertToLevelStart();

        CollectionAssert.AreEqual(new[] { RobotRole.Worker }, RobotAllyRunRoster.GetRoles());
    }

    [Test]
    public void NewRun_ClearsTheAllies() {
        SavedRobotAllyRecruiter.TryRecruit(CreateRobot("Worker", RobotRole.Worker, Vector3.zero), settings);
        PlayerRunStats runStats = ScriptableObject.CreateInstance<PlayerRunStats>();
        created.Add(runStats);

        runStats.Reset();

        Assert.AreEqual(0, RobotAllyRunRoster.Count);
    }

    // ---- Helpers ----

    private sealed class FakeAllySpawner : IAllySpawner {
        private readonly RobotAllyRunTests owner;
        public readonly List<RobotRole> SpawnedRoles = new List<RobotRole>();

        public FakeAllySpawner(RobotAllyRunTests owner) {
            this.owner = owner;
        }

        public GameObject SpawnAlly(RobotRole role, Vector3 position) {
            SpawnedRoles.Add(role);
            RobotStateController robot = owner.CreateRobot($"Restored {role}", role, Vector3.zero);
            robot.transform.position = position;
            return robot.gameObject;
        }
    }

    private RobotStateController CreateRobot(string name, RobotRole role, Vector3 offset) {
        GameObject robot = Track(new GameObject(name));
        robot.transform.position = Origin + offset;
        robot.AddComponent<RobotMemoryNew>();
        RobotHeartNew heart = robot.AddComponent<RobotHeartNew>();
        RobotStateController state = robot.AddComponent<RobotStateController>();
        robot.AddComponent<RobotBrainNew>();
        heart.ConfigureRole(role, resetStack: false);
        return state;
    }

    private GameObject CreatePlayerRagdoll(out List<Collider2D> solids, out Collider2D trigger) {
        GameObject player = Track(new GameObject("Player"));
        player.transform.position = Origin;
        player.AddComponent<RobotStateController>();
        player.AddComponent<PlayerBrain>();
        solids = AddBodyColliders(player, 3, out trigger);
        return player;
    }

    private static List<Collider2D> AddBodyColliders(GameObject root, int count, out Collider2D trigger) {
        var solids = new List<Collider2D>();
        for (int i = 0; i < count; i++) {
            var part = new GameObject($"{root.name} Part {i}");
            part.transform.SetParent(root.transform, false);
            part.AddComponent<Rigidbody2D>();
            solids.Add(part.AddComponent<BoxCollider2D>());
        }

        var zone = new GameObject($"{root.name} Zone");
        zone.transform.SetParent(root.transform, false);
        trigger = zone.AddComponent<CircleCollider2D>();
        trigger.isTrigger = true;
        return solids;
    }

    private GameObject Track(GameObject gameObject) {
        created.Add(gameObject);
        return gameObject;
    }
}
