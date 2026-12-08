using UnityEngine;

/// <summary>
/// Bends the knees while the robot rolls on its wheels, toward the direction of travel (mirrored when rolling
/// the other way), more with speed, and straightens the legs when it stops. Works on the animated master
/// legs after the 2D IK and before <see cref="CowBoya.Robots.SimplePuppetBinder"/> copies them to the puppet:
/// the thigh turns by the bend angle and the shin back by twice that, so each wheel stays under its hip and
/// the body sinks a little.
/// </summary>
[DefaultExecutionOrder(-5)] // After IKManager2D (-10), before SimplePuppetBinder (0).
public sealed class WheelKneeBend : MonoBehaviour {
    [System.Serializable]
    public struct Leg {
        [Tooltip("Master thigh bone (Cowboy_Master/Hips_Bone/xUpLeg_Bone).")]
        public Transform Thigh;
        [Tooltip("Master shin bone, child of the thigh (xFoot_Bone).")]
        public Transform Shin;
    }

    [SerializeField] private RobotWheelDrive wheelDrive;
    [SerializeField] private RobotStateController robotState;
    [SerializeField] private Leg[] legs = new Leg[0];

    [Header("Bend")]
    [SerializeField, Range(0f, 60f), Tooltip("Thigh angle at full bend (degrees). The knee folds twice that.")]
    private float maxBendAngle = 25f;
    [SerializeField, Range(0.05f, 1f), Tooltip("Share of the top wheel speed at which the knees are fully bent.")]
    private float fullBendSpeedShare = 0.5f;
    [SerializeField, Min(0f), Tooltip("Seconds for the knees to reach a new bend (smoothing).")]
    private float bendTime = 0.15f;
    [SerializeField, Tooltip("Flip if the knees bend backward instead of toward the direction of travel.")]
    private bool invertDirection;

    private float bend;

    /// <summary>Current signed thigh angle in degrees (positive = rolling right).</summary>
    public float Bend => bend;

    private void Awake() {
        if (wheelDrive == null)
            wheelDrive = GetComponent<RobotWheelDrive>();
        if (robotState == null)
            robotState = GetComponent<RobotStateController>();
    }

    private void LateUpdate() {
        float target = 0f;
        bool alive = robotState == null || robotState.CurrentState == RobotState.Alive;
        if (wheelDrive != null && wheelDrive.WheelsOn && alive)
            target = TargetBend(wheelDrive.WheelSpeed, wheelDrive.MaxWheelSpeed, maxBendAngle, fullBendSpeedShare);

        bend = bendTime > 0f
            ? Mathf.Lerp(bend, target, 1f - Mathf.Exp(-Time.deltaTime / bendTime))
            : target;
        float thighTurn = invertDirection ? -bend : bend;
        EnsureCache();
        for (int i = 0; i < legs.Length; i++) {
            if (legs[i].Thigh == null || legs[i].Shin == null)
                continue;
            thighWrite[i] = Apply(legs[i].Thigh, thighWrite[i], thighTurn);
            shinWrite[i] = Apply(legs[i].Shin, shinWrite[i], -2f * thighTurn);
        }
    }

    private struct Written {
        public bool Has;
        public Quaternion Rotation;
        public float Angle;
    }

    private Written[] thighWrite;
    private Written[] shinWrite;

    private void EnsureCache() {
        if (thighWrite == null || thighWrite.Length != legs.Length) {
            thighWrite = new Written[legs.Length];
            shinWrite = new Written[legs.Length];
        }
    }

    /// <summary>
    /// Turns a bone by <paramref name="angle"/> from its pose of this frame. When nothing rewrote the bone since
    /// the last frame (no animation or IK on it), the previous turn is taken off first, so it never adds up.
    /// </summary>
    private static Written Apply(Transform bone, Written previous, float angle) {
        Quaternion pose = bone.localRotation;
        if (previous.Has && Quaternion.Angle(pose, previous.Rotation) < 0.001f)
            pose *= Quaternion.Euler(0f, 0f, -previous.Angle);

        Quaternion turned = pose * Quaternion.Euler(0f, 0f, angle);
        bone.localRotation = turned;
        return new Written { Has = true, Rotation = turned, Angle = angle };
    }

    /// <summary>
    /// Signed thigh angle for a wheel speed: grows with speed up to <paramref name="maxAngle"/>, reached at
    /// <paramref name="fullShare"/> of the top speed, same sign as the speed.
    /// </summary>
    public static float TargetBend(float wheelSpeed, float maxWheelSpeed, float maxAngle, float fullShare) {
        if (maxWheelSpeed <= 0f || fullShare <= 0f)
            return 0f;
        float amount = Mathf.Clamp01(Mathf.Abs(wheelSpeed) / (maxWheelSpeed * fullShare));
        return Mathf.Sign(wheelSpeed) * amount * maxAngle;
    }
}
