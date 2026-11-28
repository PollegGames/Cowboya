using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public class EnemyGrabResistanceTests {
    private const float BaseGrabAcceleration = 70f;

    private static readonly EnemyGrabResistanceType[] EnemyTypes = {
        EnemyGrabResistanceType.SecurityGuard,
        EnemyGrabResistanceType.Follower,
        EnemyGrabResistanceType.Boss
    };

    private readonly List<GameObject> createdObjects = new List<GameObject>();

    [TearDown]
    public void TearDown() {
        for (int i = createdObjects.Count - 1; i >= 0; i--) {
            if (createdObjects[i] != null) {
                Object.DestroyImmediate(createdObjects[i]);
            }
        }

        createdObjects.Clear();
    }

    [Test]
    public void FromRole_MapsOnlyGuardFollowerAndBossToResistance() {
        Assert.AreEqual(EnemyGrabResistanceType.SecurityGuard, EnemyGrabResistance.FromRole(RobotRole.SecurityGuard));
        Assert.AreEqual(EnemyGrabResistanceType.SecurityGuard, EnemyGrabResistance.FromRole(RobotRole.SecurityReception));
        Assert.AreEqual(EnemyGrabResistanceType.Follower, EnemyGrabResistance.FromRole(RobotRole.Follower));
        Assert.AreEqual(EnemyGrabResistanceType.Boss, EnemyGrabResistance.FromRole(RobotRole.Boss));

        RobotRole[] unaffected = {
            RobotRole.Worker,
            RobotRole.WorkerSpawner,
            RobotRole.Collector,
            RobotRole.WorkerCollector
        };
        foreach (RobotRole role in unaffected) {
            Assert.AreEqual(EnemyGrabResistanceType.None, EnemyGrabResistance.FromRole(role), role.ToString());
        }
    }

    [Test]
    public void NoneProfile_LeavesGrabUnchanged() {
        EnemyGrabResistanceProfile none = EnemyGrabResistance.None;

        Assert.AreEqual(250f, EnemyGrabResistance.ScaleGrabForce(250f, none), 0.0001f);
        Assert.IsFalse(none.HasPullBack);
        Assert.AreEqual(Vector2.zero,
            EnemyGrabResistance.ComputePullBackAcceleration(new Vector2(3f, 1f), Vector2.zero, none));
        Assert.AreEqual(BaseGrabAcceleration, EnemyGrabResistance.NetDragAcceleration(BaseGrabAcceleration, none), 0.0001f);
        Assert.IsTrue(float.IsPositiveInfinity(EnemyGrabResistance.BalanceDistance(BaseGrabAcceleration, none)));
    }

    [Test]
    public void DefaultProfiles_OrderGuardEasiestThenFollowerThenBoss() {
        AssertEasierThan(EnemyGrabResistance.DefaultSecurityGuard, EnemyGrabResistance.DefaultFollower, "Guard vs Follower");
        AssertEasierThan(EnemyGrabResistance.DefaultFollower, EnemyGrabResistance.DefaultBoss, "Follower vs Boss");
        AssertEasierThan(EnemyGrabResistance.None, EnemyGrabResistance.DefaultSecurityGuard, "Object vs Guard");
        Assert.Greater(EnemyGrabResistance.DefaultSecurityGuard.AnchorFollowSpeed, EnemyGrabResistance.DefaultFollower.AnchorFollowSpeed);
        Assert.Greater(EnemyGrabResistance.DefaultFollower.AnchorFollowSpeed, EnemyGrabResistance.DefaultBoss.AnchorFollowSpeed);
    }

    [Test]
    public void SettingsAsset_IsLoadedAndKeepsTheDifficultyOrder() {
        EnemyGrabResistanceSettings settings = EnemyGrabResistanceSettings.LoadDefault();
        Assert.IsNotNull(settings, "Resources/" + EnemyGrabResistanceSettings.ResourcePath + " must exist.");

        AssertEasierThan(settings.GetProfile(EnemyGrabResistanceType.SecurityGuard),
            settings.GetProfile(EnemyGrabResistanceType.Follower), "Guard vs Follower");
        AssertEasierThan(settings.GetProfile(EnemyGrabResistanceType.Follower),
            settings.GetProfile(EnemyGrabResistanceType.Boss), "Follower vs Boss");
        Assert.AreEqual(1f, settings.GetProfile(EnemyGrabResistanceType.None).GrabStrength);
        Assert.AreEqual(1f, settings.GetProfile(EnemyGrabResistanceType.Auto).GrabStrength);
    }

    [Test]
    public void Defaults_GuardCanBeDraggedBossOnlySwaysSlightly() {
        Assert.Greater(EnemyGrabResistance.NetDragAcceleration(BaseGrabAcceleration, EnemyGrabResistance.DefaultSecurityGuard), 0f);
        Assert.Greater(EnemyGrabResistance.NetDragAcceleration(BaseGrabAcceleration, EnemyGrabResistance.DefaultFollower), 0f);

        float bossReach = EnemyGrabResistance.BalanceDistance(BaseGrabAcceleration, EnemyGrabResistance.DefaultBoss);
        Assert.Less(bossReach, 0.6f, "The boss should only move slightly away from where it was grabbed.");
        Assert.AreEqual(0f, EnemyGrabResistance.DefaultBoss.AnchorFollowSpeed,
            "The boss never gives ground, so it can never be carried away.");
    }

    [Test]
    public void PullBack_GrowsWithDistanceAndIsCapped() {
        var profile = new EnemyGrabResistanceProfile(0.5f, 10f, 4f, 0f, 0f);

        Vector2 near = EnemyGrabResistance.ComputePullBackAcceleration(new Vector2(0.2f, 0f), Vector2.zero, profile);
        Vector2 far = EnemyGrabResistance.ComputePullBackAcceleration(new Vector2(5f, 0f), Vector2.zero, profile);

        Assert.AreEqual(-2f, near.x, 0.0001f, "Pull-back points toward the anchor and scales with distance.");
        Assert.AreEqual(0f, near.y, 0.0001f);
        Assert.AreEqual(-4f, far.x, 0.0001f, "Pull-back is capped by MaxResistanceAcceleration.");
        Assert.AreEqual(Vector2.zero,
            EnemyGrabResistance.ComputePullBackAcceleration(Vector2.zero, Vector2.zero, profile));
    }

    [Test]
    public void StepAnchor_GivesGroundAtFollowSpeedOnly() {
        var slow = new EnemyGrabResistanceProfile(0.5f, 10f, 4f, 1f, 0f);
        var never = new EnemyGrabResistanceProfile(0.5f, 10f, 4f, 0f, 0f);
        Vector2 body = new Vector2(10f, 0f);

        Vector2 stepped = EnemyGrabResistance.StepAnchor(Vector2.zero, body, slow, 0.5f);
        Assert.AreEqual(0.5f, stepped.x, 0.0001f);
        Assert.AreEqual(Vector2.zero, EnemyGrabResistance.StepAnchor(Vector2.zero, body, never, 0.5f));
        Assert.AreEqual(body, EnemyGrabResistance.StepAnchor(new Vector2(9.9f, 0f), body, slow, 1f),
            "The anchor stops on the body instead of overshooting.");
    }

    [Test]
    public void Grab_JointForceFollowsRoleOrderAndObjectsKeepFullForce() {
        float workerForce = GrabJointForce(RobotRole.Worker, out EnemyGrabbable worker);
        float guardForce = GrabJointForce(RobotRole.SecurityGuard, out _);
        float followerForce = GrabJointForce(RobotRole.Follower, out _);
        float bossForce = GrabJointForce(RobotRole.Boss, out _);

        Assert.AreEqual(BaseGrabAcceleration, workerForce, 0.001f, "Workers keep the normal grab (1 kg body).");
        Assert.AreEqual(EnemyGrabResistanceType.None, worker.ResolveResistanceType());
        Assert.Less(guardForce, workerForce);
        Assert.Less(followerForce, guardForce);
        Assert.Less(bossForce, followerForce);
    }

    [Test]
    public void Grab_AppliesAndRestoresHeldDampingAndProfile() {
        EnemyGrabbable grabbable = CreateEnemy(RobotRole.Boss, out Rigidbody2D body);
        body.linearDamping = 0.1f;
        Transform hand = CreateObject("Resistance hand").transform;

        grabbable.OnGrab(hand);

        EnemyGrabResistanceProfile expected =
            EnemyGrabResistanceSettings.Resolve(null, EnemyGrabResistanceType.Boss);
        Assert.AreEqual(expected.GrabStrength, grabbable.ActiveResistance.GrabStrength, 0.0001f);
        Assert.AreEqual(Mathf.Max(0.1f, expected.HeldLinearDamping), body.linearDamping, 0.0001f);
        Assert.AreEqual(body.position, grabbable.ResistanceAnchor);

        grabbable.OnRelease(Vector2.zero);

        Assert.AreEqual(0.1f, body.linearDamping, 0.0001f);
        Assert.AreEqual(1f, grabbable.ActiveResistance.GrabStrength, 0.0001f);
    }

    [Test]
    public void InspectorOverride_WinsOverRole() {
        EnemyGrabbable grabbable = CreateEnemy(RobotRole.Boss, out _);

        grabbable.SetResistanceType(EnemyGrabResistanceType.None);
        Assert.AreEqual(EnemyGrabResistanceType.None, grabbable.ResolveResistanceType());

        grabbable.SetResistanceType(EnemyGrabResistanceType.Follower);
        Assert.AreEqual(EnemyGrabResistanceType.Follower, grabbable.ResolveResistanceType());

        grabbable.SetResistanceType(EnemyGrabResistanceType.Auto);
        Assert.AreEqual(EnemyGrabResistanceType.Boss, grabbable.ResolveResistanceType());
    }

    private static void AssertEasierThan(
        EnemyGrabResistanceProfile easier,
        EnemyGrabResistanceProfile harder,
        string label) {
        Assert.Greater(easier.GrabStrength, harder.GrabStrength, label + ": grab strength");
        Assert.Greater(
            EnemyGrabResistance.NetDragAcceleration(BaseGrabAcceleration, easier),
            EnemyGrabResistance.NetDragAcceleration(BaseGrabAcceleration, harder),
            label + ": net drag acceleration");
        Assert.GreaterOrEqual(
            EnemyGrabResistance.BalanceDistance(BaseGrabAcceleration, easier),
            EnemyGrabResistance.BalanceDistance(BaseGrabAcceleration, harder),
            label + ": balance distance");
    }

    private float GrabJointForce(RobotRole role, out EnemyGrabbable grabbable) {
        grabbable = CreateEnemy(role, out Rigidbody2D body);
        Transform hand = CreateObject("Hand " + role).transform;

        grabbable.OnGrab(hand);
        TargetJoint2D joint = body.GetComponent<TargetJoint2D>();
        Assert.IsNotNull(joint, role.ToString());
        float force = joint.maxForce;
        grabbable.OnRelease(Vector2.zero);
        return force;
    }

    private EnemyGrabbable CreateEnemy(RobotRole role, out Rigidbody2D body) {
        GameObject enemy = CreateObject("Resistance enemy " + role);
        body = enemy.AddComponent<Rigidbody2D>();
        body.mass = 1f;
        RobotHeartNew heart = enemy.AddComponent<RobotHeartNew>();
        heart.ConfigureRole(role);
        return enemy.AddComponent<EnemyGrabbable>();
    }

    private GameObject CreateObject(string objectName) {
        GameObject gameObject = new GameObject(objectName);
        createdObjects.Add(gameObject);
        return gameObject;
    }
}
