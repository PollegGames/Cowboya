using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Tests the lift current with a simple simulation (2D physics does not step in Edit Mode).
/// Geometry matches ROOM_lift: an 11 m trigger, the lift floor surface 0.39 m above its bottom, the arrival
/// floor surface 0.39 m above its top (one-way platform) and the next floor 11 m higher.
/// The player is modelled as its 13 ragdoll bones (masses, gravity scale 3 and damping of Cowboy_Player),
/// moving as one block: the current gives every bone the same control acceleration.
/// </summary>
public class LiftUpdraftTests {
    private const float Gravity = 9.81f;
    private const float RiseSpeed = 14f;
    private const float MaxAcceleration = 120f;
    private const float Response = 12f;
    private const float BrakeZoneHeight = 4f;
    private const float StopHeightAboveTop = 1f;
    private const float ReleaseSpeed = 2f;
    private const float MaxBrake = 120f;

    private const float TriggerTop = 11f;
    private const float FloorAboveTriggerEdge = 0.39f;
    private const float LiftFloor = FloorAboveTriggerEdge;
    private const float ArrivalFloor = TriggerTop + FloorAboveTriggerEdge;
    private const float NextFloor = ArrivalFloor + 11f;
    /// <summary>Force-mode duration of the up lift: moveDistance / moveSpeed + waitAtTop = 11.5 / 5 + 1.</summary>
    private const float LiftActiveDuration = 3.3f;
    private const float Dt = 0.02f;
    private const float StopY = TriggerTop + StopHeightAboveTop;
    private const float StickBelowTop = 0.5f;

    private struct Part {
        public float Mass;
        public float Height;
        public float GravityScale;
        public float Damping;

        public Part(float mass, float height, float gravityScale, float damping) {
            Mass = mass;
            Height = height;
            GravityScale = gravityScale;
            Damping = damping;
        }
    }

    private struct SimResult {
        public float LowestApex;
        public float HighestApex;
        public float TimeToClearArrival;
    }

    /// <summary>Bones of Cowboy_Player: mass, height of the centre of mass above the feet soles, gravity scale, damping.</summary>
    private static Part[] PlayerRagdoll() {
        return new[] {
            new Part(0.6156f, 0.12f, 3f, 0.3f),  // LFoot
            new Part(0.6156f, 0.12f, 3f, 0.3f),  // RFoot
            new Part(0.4896f, 0.55f, 3f, 0.3f),  // LUpLeg
            new Part(0.4896f, 0.55f, 3f, 0.3f),  // RUpLeg
            new Part(0.3861f, 0.95f, 3f, 1f),    // Hips
            new Part(0.432f, 1.05f, 3f, 0.8f),   // BodyLow
            new Part(1.044f, 1.35f, 3f, 0.05f),  // Body
            new Part(0.1944f, 1.6f, 3f, 0.7f),   // Torso
            new Part(0.4608f, 1.45f, 3f, 0.3f),  // LArm
            new Part(0.4896f, 1.45f, 3f, 0.3f),  // RArm
            new Part(0.5184f, 1.05f, 3f, 0.3f),  // LHand
            new Part(0.5184f, 1.05f, 3f, 0.3f),  // RHand
            new Part(0.40824f, 2.05f, 3f, 0.05f) // Head
        };
    }

    private static Part[] SingleBody(float mass, float gravityScale, float damping) {
        return new[] { new Part(mass, 0.25f, gravityScale, damping) };
    }

