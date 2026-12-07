using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public class OverheadAndBatonSwingTests {
    private const string GuardPrefabPath = "Assets/Resources/Prefabs/Robots/SecurityGuard/SecurityGuard.prefab";

    // ---- Shared facing-space angles ----

    [Test]
    public void FacingAngle_RoundTripsAndMirrors() {
        Vector2 forwardDown = new Vector2(1f, -0.5f).normalized;
        float angle = FacingAngle.FromDirection(forwardDown, 1f);
        Assert.Less(Vector2.Distance(forwardDown, FacingAngle.ToDirection(angle, 1f)), 0.0001f);

        Vector2 mirrored = new Vector2(-forwardDown.x, forwardDown.y);
        Assert.AreEqual(angle, FacingAngle.FromDirection(mirrored, -1f), 0.0001f, "Same angle seen from the other facing.");
        Assert.AreEqual(90f, FacingAngle.FromDirection(Vector2.up, -1f), 0.0001f);
    }

    // ---- Evil Boss overhead strike ----

    [Test]
    public void OverheadStrike_StartsRaisedBehindTheHead() {
        Vector2 start = EvilBossBrain.OverheadStrikeAim(1f, 115f, -30f, 35f, 0f);
        Assert.Greater(start.y, 0.8f, "Arm up.");
        Assert.Less(start.x, 0f, "Slightly behind the head when facing right.");

        Vector2 startLeft = EvilBossBrain.OverheadStrikeAim(-1f, 115f, -30f, 35f, 0f);
        Assert.Greater(startLeft.x, 0f, "Mirrored when facing left.");
    }

    [Test]
    public void OverheadStrike_ComesDownOverTheTopNeverFromBelow() {
        const float raised = 115f;
        const float target = -30f;
        float previous = float.MaxValue;
        bool passedTarget = false;
        for (int i = 0; i <= 20; i++) {
            Vector2 aim = EvilBossBrain.OverheadStrikeAim(1f, raised, target, 35f, i / 20f);
            float angle = FacingAngle.FromDirection(aim, 1f);
            Assert.LessOrEqual(angle, previous + 0.0001f, "The angle only goes down: the hand travels over the top.");
            Assert.GreaterOrEqual(angle, target - 35f - 0.001f);
            passedTarget |= angle <= target;
            previous = angle;
        }

        Assert.IsTrue(passedTarget, "The swing reaches the player's direction and follows through.");
    }

    [Test]
    public void OverheadStrike_HandIsFastEnoughAtThePlayerToArmTheHitbox() {
        // Evil Boss prefab: reach 4.47, strike 0.45 s, hitbox armed above 50 units/s.
        const float radius = 4.47f;
        const float duration = 0.45f;
        const float target = -30f;
        const int steps = 600;
        float speedAtTarget = 0f;
        Vector2 previous = EvilBossBrain.OverheadStrikeAim(1f, 115f, target, 35f, 0f) * radius;
        for (int i = 1; i <= steps; i++) {
            Vector2 current = EvilBossBrain.OverheadStrikeAim(1f, 115f, target, 35f, i / (float)steps) * radius;
            if (FacingAngle.FromDirection(current, 1f) <= target) {
                speedAtTarget = Vector2.Distance(current, previous) / (duration / steps);
                break;
            }

            previous = current;
        }

        Assert.Greater(speedAtTarget, 50f);
    }

    // ---- Security Guard baton swing ----

    [Test]
    public void BatonSwing_GoesFromAboveThroughTheTargetAndPastIt() {
        float start = EnemyArmTargetController.SwingStartAngle(-10f, 110f);
        float end = EnemyArmTargetController.SwingEndAngle(-10f, 50f);
        Assert.Greater(start, 90f, "Starts over the head.");
        Assert.Less(end, -10f, "Ends past the target.");
        Assert.AreEqual(start, EnemyArmTargetController.SweepAngle(start, end, 0f), 0.0001f);
        Assert.AreEqual(end, EnemyArmTargetController.SweepAngle(start, end, 1f), 0.0001f);
        float middle = EnemyArmTargetController.SweepAngle(start, end, 0.5f);
        Assert.IsTrue(middle < start && middle > end);
    }

    [Test]
    public void BatonSwing_IsMirroredLeftToRightAndRightToLeft() {
        Vector2 origin = new Vector2(2f, 1f);
        Vector2 right = EnemyArmTargetController.SwingPoint(origin, 1f, 120f, 2f);
        Vector2 left = EnemyArmTargetController.SwingPoint(origin, -1f, 120f, 2f);
        Assert.Less(right.x, origin.x, "Facing right, the swing starts behind (left of) the shoulder.");
        Assert.Greater(left.x, origin.x, "Facing left, it starts on the right.");
        Assert.AreEqual(right.y, left.y, 0.0001f);
        Assert.AreEqual(2f, Vector2.Distance(origin, right), 0.0001f);
    }

    [Test]
    public void SecurityGuard_SwingsTheBatonWithItsLeftHand() {
        GameObject guard = AssetDatabase.LoadAssetAtPath<GameObject>(GuardPrefabPath);
        Assert.IsNotNull(guard);
        var arm = guard.GetComponentInChildren<EnemyArmTargetController>(true);
        Assert.IsNotNull(arm);
        var so = new SerializedObject(arm);
        Assert.IsTrue(so.FindProperty("useWeaponArm").boolValue);
        Assert.AreEqual((int)CowboyArmSide.Left, so.FindProperty("weaponArm").enumValueIndex);
        Assert.IsTrue(so.FindProperty("swingAttack").boolValue);
        Assert.IsNotNull(so.FindProperty("swingOrigin").objectReferenceValue, "Shoulder assigned.");
    }
}
