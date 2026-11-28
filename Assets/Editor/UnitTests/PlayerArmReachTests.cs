using NUnit.Framework;
using UnityEngine;

public class PlayerArmReachTests {
    private const float Tolerance = 0.0001f;

    [Test]
    public void ClampReach_KeepsOffsetInsideReach() {
        Vector2 result = ArcTargetFollower.ClampReach(new Vector2(1f, 0.5f), 0.3f, 3f, Vector2.right);
        Assert.AreEqual(1f, result.x, Tolerance);
        Assert.AreEqual(0.5f, result.y, Tolerance);
    }

    [Test]
    public void ClampReach_LimitsFarOffsetToMaxReach() {
        Vector2 result = ArcTargetFollower.ClampReach(new Vector2(0f, 10f), 0.3f, 3f, Vector2.right);
        Assert.AreEqual(0f, result.x, Tolerance);
        Assert.AreEqual(3f, result.y, Tolerance);
    }

    [Test]
    public void ClampReach_PushesNearOffsetToMinReach() {
        Vector2 result = ArcTargetFollower.ClampReach(new Vector2(-0.1f, 0f), 0.3f, 3f, Vector2.right);
        Assert.AreEqual(-0.3f, result.x, Tolerance);
        Assert.AreEqual(0f, result.y, Tolerance);
    }

    [Test]
    public void ClampReach_ZeroOffsetKeepsFallbackDirection() {
        Vector2 result = ArcTargetFollower.ClampReach(Vector2.zero, 0.3f, 3f, Vector2.left);
        Assert.AreEqual(-0.3f, result.x, Tolerance);
        Assert.AreEqual(0f, result.y, Tolerance);
    }

    [Test]
    public void ResolveSolverFlip_KeepsPreviousSideInsideHysteresis() {
        Assert.IsTrue(ArmTargetController.ResolveSolverFlip(-0.2f, 0.4f, true));
        Assert.IsFalse(ArmTargetController.ResolveSolverFlip(0.2f, 0.4f, false));
    }

    [Test]
    public void ResolveSolverFlip_SwitchesSideOutsideHysteresis() {
        Assert.IsFalse(ArmTargetController.ResolveSolverFlip(-0.5f, 0.4f, true));
        Assert.IsTrue(ArmTargetController.ResolveSolverFlip(0.5f, 0.4f, false));
    }
}
