using System;
using UnityEngine;

/// <summary>
/// Makes the first steps of a walk shorter: the first step uses <see cref="FirstStepScale"/> of the
/// full stride, then each completed step grows the stride linearly until the full size is reached
/// after <see cref="RampSteps"/> steps. A step is completed each time the walk cycle crosses a foot
/// plant phase.
/// </summary>
[Serializable]
public sealed class WalkStepRamp {
    [Tooltip("Shorter first steps, growing to the full stride.")]
    [SerializeField] private bool enabled = true;
    [Tooltip("Stride of the first step, as a share of the full stride (1 = no ramp).")]
    [SerializeField, Range(0.05f, 1f)] private float firstStepScale = 0.4f;
    [Tooltip("Number of steps to grow from the first step size to the full stride.")]
    [SerializeField, Range(1, 5)] private int rampSteps = 2;

    private int stepsTaken;
    private float lastPhase = -1f;

    public WalkStepRamp() {
    }

    public WalkStepRamp(bool enabled, float firstStepScale, int rampSteps) {
        this.enabled = enabled;
        this.firstStepScale = firstStepScale;
        this.rampSteps = rampSteps;
    }

    public bool Enabled => enabled;
    public float FirstStepScale => firstStepScale;
    public int RampSteps => rampSteps;

    /// <summary>Steps completed since the walk started.</summary>
    public int StepsTaken => stepsTaken;

    /// <summary>Stride of the current step (0-1 of the full stride).</summary>
    public float CurrentScale => enabled ? ScaleForStep(stepsTaken, firstStepScale, rampSteps) : 1f;

    /// <summary>
    /// Stride (0-1 of the full stride) of the step with this index: step 0 uses the first step scale,
    /// step <paramref name="steps"/> and later the full stride.
    /// </summary>
    public static float ScaleForStep(int stepIndex, float firstScale, int steps) {
        float first = Mathf.Clamp01(firstScale);
        if (steps <= 0 || stepIndex >= steps) {
            return 1f;
        }

        return Mathf.Lerp(first, 1f, Mathf.Max(0, stepIndex) / (float)steps);
    }

    /// <summary>Starts a new walk: the next step is a first step again.</summary>
    public void Reset() {
        stepsTaken = 0;
        lastPhase = -1f;
    }

    /// <summary>
    /// Advances with the current walk cycle phase (0-1, or negative when the walk cycle is not
    /// playing) and counts the foot plants crossed since the last call.
    /// </summary>
    public void Advance(float phase, float[] footPlantPhases) {
        if (phase < 0f) {
            return;
        }

        if (lastPhase < 0f) {
            lastPhase = phase;
            return;
        }

        float travelled = Mathf.Repeat(phase - lastPhase, 1f);
        if (travelled > 0f && footPlantPhases != null) {
            foreach (float plant in footPlantPhases) {
                float distance = Mathf.Repeat(plant - lastPhase, 1f);
                if (distance > 0f && distance <= travelled) {
                    stepsTaken++;
                }
            }
        }

        lastPhase = phase;
    }
}