    /// <summary>
    /// Simulates a block of parts standing on the lift floor at rest. The current acts while any part is inside
    /// the trigger [0, TriggerTop]. <paramref name="extraLoadRatio"/> adds a downward pull (carried robot) as a
    /// fraction of the block weight; <paramref name="startSpeed"/> launches it upward.
    /// </summary>
    private static SimResult Simulate(Part[] parts, float extraLoadRatio = 0f, float startSpeed = 0f, float duration = LiftActiveDuration) {
        float feet = LiftFloor;
        float v = startSpeed;
        float lowest = float.MaxValue;
        float highest = float.MinValue;
        float totalMass = 0f;
        float weightedGravity = 0f;
        foreach (Part p in parts) {
            lowest = Mathf.Min(lowest, p.Height);
            highest = Mathf.Max(highest, p.Height);
            totalMass += p.Mass;
            weightedGravity += p.Mass * Gravity * p.GravityScale;
        }
        float gravity = weightedGravity / totalMass;
        var result = new SimResult { LowestApex = feet + lowest, HighestApex = feet + highest, TimeToClearArrival = float.PositiveInfinity };

        bool onArrivalFloor = false;
        bool rising = false;
        for (float t = 0f; t < 6f; t += Dt) {
            bool liftOn = t < duration;
            bool touching = feet + lowest <= TriggerTop && feet + highest >= 0f;
            float distanceBelowStop = StopY - (feet + lowest);
            bool inside = touching || (rising && distanceBelowStop > 0f);
            rising = inside && distanceBelowStop > 0f && feet + lowest > TriggerTop - StickBelowTop;

            float netForce = -weightedGravity * (1f + extraLoadRatio);
            float dampingForce = 0f;
            float control = 0f;
            if (liftOn && inside) {
                control = LiftUpdraft2D.ComputeLiftControl(distanceBelowStop, v, gravity, RiseSpeed,
                    MaxAcceleration, Response, BrakeZoneHeight, ReleaseSpeed, MaxBrake);
            }
            foreach (Part p in parts) {
                if (liftOn && inside) {
                    float acceleration = LiftUpdraft2D.ComputeBodyAcceleration(v, Gravity * p.GravityScale, p.Damping, control);
                    netForce += acceleration * p.Mass;
                }
                dampingForce += p.Damping * p.Mass;
            }

            v += netForce / totalMass * Dt;
            v *= 1f / (1f + Dt * dampingForce / totalMass);
            feet += v * Dt;

            // One-way arrival platform: lands on it from above once the soles passed it.
            if (feet > ArrivalFloor) onArrivalFloor = true;
            if (onArrivalFloor && feet < ArrivalFloor) {
                feet = ArrivalFloor;
                v = Mathf.Max(0f, v);
            }
            // Lift floor below.
            if (feet < LiftFloor) {
                feet = LiftFloor;
                v = Mathf.Max(0f, v);
            }

            if (feet > ArrivalFloor + 0.05f && float.IsPositiveInfinity(result.TimeToClearArrival)) result.TimeToClearArrival = t;
            result.LowestApex = Mathf.Max(result.LowestApex, feet + lowest);
            result.HighestApex = Mathf.Max(result.HighestApex, feet + highest);
        }
        return result;
    }

    [Test]
    public void PlayerRagdollReachesTheArrivalFloorQuickly() {
        SimResult result = Simulate(PlayerRagdoll());

        Assert.Less(result.TimeToClearArrival, 1.5f, "The player ragdoll must clear the arrival floor in under 1.5 s.");
        Assert.Greater(result.LowestApex, ArrivalFloor + 0.4f, "The feet must clear the arrival floor with a margin.");
    }

    [Test]
    public void PlayerRagdollDoesNotFlyAboveTheFloor() {
        SimResult result = Simulate(PlayerRagdoll());

        Assert.Less(result.LowestApex, StopY + 0.3f, "The counter force must stop the rise at the stop point.");
        Assert.Less(result.HighestApex, ArrivalFloor + 4.5f, "The head flies too high above the arrival floor.");
        Assert.Less(result.HighestApex, NextFloor - 6f, "The player overshoots toward the next floor.");
    }

    [TestCase(1f)]
    [TestCase(1.5f)]
    public void PlayerCarryingALoadStillArrives(float extraLoadRatio) {
        SimResult result = Simulate(PlayerRagdoll(), extraLoadRatio);

        Assert.Less(result.TimeToClearArrival, 2f, "A player held back by a load must still reach the floor quickly.");
        Assert.Less(result.LowestApex, StopY + 0.3f);
    }

