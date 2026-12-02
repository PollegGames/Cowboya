using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Tests the lift current formulas with a simple Euler simulation (2D physics does not step in Edit Mode).
/// Geometry matches ROOM_lift: an 11 m current starting at the lift floor, the arrival floor 11 m above
/// the lift floor (0.3 m above the top of the current) and the next floor 11 m higher.
/// </summary>
public class LiftUpdraftTests {
    private const float Gravity = 9.81f;
    private const float RiseSpeed = 9f;
    private const float MaxAcceleration = 35f;
    private const float Response = 10f;
    private const float BrakeZoneHeight = 3.5f;
    private const float CoastHeight = 2.5f;
    private const float MaxBrake = 35f;
    private const float CurrentHeight = 11f;
    private const float ArrivalFloorAboveTop = 0.3f;
    private const float FloorSpacing = 11f;
    private const float Dt = 0.02f;

    private struct SimResult {
        public float Apex;
        public bool LeftTop;
        public float MaxSpeedNearTop;
    }

    /// <summary>
    /// Simulates a body starting at rest at the bottom of the current.
    /// <paramref name="extraLoadRatio"/> adds a downward pull (carried load, limb outside) as a fraction of its weight.
    /// </summary>
    private static SimResult Simulate(float mass, float gravityScale, float linearDamping, float extraLoadRatio, float duration = 6f) {
        float topY = CurrentHeight;
        float y = 0f;
        float v = 0f;
        float g = Gravity * gravityScale;
        var result = new SimResult { Apex = y };

        for (float t = 0f; t < duration; t += Dt) {
            float force = 0f;
            if (y <= topY) {
                float exit = LiftUpdraft2D.ComputeExitSpeed(CoastHeight, g);
                float target = LiftUpdraft2D.ComputeTargetSpeed(topY - y, RiseSpeed, BrakeZoneHeight, exit, g);
                force = LiftUpdraft2D.ComputeAcceleration(v, target, g, linearDamping, Response, MaxAcceleration, MaxBrake) * mass;
            }

            float weight = mass * Gravity * gravityScale * (1f + extraLoadRatio);
            v += (force - weight) / mass * Dt;
            v *= 1f / (1f + Dt * linearDamping);
            y += v * Dt;

            if (y > topY) result.LeftTop = true;
            if (topY - y < 0.5f && y <= topY) result.MaxSpeedNearTop = Mathf.Max(result.MaxSpeedNearTop, v);
            result.Apex = Mathf.Max(result.Apex, y);
            if (result.LeftTop && v < 0f) break;
        }
        return result;
    }

    [TestCase(1f, 1f, 0f)]
    [TestCase(80f, 1f, 0f)]
    [TestCase(0.2f, 3f, 0f)]
    [TestCase(15f, 0.5f, 2f)]
    public void RiseReachesArrivalFloorWhateverTheMass(float mass, float gravityScale, float damping) {
        SimResult result = Simulate(mass, gravityScale, damping, 0f);

        Assert.IsTrue(result.LeftTop, "Body never left the top of the current.");
        Assert.Greater(result.Apex, CurrentHeight + ArrivalFloorAboveTop + 1f, "Body does not clear the arrival floor.");
    }

    [TestCase(0.5f)]
    [TestCase(1.5f)]
    public void RiseStillWorksWhenBodyIsHeldBack(float extraLoadRatio) {
        SimResult result = Simulate(10f, 1f, 0f, extraLoadRatio);

        Assert.IsTrue(result.LeftTop, "A held-back body must still be carried to the top.");
    }

    [TestCase(1f, 1f, 0f)]
    [TestCase(80f, 1f, 0f)]
    [TestCase(0.2f, 3f, 0f)]
    [TestCase(15f, 0.5f, 2f)]
    public void BodyStopsBeforeTheNextFloor(float mass, float gravityScale, float damping) {
        SimResult result = Simulate(mass, gravityScale, damping, 0f);
        float nextFloor = CurrentHeight + ArrivalFloorAboveTop + FloorSpacing;

        Assert.Less(result.Apex, CurrentHeight + CoastHeight + 1f, "Body coasts too high above the current.");
        Assert.Less(result.Apex, nextFloor - 5f, "Body overshoots toward the floor above.");
    }

    [Test]
    public void BrakeZoneOpposesRise() {
        float exit = LiftUpdraft2D.ComputeExitSpeed(CoastHeight, Gravity);
        float target = LiftUpdraft2D.ComputeTargetSpeed(0.5f, RiseSpeed, BrakeZoneHeight, exit, Gravity);
        float acceleration = LiftUpdraft2D.ComputeAcceleration(RiseSpeed, target, Gravity, 0f, Response, MaxAcceleration, MaxBrake);

        Assert.Less(target, RiseSpeed);
        Assert.Less(acceleration - Gravity, 0f, "Net acceleration in the brake zone must slow the rise.");
        Assert.Less(acceleration, 0f, "With a strong brake the current pushes down.");
    }

    [Test]
    public void TargetSpeedDecreasesTowardTheTop() {
        float exit = LiftUpdraft2D.ComputeExitSpeed(CoastHeight, Gravity);
        float previous = float.MaxValue;
        for (float d = BrakeZoneHeight + 1f; d >= -CoastHeight - 1f; d -= 0.25f) {
            float target = LiftUpdraft2D.ComputeTargetSpeed(d, RiseSpeed, BrakeZoneHeight, exit, Gravity);
            Assert.LessOrEqual(target, previous + 1e-4f);
            previous = target;
        }

        Assert.AreEqual(RiseSpeed, LiftUpdraft2D.ComputeTargetSpeed(BrakeZoneHeight + 1f, RiseSpeed, BrakeZoneHeight, exit, Gravity), 1e-4f);
        Assert.AreEqual(exit, LiftUpdraft2D.ComputeTargetSpeed(0f, RiseSpeed, BrakeZoneHeight, exit, Gravity), 1e-4f);
        Assert.AreEqual(0f, LiftUpdraft2D.ComputeTargetSpeed(-CoastHeight, RiseSpeed, BrakeZoneHeight, exit, Gravity), 1e-3f);
    }

    [Test]
    public void ExitSpeedMatchesCoastHeight() {
        float exit = LiftUpdraft2D.ComputeExitSpeed(CoastHeight, Gravity);

        Assert.AreEqual(CoastHeight, exit * exit / (2f * Gravity), 1e-4f);
    }

    [Test]
    public void AccelerationCancelsGravityAtTargetSpeed() {
        float acceleration = LiftUpdraft2D.ComputeAcceleration(RiseSpeed, RiseSpeed, Gravity, 0f, Response, MaxAcceleration, MaxBrake);

        Assert.AreEqual(Gravity, acceleration, 1e-4f);
    }

    [Test]
    public void IsLiftingIsFalseForUnknownBody() {
        Assert.IsFalse(LiftUpdraft2D.IsLifting(null));
    }
}
