using UnityEngine;

/// <summary>
/// Drives a robot that rolls on wheels instead of walking. Each wheel is a rigidbody held under a foot by a
/// <see cref="WheelJoint2D"/> (joint on the foot, wheel as connected body) whose motor turns the wheel.
/// <see cref="RobotLocomotionController"/> hands the horizontal input to <see cref="Drive"/> and keeps the
/// legs in the idle pose. The motor lets go (free wheels) when the robot is not alive or nobody drives it
/// (faint, held by a machine), so the ragdoll is never pushed by its own wheels.
/// </summary>
public class RobotWheelDrive : MonoBehaviour {
    [Header("References")]
    [SerializeField, Tooltip("Joints holding the wheels: on the foot, connected body = the wheel.")]
    private WheelJoint2D[] wheels = new WheelJoint2D[0];
    [SerializeField] private RobotStateController robotState;
    [SerializeField] private RobotLocomotionController locomotion;

    [Header("Rolling")]
    [SerializeField, Min(0f), Tooltip("Wheel speed at full input (degrees per second). 360 = one turn per second.")]
    private float maxWheelSpeed = 360f;
    [SerializeField, Min(0f), Tooltip("How fast the wheels speed up (degrees per second, per second).")]
    private float acceleration = 900f;
    [SerializeField, Min(0f), Tooltip("How fast the wheels slow down when the input is released or reversed.")]
    private float deceleration = 1800f;
    [SerializeField, Min(0f), Tooltip("Strength of the wheel motors. Also the braking strength when stopped.")]
    private float maxMotorTorque = 40f;
    [SerializeField, Tooltip("When stopped, the motors hold the wheels still (no rolling down slopes).")]
    private bool brakeWhenIdle = true;
    [SerializeField, Min(0f), Tooltip("Seconds without a Drive call before the motors let go (faint, machine hold).")]
    private float releaseDelay = 0.15f;

    [Header("Jump")]
    [SerializeField, Min(0f), Tooltip("Upward speed given to the whole body on a jump, when a wheel touches something. 0 = no jump.")]
    private float jumpVelocity = 9f;
    [SerializeField, Tooltip("Rigidbodies lifted by a jump. Empty = every rigidbody under this robot.")]
    private Rigidbody2D[] jumpBodies = new Rigidbody2D[0];

    /// <summary>
    /// Motor speed sign for rolling to the right: with the joint on the foot and the wheel as connected body,
    /// a negative motor speed turns the wheel clockwise.
    /// </summary>
    public const float RightMotorSign = -1f;

    private float input;
    private float wheelSpeed;
    private float lastDriveTime = float.NegativeInfinity;
    private readonly ContactPoint2D[] contacts = new ContactPoint2D[4];
    private static readonly ContactFilter2D SolidContacts = new ContactFilter2D { useTriggers = false };

    /// <summary>Joints holding the wheels.</summary>
    public WheelJoint2D[] Wheels => wheels;

    /// <summary>Current signed wheel speed in degrees per second (positive = rolling right).</summary>
    public float WheelSpeed => wheelSpeed;

    private void Awake() {
        if (robotState == null)
            robotState = GetComponent<RobotStateController>();
        if (locomotion == null)
            locomotion = GetComponent<RobotLocomotionController>();
        if (jumpBodies == null || jumpBodies.Length == 0)
            jumpBodies = GetComponentsInChildren<Rigidbody2D>(true);
    }

    private void OnEnable() {
        if (locomotion != null)
            locomotion.OnJumpStarted += HandleJumpStarted;
    }

    private void OnDisable() {
        if (locomotion != null)
            locomotion.OnJumpStarted -= HandleJumpStarted;
        ReleaseMotors();
    }

    /// <summary>
    /// Sets the rolling input for this frame (-1 = full left, 1 = full right). Call it every frame while the
    /// robot is controlled; the motors let go once the calls stop.
    /// </summary>
    public void Drive(float horizontalInput) {
        input = Mathf.Clamp(horizontalInput, -1f, 1f);
        lastDriveTime = Time.time;
    }

    private void FixedUpdate() {
        bool alive = robotState == null || robotState.CurrentState == RobotState.Alive;
        bool driven = Time.time - lastDriveTime <= releaseDelay;
        if (!alive || !driven) {
            wheelSpeed = 0f;
            ReleaseMotors();
            return;
        }

        wheelSpeed = StepWheelSpeed(wheelSpeed, input * maxWheelSpeed, acceleration, deceleration, Time.fixedDeltaTime);
        bool useMotor = brakeWhenIdle || Mathf.Abs(input) > 0f || Mathf.Abs(wheelSpeed) > 0.01f;
        ApplyMotors(useMotor, wheelSpeed * RightMotorSign);
    }

    /// <summary>
    /// Moves the wheel speed toward the target: <paramref name="acceleration"/> while speeding up in the same
    /// direction, <paramref name="deceleration"/> while slowing down or reversing.
    /// </summary>
    public static float StepWheelSpeed(float current, float target, float acceleration, float deceleration, float deltaTime) {
        bool speedingUp = Mathf.Abs(target) > Mathf.Abs(current) && (current == 0f || Mathf.Sign(target) == Mathf.Sign(current));
        float rate = speedingUp ? acceleration : deceleration;
        return Mathf.MoveTowards(current, target, rate * deltaTime);
    }

    /// <summary>True when a wheel touches something that is not part of this robot.</summary>
    public bool IsGrounded() {
        foreach (WheelJoint2D joint in wheels) {
            if (joint == null || joint.connectedBody == null)
                continue;
            if (joint.connectedBody.GetContacts(SolidContacts, contacts) > 0)
                return true;
        }

        return false;
    }

    private void HandleJumpStarted() {
        if (jumpVelocity <= 0f || !IsGrounded())
            return;

        foreach (Rigidbody2D body in jumpBodies) {
            if (body == null || body.bodyType != RigidbodyType2D.Dynamic)
                continue;
            Vector2 velocity = body.linearVelocity;
            velocity.y = Mathf.Max(velocity.y, jumpVelocity);
            body.linearVelocity = velocity;
        }
    }

    private void ApplyMotors(bool useMotor, float motorSpeed) {
        foreach (WheelJoint2D joint in wheels) {
            if (joint == null || !joint.enabled)
                continue;
            JointMotor2D motor = joint.motor;
            motor.motorSpeed = motorSpeed;
            motor.maxMotorTorque = maxMotorTorque;
            joint.motor = motor;
            joint.useMotor = useMotor;
        }
    }

    private void ReleaseMotors() {
        foreach (WheelJoint2D joint in wheels) {
            if (joint != null)
                joint.useMotor = false;
        }
    }
}
