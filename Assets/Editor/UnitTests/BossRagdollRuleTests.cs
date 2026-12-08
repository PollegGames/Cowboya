using System.Collections.Generic;
using CowBoya.Robots;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Point 36 of Docs/A_Corriger.md: the Boss and the Evil Boss share one ragdoll rule.
/// Neither goes ragdoll (grabbed, fainted) until every factory robot is saved; then both do.
/// Death is not covered: a dead boss always goes ragdoll.
/// The Evil Boss ignores the factory power: saving every robot is what downs it.
/// </summary>
public class BossRagdollRuleTests {
    public enum BossKind {
        Boss,
        EvilBoss
    }

    private readonly List<GameObject> createdObjects = new List<GameObject>();
    private bool allSaved;

    [SetUp]
    public void SetUp() {
        allSaved = false;
        BossRagdollRule.AllRobotsSavedOverride = () => allSaved;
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

    // ---- The rule itself ----

    [Test]
    public void Rule_BossKeepsPoseUntilEveryRobotIsSaved() {
        Assert.IsTrue(BossRagdollRule.KeepsPose(isBoss: true, allFactoryRobotsSaved: false));
        Assert.IsFalse(BossRagdollRule.KeepsPose(isBoss: true, allFactoryRobotsSaved: true));
        Assert.IsFalse(BossRagdollRule.KeepsPose(isBoss: false, allFactoryRobotsSaved: false));
        Assert.IsFalse(BossRagdollRule.KeepsPose(isBoss: false, allFactoryRobotsSaved: true));
    }

    [Test]
    public void AllSaved_NeedsAtLeastOneSavedAndNoneLeft() {
        Assert.IsFalse(BossRagdollRule.AreAllFactoryRobotsSaved(0, 0));
        Assert.IsFalse(BossRagdollRule.AreAllFactoryRobotsSaved(3, 1));
        Assert.IsFalse(BossRagdollRule.AreAllFactoryRobotsSaved(0, 2));
        Assert.IsTrue(BossRagdollRule.AreAllFactoryRobotsSaved(1, 0));
        Assert.IsTrue(BossRagdollRule.AreAllFactoryRobotsSaved(4, 0));
    }

    [Test]
    public void AllSaved_CountsOnlyLiveUnsavedEligibleRobots() {
        RobotStateController savedWorker = CreateRobotState(RobotRole.Worker);
        RobotStateController waitingGuard = CreateRobotState(RobotRole.SecurityGuard);
        RobotStateController deadCollector = CreateRobotState(RobotRole.WorkerCollector);
        RobotStateController follower = CreateRobotState(RobotRole.Follower);
        savedWorker.MarkAsSaved();
        deadCollector.UpdateState(RobotState.Dead);

        var robots = new List<RobotStateController> { savedWorker, waitingGuard, deadCollector, follower };
        Assert.IsFalse(BossRagdollRule.AreAllFactoryRobotsSaved(robots),
            "A Security Guard is still to save.");

        waitingGuard.MarkAsSaved();
        Assert.IsTrue(BossRagdollRule.AreAllFactoryRobotsSaved(robots),
            "Dead robots and non-savable roles (Follower) do not block the rule.");
    }

    [Test]
    public void IsBoss_BossAndEvilBossOnly() {
        Assert.IsTrue(BossRagdollRule.IsBoss(CreateBoss(BossKind.Boss, out _, out _)));
        Assert.IsTrue(BossRagdollRule.IsBoss(CreateBoss(BossKind.EvilBoss, out _, out _)));
        Assert.IsFalse(BossRagdollRule.IsBoss(CreateRobotState(RobotRole.Worker)));
        Assert.IsFalse(BossRagdollRule.IsBoss(null));
    }

    // ---- Faint ----

    [TestCase(BossKind.Boss)]
    [TestCase(BossKind.EvilBoss)]
    public void Faint_NotAllSaved_KeepsPose(BossKind kind) {
        RobotStateController boss = CreateBoss(kind, out Rigidbody2D body, out SimplePuppetBinder binder);

        Faint(boss);

        Assert.IsTrue(binder.enabled, kind + " must power down standing.");
        Assert.IsTrue(IsRotationFrozen(body));
    }

    [TestCase(BossKind.Boss)]
    [TestCase(BossKind.EvilBoss)]
    public void Faint_AllSaved_GoesRagdoll(BossKind kind) {
        RobotStateController boss = CreateBoss(kind, out Rigidbody2D body, out SimplePuppetBinder binder);
        allSaved = true;

        Faint(boss);

        Assert.IsFalse(binder.enabled, kind + " must go ragdoll once every robot is saved.");
        Assert.IsFalse(IsRotationFrozen(body));
    }

    [TestCase(BossKind.Boss)]
    [TestCase(BossKind.EvilBoss)]
    public void FaintedStanding_GoesRagdollWhenTheLastRobotIsSaved(BossKind kind) {
        RobotStateController boss = CreateBoss(kind, out Rigidbody2D body, out SimplePuppetBinder binder);
        Faint(boss);
        Assert.IsTrue(binder.enabled);

        BossRagdollRule.RefreshDownedBosses();
        Assert.IsTrue(binder.enabled, "Nothing changes while a robot is still to save.");

        allSaved = true;
        BossRagdollRule.RefreshDownedBosses();

        Assert.IsFalse(binder.enabled);
        Assert.IsFalse(IsRotationFrozen(body));
    }

    [Test]
    public void Refresh_LeavesLiveBossesAndOtherRobotsAlone() {
        RobotStateController liveBoss = CreateBoss(BossKind.Boss, out _, out SimplePuppetBinder liveBinder);
        allSaved = true;

        BossRagdollRule.RefreshDownedBosses();

        Assert.AreEqual(RobotState.Alive, liveBoss.CurrentState);
        Assert.IsTrue(liveBinder.enabled);
    }

    [Test]
    public void Refresh_DownsALiveEvilBossOnlyOnceEveryRobotIsSaved() {
        RobotStateController evil = CreateBoss(BossKind.EvilBoss, out Rigidbody2D body, out SimplePuppetBinder binder);

        BossRagdollRule.RefreshDownedBosses();
        Assert.AreEqual(RobotState.Alive, evil.CurrentState, "The Evil Boss keeps fighting while a robot is still to save.");

        allSaved = true;
        BossRagdollRule.RefreshDownedBosses();

        Assert.AreEqual(RobotState.Faint, evil.CurrentState);
        Assert.IsFalse(binder.enabled, "Downed, the Evil Boss goes ragdoll.");
        Assert.IsFalse(IsRotationFrozen(body));
    }

    [Test]
    public void DownEvilBoss_LeavesADeadEvilBossDead() {
        RobotStateController evil = CreateBoss(BossKind.EvilBoss, out _, out _);
        evil.UpdateState(RobotState.Dead);

        BossRagdollRule.DownEvilBoss(evil);

        Assert.AreEqual(RobotState.Dead, evil.CurrentState);
    }

    // ---- Death ----

    [TestCase(BossKind.Boss)]
    [TestCase(BossKind.EvilBoss)]
    public void Death_NotAllSaved_StillGoesRagdoll(BossKind kind) {
        RobotStateController boss = CreateBoss(kind, out Rigidbody2D body, out SimplePuppetBinder binder);

        boss.UpdateState(RobotState.Dead);

        Assert.IsFalse(binder.enabled, kind + " must not die standing: the no-ragdoll rule is for grab and faint only.");
        Assert.IsFalse(IsRotationFrozen(body));
    }

    [TestCase(BossKind.Boss)]
    [TestCase(BossKind.EvilBoss)]
    public void Death_AllSaved_GoesRagdoll(BossKind kind) {
        RobotStateController boss = CreateBoss(kind, out Rigidbody2D body, out SimplePuppetBinder binder);
        allSaved = true;

        boss.UpdateState(RobotState.Dead);

        Assert.IsFalse(binder.enabled);
        Assert.IsFalse(IsRotationFrozen(body));
    }

    [Test]
    public void WorkerDeath_StillGoesRagdoll() {
        RobotStateController worker = CreateRobotState(RobotRole.Worker, out Rigidbody2D body, out SimplePuppetBinder binder);

        worker.UpdateState(RobotState.Dead);

        Assert.IsFalse(binder.enabled);
        Assert.IsFalse(IsRotationFrozen(body));
    }

    // ---- Grab ----

    [TestCase(BossKind.Boss)]
    [TestCase(BossKind.EvilBoss)]
    public void Grab_NotAllSaved_KeepsPoseAndStaysSolid(BossKind kind) {
        EnemyGrabbable boss = CreateGrabbableBoss(kind, out Rigidbody2D body, out SimplePuppetBinder binder);

        Assert.IsTrue(boss.KeepsPoseWhenHeld);
        Assert.IsTrue(boss.StaysSolidWhenHeld);
        boss.OnGrab(CreateHand());

        Assert.IsTrue(binder.enabled);
        Assert.IsTrue(body.freezeRotation);
        boss.OnRelease(Vector2.zero);
    }

    [TestCase(BossKind.Boss)]
    [TestCase(BossKind.EvilBoss)]
    public void Grab_AllSaved_GoesRagdollButStaysSolid(BossKind kind) {
        EnemyGrabbable boss = CreateGrabbableBoss(kind, out Rigidbody2D body, out SimplePuppetBinder binder);
        allSaved = true;

        Assert.IsFalse(boss.KeepsPoseWhenHeld);
        Assert.IsTrue(boss.StaysSolidWhenHeld, "Lot 5: the Boss stays solid when grabbed.");
        boss.OnGrab(CreateHand());

        Assert.IsFalse(binder.enabled);
        Assert.IsFalse(body.freezeRotation);
        boss.OnRelease(Vector2.zero);
    }

    // ---- Helpers ----

    private static void Faint(RobotStateController robot) {
        robot.UpdateState(RobotState.Faint);
        robot.ApplyEnemyFaintPose();
    }

    private static bool IsRotationFrozen(Rigidbody2D body) {
        return (body.constraints & RigidbodyConstraints2D.FreezeRotation) != 0;
    }

    private RobotStateController CreateBoss(BossKind kind, out Rigidbody2D body, out SimplePuppetBinder binder) {
        GameObject robot = CreateBody("Boss " + kind, out body, out binder);
        AddBossIdentity(robot, kind);
        return robot.AddComponent<RobotStateController>();
    }

    private EnemyGrabbable CreateGrabbableBoss(BossKind kind, out Rigidbody2D body, out SimplePuppetBinder binder) {
        GameObject robot = CreateBody("Grabbable " + kind, out body, out binder);
        robot.AddComponent<BoxCollider2D>();
        AddBossIdentity(robot, kind);
        EnemyGrabbable grabbable = robot.AddComponent<EnemyGrabbable>();
        if (kind == BossKind.EvilBoss) {
            grabbable.SetResistanceType(EnemyGrabResistanceType.EvilBoss);
        }

        return grabbable;
    }

    private static void AddBossIdentity(GameObject robot, BossKind kind) {
        if (kind == BossKind.Boss) {
            robot.AddComponent<RobotHeartNew>().ConfigureRole(RobotRole.Boss);
        } else {
            robot.AddComponent<EvilBossBrain>();
        }
    }

    private RobotStateController CreateRobotState(RobotRole role) {
        return CreateRobotState(role, out _, out _);
    }

    private RobotStateController CreateRobotState(RobotRole role, out Rigidbody2D body, out SimplePuppetBinder binder) {
        GameObject robot = CreateBody("Robot " + role, out body, out binder);
        robot.AddComponent<RobotHeartNew>().ConfigureRole(role);
        return robot.AddComponent<RobotStateController>();
    }

    private GameObject CreateBody(string objectName, out Rigidbody2D body, out SimplePuppetBinder binder) {
        GameObject robot = CreateObject(objectName);
        body = robot.AddComponent<Rigidbody2D>();
        body.freezeRotation = true;
        binder = robot.AddComponent<SimplePuppetBinder>();
        return robot;
    }

    private Transform CreateHand() {
        GameObject holder = CreateObject("Holder");
        holder.transform.position = new Vector3(0.5f, 0f, 0f);
        holder.AddComponent<BoxCollider2D>();
        GameObject hand = new GameObject("Hand");
        hand.transform.SetParent(holder.transform, false);
        return hand.transform;
    }

    private GameObject CreateObject(string objectName) {
        GameObject gameObject = new GameObject(objectName);
        createdObjects.Add(gameObject);
        return gameObject;
    }
}
