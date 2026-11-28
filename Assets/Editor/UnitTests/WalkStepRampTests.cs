using System.Reflection;
using NUnit.Framework;

public class WalkStepRampTests {
    private static readonly float[] FootPlants = { 0f, 0.5f };

    [Test]
    public void ScaleForStep_GrowsFromFirstStepToFullStride() {
        Assert.AreEqual(0.4f, WalkStepRamp.ScaleForStep(0, 0.4f, 3), 1e-5f);
        Assert.AreEqual(0.6f, WalkStepRamp.ScaleForStep(1, 0.4f, 3), 1e-5f);
        Assert.AreEqual(0.8f, WalkStepRamp.ScaleForStep(2, 0.4f, 3), 1e-5f);
        Assert.AreEqual(1f, WalkStepRamp.ScaleForStep(3, 0.4f, 3), 1e-5f);
        Assert.AreEqual(1f, WalkStepRamp.ScaleForStep(12, 0.4f, 3), 1e-5f);

        Assert.AreEqual(0.5f, WalkStepRamp.ScaleForStep(0, 0.5f, 1), 1e-5f);
        Assert.AreEqual(1f, WalkStepRamp.ScaleForStep(1, 0.5f, 1), 1e-5f);
        Assert.AreEqual(1f, WalkStepRamp.ScaleForStep(0, 0.5f, 0), 1e-5f, "No ramp steps means no ramp.");
    }

    [Test]
    public void Advance_CountsOneStepPerFootPlantAndRampsTheStride() {
        WalkStepRamp ramp = new WalkStepRamp(true, 0.4f, 2);
        Assert.AreEqual(0.4f, ramp.CurrentScale, 1e-5f, "The first step is short.");

        // The walk cycle starts on a foot plant: leaving it is not a step.
        ramp.Advance(0f, FootPlants);
        ramp.Advance(0.2f, FootPlants);
        ramp.Advance(0.45f, FootPlants);
        Assert.AreEqual(0, ramp.StepsTaken);
        Assert.AreEqual(0.4f, ramp.CurrentScale, 1e-5f);

        ramp.Advance(0.55f, FootPlants);
        Assert.AreEqual(1, ramp.StepsTaken);
        Assert.AreEqual(0.7f, ramp.CurrentScale, 1e-5f);

        // Wrapping the cycle crosses the plant at 0.
        ramp.Advance(0.9f, FootPlants);
        ramp.Advance(0.05f, FootPlants);
        Assert.AreEqual(2, ramp.StepsTaken);
        Assert.AreEqual(1f, ramp.CurrentScale, 1e-5f, "Full stride after the ramp.");

        ramp.Advance(0.6f, FootPlants);
        Assert.AreEqual(3, ramp.StepsTaken);
        Assert.AreEqual(1f, ramp.CurrentScale, 1e-5f);
    }

    [Test]
    public void Advance_IgnoresFramesOutsideTheWalkCycle() {
        WalkStepRamp ramp = new WalkStepRamp(true, 0.4f, 2);
        ramp.Advance(-1f, FootPlants);
        ramp.Advance(0.3f, FootPlants);
        ramp.Advance(-1f, FootPlants);
        ramp.Advance(0.4f, FootPlants);
        Assert.AreEqual(0, ramp.StepsTaken);

        ramp.Advance(0.5f, FootPlants);
        Assert.AreEqual(1, ramp.StepsTaken, "Landing exactly on a plant completes the step.");
        ramp.Advance(0.5f, FootPlants);
        Assert.AreEqual(1, ramp.StepsTaken, "Standing on the plant does not count it twice.");
    }

    [Test]
    public void Reset_MakesTheNextStepAFirstStepAgain() {
        WalkStepRamp ramp = new WalkStepRamp(true, 0.3f, 3);
        ramp.Advance(0f, FootPlants);
        ramp.Advance(0.6f, FootPlants);
        ramp.Advance(0.1f, FootPlants);
        Assert.AreEqual(2, ramp.StepsTaken);

        ramp.Reset();

        Assert.AreEqual(0, ramp.StepsTaken);
        Assert.AreEqual(0.3f, ramp.CurrentScale, 1e-5f);
        // The first phase after a reset is a new reference, not a crossing from the old phase.
        ramp.Advance(0.7f, FootPlants);
        Assert.AreEqual(0, ramp.StepsTaken);
    }

    [Test]
    public void Disabled_AlwaysUsesTheFullStride() {
        WalkStepRamp ramp = new WalkStepRamp(false, 0.3f, 3);
        Assert.AreEqual(1f, ramp.CurrentScale, 1e-5f);
    }

    [Test]
    public void LocomotionController_HasFirstStepsRampEnabledByDefault() {
        FieldInfo field = typeof(RobotLocomotionController).GetField(
            "firstStepsRamp",
            BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(field);

        UnityEngine.GameObject host = new UnityEngine.GameObject("Locomotion");
        try {
            RobotLocomotionController controller = host.AddComponent<RobotLocomotionController>();
            WalkStepRamp ramp = (WalkStepRamp)field.GetValue(controller);
            Assert.IsNotNull(ramp);
            Assert.IsTrue(ramp.Enabled);
            Assert.Less(ramp.FirstStepScale, 1f);
            Assert.GreaterOrEqual(ramp.RampSteps, 1);
            Assert.LessOrEqual(ramp.RampSteps, 3);
        }
        finally {
            UnityEngine.Object.DestroyImmediate(host);
        }
    }
}