    [TestCase(1f, 1f, 0f)]
    [TestCase(80f, 1f, 0f)]
    [TestCase(0.2f, 3f, 0f)]
    [TestCase(15f, 0.5f, 2f)]
    public void RobotsAndCubesArriveAndStop(float mass, float gravityScale, float damping) {
        SimResult result = Simulate(SingleBody(mass, gravityScale, damping));

        Assert.Less(result.TimeToClearArrival, 1.5f, "Body does not clear the arrival floor in time.");
        Assert.Less(result.LowestApex, StopY + 0.5f, "Body flies too high above the stop point.");
    }

    [TestCase(20f)]
    [TestCase(30f)]
    public void CounterForceStopsABodyThrownUpTheShaft(float startSpeed) {
        SimResult result = Simulate(PlayerRagdoll(), 0f, startSpeed);

        Assert.Greater(result.LowestApex, ArrivalFloor + 0.4f);
        Assert.Less(result.LowestApex, StopY + 0.3f, "The counter force must brake a fast body before the stop point.");
    }

    [Test]
    public void CounterForcePushesDownNearTheTop() {
        float g = Gravity * 3f;
        float control = LiftUpdraft2D.ComputeLiftControl(0.5f, RiseSpeed, g, RiseSpeed, MaxAcceleration, Response, BrakeZoneHeight, ReleaseSpeed, MaxBrake);
        float acceleration = LiftUpdraft2D.ComputeBodyAcceleration(RiseSpeed, g, 0f, control);

        Assert.Less(acceleration, 0f, "Arriving at full speed near the stop point, the current must push down.");
    }

    [Test]
    public void PushIsStrongBelowTheBrakeZone() {
        float g = Gravity * 3f;
        float control = LiftUpdraft2D.ComputeLiftControl(BrakeZoneHeight + 3f, 0f, g, RiseSpeed, MaxAcceleration, Response, BrakeZoneHeight, ReleaseSpeed, MaxBrake);

        Assert.AreEqual(MaxAcceleration, control, 1e-4f, "From rest the push uses the full acceleration.");
    }

    [Test]
    public void TargetSpeedDecreasesTowardTheStopPoint() {
        float previous = float.MaxValue;
        for (float d = BrakeZoneHeight + 1f; d >= -2f; d -= 0.25f) {
            float target = LiftUpdraft2D.ComputeTargetSpeed(d, RiseSpeed, BrakeZoneHeight, ReleaseSpeed, Gravity);
            Assert.LessOrEqual(target, previous + 1e-4f);
            previous = target;
        }

        Assert.AreEqual(RiseSpeed, LiftUpdraft2D.ComputeTargetSpeed(BrakeZoneHeight + 1f, RiseSpeed, BrakeZoneHeight, ReleaseSpeed, Gravity), 1e-4f);
        Assert.AreEqual(ReleaseSpeed, LiftUpdraft2D.ComputeTargetSpeed(0f, RiseSpeed, BrakeZoneHeight, ReleaseSpeed, Gravity), 1e-4f);
        Assert.AreEqual(0f, LiftUpdraft2D.ComputeTargetSpeed(-2f, RiseSpeed, BrakeZoneHeight, ReleaseSpeed, Gravity), 1e-3f);
    }

    [Test]
    public void BodyAccelerationCancelsGravityAndDamping() {
        Assert.AreEqual(Gravity * 3f + 0.5f * 4f, LiftUpdraft2D.ComputeBodyAcceleration(4f, Gravity * 3f, 0.5f, 0f), 1e-4f);
    }

    [Test]
    public void ControlIsClampedBothWays() {
        float up = LiftUpdraft2D.ComputeLiftControl(10f, -50f, Gravity, RiseSpeed, MaxAcceleration, Response, BrakeZoneHeight, ReleaseSpeed, MaxBrake);
        float down = LiftUpdraft2D.ComputeLiftControl(10f, 80f, Gravity, RiseSpeed, MaxAcceleration, Response, BrakeZoneHeight, ReleaseSpeed, MaxBrake);

        Assert.AreEqual(MaxAcceleration, up, 1e-4f);
        Assert.AreEqual(-MaxBrake, down, 1e-4f);
    }

    [Test]
    public void IsLiftingIsFalseForUnknownBody() {
        Assert.IsFalse(LiftUpdraft2D.IsLifting(null));
    }
}
