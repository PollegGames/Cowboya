using System.Collections.Generic;
using CowBoya.Robots;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Lot 5 of Docs/A_Corriger.md: the Boss is solid when grabbed (15), never goes ragdoll (16)
/// and is never recreated outside its room when it gets stuck (17).
/// </summary>
public class BossFixesTests {
    private readonly List<GameObject> createdObjects = new List<GameObject>();

    [SetUp]
    public void SetUp() {
        // Point 36: these lot 5 checks hold while some factory robot is still to save (see BossRagdollRuleTests).
        BossRagdollRule.AllRobotsSavedOverride = () => false;
    }

    [TearDown]
    public void TearDown() {
        BossRagdollRule.AllRobotsSavedOverride = null;
        for (int i = createdObjects.Count - 1; i >= 0; i--) {
            if (createdObjects[i] != null) {
                Object.DestroyImmediate(createdObjects[i]);
            }
        }

        createdObjects.Clear();
    }

    // ---- 15. Solid Boss ----

    [Test]
    public void BossClass_IsOnlyTheBossAndTheEvilBoss() {
        Assert.IsTrue(EnemyGrabResistance.IsBossClass(EnemyGrabResistanceType.Boss));
        Assert.IsTrue(EnemyGrabResistance.IsBossClass(EnemyGrabResistanceType.EvilBoss));
        Assert.IsFalse(EnemyGrabResistance.IsBossClass(EnemyGrabResistanceType.Auto));
        Assert.IsFalse(EnemyGrabResistance.IsBossClass(EnemyGrabResistanceType.None));
        Assert.IsFalse(EnemyGrabResistance.IsBossClass(EnemyGrabResistanceType.SecurityGuard));
        Assert.IsFalse(EnemyGrabResistance.IsBossClass(EnemyGrabResistanceType.Follower));
    }

    [Test]
    public void GrabbedBoss_KeepsCollidingWithItsHolder() {
        EnemyGrabbable boss = CreateRobot(RobotRole.Boss, out Collider2D bossCollider, out _, out _);
        Transform hand = CreateHolder(out Collider2D holderCollider);

        Assert.IsTrue(boss.StaysSolidWhenHeld);
        boss.OnGrab(hand);

        Assert.IsTrue(boss.IsGrabbed);
        Assert.IsFalse(Physics2D.GetIgnoreCollision(bossCollider, holderCollider),
            "The player must not walk through a grabbed Boss.");
        boss.OnRelease(Vector2.zero);
    }

    [Test]
    public void SolidWhenHeld_IsTheFollowerAndTheBosses() {
        Assert.IsTrue(EnemyGrabResistance.IsSolidWhenHeld(EnemyGrabResistanceType.Follower));
        Assert.IsTrue(EnemyGrabResistance.IsSolidWhenHeld(EnemyGrabResistanceType.Boss));
        Assert.IsTrue(EnemyGrabResistance.IsSolidWhenHeld(EnemyGrabResistanceType.EvilBoss));
        Assert.IsFalse(EnemyGrabResistance.IsSolidWhenHeld(EnemyGrabResistanceType.SecurityGuard));
        Assert.IsFalse(EnemyGrabResistance.IsSolidWhenHeld(EnemyGrabResistanceType.None));
        Assert.IsFalse(EnemyGrabResistance.IsSolidWhenHeld(EnemyGrabResistanceType.Auto));
    }

    [Test]
    public void KeepsPoseWhenHeld_FollowerAlwaysBossesUntilAllSaved() {
        Assert.IsTrue(EnemyGrabResistance.KeepsPoseWhenHeld(EnemyGrabResistanceType.Follower, false));
        Assert.IsTrue(EnemyGrabResistance.KeepsPoseWhenHeld(EnemyGrabResistanceType.Follower, true));
        Assert.IsTrue(EnemyGrabResistance.KeepsPoseWhenHeld(EnemyGrabResistanceType.Boss, false));
        Assert.IsFalse(EnemyGrabResistance.KeepsPoseWhenHeld(EnemyGrabResistanceType.Boss, true));
        Assert.IsFalse(EnemyGrabResistance.KeepsPoseWhenHeld(EnemyGrabResistanceType.SecurityGuard, false));
        Assert.IsFalse(EnemyGrabResistance.KeepsPoseWhenHeld(EnemyGrabResistanceType.None, false));
    }

    [Test]
    public void GrabbedFollower_IsSolidAndKeepsItsPose() {
        EnemyGrabbable follower = CreateRobot(RobotRole.Follower, out Collider2D followerCollider, out Rigidbody2D body, out SimplePuppetBinder binder);
        Transform hand = CreateHolder(out Collider2D holderCollider);

        Assert.IsTrue(follower.StaysSolidWhenHeld);
        Assert.IsTrue(follower.KeepsPoseWhenHeld);
        follower.OnGrab(hand);

        Assert.IsFalse(Physics2D.GetIgnoreCollision(followerCollider, holderCollider),
            "The player must not walk through a grabbed Follower.");
        Assert.IsTrue(binder.enabled, "The Follower puppet must keep driving the pose while held.");
        Assert.IsTrue(body.freezeRotation, "The Follower must not tumble while held.");
        follower.OnRelease(Vector2.zero);
        Assert.IsTrue(binder.enabled, "No ragdoll after release either.");
    }

    [Test]
    public void FollowerKeepsItsPose_EvenOnceAllRobotsAreSaved() {
        BossRagdollRule.AllRobotsSavedOverride = () => true;
        EnemyGrabbable follower = CreateRobot(RobotRole.Follower, out _, out _, out _);

        Assert.IsTrue(follower.KeepsPoseWhenHeld);
    }

    [TestCase(RobotRole.Worker)]
    [TestCase(RobotRole.SecurityGuard)]
    public void GrabbedOtherRobots_StillLetTheHolderThrough(RobotRole role) {
        EnemyGrabbable robot = CreateRobot(role, out Collider2D robotCollider, out _, out _);
        Transform hand = CreateHolder(out Collider2D holderCollider);

        Assert.IsFalse(robot.StaysSolidWhenHeld);
        robot.OnGrab(hand);

        Assert.IsTrue(Physics2D.GetIgnoreCollision(robotCollider, holderCollider), role.ToString());
        robot.OnDetachedFromGrabController();
        Physics2D.IgnoreCollision(robotCollider, holderCollider, false);
    }

    [Test]
    public void EvilBoss_IsSolidAndKeepsItsPoseWhenHeld() {
        EnemyGrabbable evil = CreateRobot(RobotRole.Worker, out _, out _, out _);
        evil.SetResistanceType(EnemyGrabResistanceType.EvilBoss);

        Assert.IsTrue(evil.StaysSolidWhenHeld);
        Assert.IsTrue(evil.KeepsPoseWhenHeld);
    }

    // ---- 16. No ragdoll ----

    [Test]
    public void GrabbedBoss_KeepsItsPuppetPoseAndFrozenRotation() {
        EnemyGrabbable boss = CreateRobot(RobotRole.Boss, out _, out Rigidbody2D body, out SimplePuppetBinder binder);
        Transform hand = CreateHolder(out _);

        boss.OnGrab(hand);

        Assert.IsTrue(binder.enabled, "The Boss puppet must keep driving the pose while held.");
        Assert.IsTrue(body.freezeRotation, "The Boss must not tumble while held.");
        boss.OnRelease(Vector2.zero);
        Assert.IsTrue(binder.enabled);
        Assert.IsTrue(body.freezeRotation);
    }

    [Test]
    public void GrabbedWorker_StillGoesLimp() {
        EnemyGrabbable worker = CreateRobot(RobotRole.Worker, out _, out Rigidbody2D body, out SimplePuppetBinder binder);
        Transform hand = CreateHolder(out _);

        worker.OnGrab(hand);

        Assert.IsFalse(binder.enabled);
        Assert.IsFalse(body.freezeRotation);
        worker.OnRelease(Vector2.zero);
    }

    [Test]
    public void FaintingBoss_KeepsItsPose() {
        EnemyGrabbable boss = CreateRobot(RobotRole.Boss, out _, out Rigidbody2D body, out SimplePuppetBinder binder);
        RobotStateController state = boss.gameObject.AddComponent<RobotStateController>();

        Assert.IsTrue(state.KeepsPoseWhenFainted);
        state.UpdateState(RobotState.Faint);
        state.ApplyEnemyFaintPose();

        Assert.IsTrue(binder.enabled, "A fainted Boss powers down standing, not as a ragdoll.");
        Assert.AreNotEqual(0, (int)(body.constraints & RigidbodyConstraints2D.FreezeRotation));
    }

    [Test]
    public void FaintingWorker_StillGoesLimp() {
        EnemyGrabbable worker = CreateRobot(RobotRole.Worker, out _, out Rigidbody2D body, out SimplePuppetBinder binder);
        RobotStateController state = worker.gameObject.AddComponent<RobotStateController>();

        Assert.IsFalse(state.KeepsPoseWhenFainted);
        state.UpdateState(RobotState.Faint);
        state.ApplyEnemyFaintPose();

        Assert.IsFalse(binder.enabled);
        Assert.AreEqual(0, (int)(body.constraints & RigidbodyConstraints2D.FreezeRotation));
    }

    // ---- 17. The Boss stays in its room ----

    [Test]
    public void StuckRobots_OnlyNonBossesAreRespawned() {
        Assert.IsFalse(RobotBodyMaintenance.ShouldRespawnWhenStuck(isBoss: true));
        Assert.IsTrue(RobotBodyMaintenance.ShouldRespawnWhenStuck(isBoss: false));
    }

    [Test]
    public void StuckBoss_IsNotRespawnedNorReleased() {
        GameObject bossObject = CreateObject("Stuck boss");
        bossObject.AddComponent<RobotMemoryNew>();
        RobotBodyMaintenance maintenance = bossObject.AddComponent<RobotBodyMaintenance>();
        var respawn = new CountingRespawnService();
        maintenance.SetRespawnService(respawn);
        Vector3 position = new Vector3(42f, 7f, 0f);
        bossObject.transform.position = position;

        maintenance.OnStuck(maintenance, isBoss: true);

        Assert.AreEqual(0, respawn.BossRespawns, "A stuck Boss must never be recreated elsewhere.");
        Assert.AreEqual(0, respawn.WorkerRespawns);
        Assert.IsTrue(bossObject.activeSelf, "The Boss must not be sent back to the pool.");
        Assert.AreEqual(position, bossObject.transform.position);
    }

    [Test]
    public void BossRespawnPosition_IsAlwaysItsEndRoomWaypoint() {
        GameObject endObject = CreateObject("End waypoint");
        endObject.transform.position = new Vector3(120f, -4f, 0f);
        RoomWaypoint end = endObject.AddComponent<RoomWaypoint>();

        Assert.AreEqual(end.WorldPos, EnemiesSpawner.ResolveBossSpawnPosition(end, new Vector3(3f, 3f, 0f)));
        Assert.AreEqual(new Vector3(3f, 3f, 0f), EnemiesSpawner.ResolveBossSpawnPosition(null, new Vector3(3f, 3f, 0f)));
    }

    // ---- Helpers ----

    private EnemyGrabbable CreateRobot(RobotRole role, out Collider2D collider, out Rigidbody2D body,
        out SimplePuppetBinder binder) {
        GameObject robot = CreateObject("Robot " + role);
        body = robot.AddComponent<Rigidbody2D>();
        body.mass = 1f;
        body.freezeRotation = true;
        collider = robot.AddComponent<BoxCollider2D>();
        binder = robot.AddComponent<SimplePuppetBinder>();
        RobotHeartNew heart = robot.AddComponent<RobotHeartNew>();
        heart.ConfigureRole(role);
        return robot.AddComponent<EnemyGrabbable>();
    }

    private Transform CreateHolder(out Collider2D holderCollider) {
        GameObject holder = CreateObject("Holder");
        holder.transform.position = new Vector3(0.5f, 0f, 0f);
        holderCollider = holder.AddComponent<BoxCollider2D>();
        GameObject hand = new GameObject("Hand");
        hand.transform.SetParent(holder.transform, false);
        return hand.transform;
    }

    private GameObject CreateObject(string objectName) {
        GameObject gameObject = new GameObject(objectName);
        createdObjects.Add(gameObject);
        return gameObject;
    }

    private sealed class CountingRespawnService : IRobotRespawnService {
        public int WorkerRespawns;
        public int BossRespawns;

        public void RespawnWorker() {
            WorkerRespawns++;
        }

        public void RespawnBoss() {
            BossRespawns++;
        }
    }
}
