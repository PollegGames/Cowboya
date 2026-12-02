using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Upward lift current for the shaft trigger (in place of an AreaEffector2D).
/// Each dynamic body inside is driven toward a target rise speed instead of receiving a fixed force:
/// gravity (with its gravity scale) and linear damping are cancelled, then the missing speed is added,
/// up to a maximum acceleration. Mass does not matter, and a body held back (ragdoll limb outside,
/// carried load, player walking) gets more push until it rises again.
/// Near the top of the trigger a brake zone slows the body down to an exit speed chosen so that it
/// coasts exactly <see cref="coastHeight"/> above the top of the current: it reaches the arrival floor
/// and does not fly on to the floor above.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class LiftUpdraft2D : MonoBehaviour {
    [Header("Rise")]
    [Tooltip("Rise speed (m/s) the current aims for in the shaft. Same for every body, whatever its mass.")]
    [SerializeField, Min(0.1f)] private float riseSpeed = 9f;
    [Tooltip("Maximum extra upward acceleration (m/s², on top of cancelled gravity) used to reach the rise speed.")]
    [SerializeField, Min(0f)] private float maxAcceleration = 35f;
    [Tooltip("How fast the speed error is corrected (1/s). Higher = stiffer current.")]
    [SerializeField, Min(0.1f)] private float response = 10f;

    [Header("Brake at the top (counter force)")]
    [Tooltip("Height (m) of the brake zone, measured down from the top of the trigger.")]
    [SerializeField, Min(0f)] private float brakeZoneHeight = 3.5f;
    [Tooltip("Height (m) a body coasts above the top of the trigger once it leaves the current. Must clear the arrival floor but stay well below the next floor.")]
    [SerializeField, Min(0f)] private float coastHeight = 2.5f;
    [Tooltip("Maximum braking deceleration (m/s²). Above gravity the brake pushes down.")]
    [SerializeField, Min(0f)] private float maxBrakeDeceleration = 35f;

    [Header("Filter")]
    [Tooltip("Layers affected (Player and Enemy by default).")]
    [SerializeField] private LayerMask affectedLayers = 192;

    private static readonly Dictionary<Rigidbody2D, int> liftedBodies = new Dictionary<Rigidbody2D, int>();

    private readonly Dictionary<Rigidbody2D, int> bodies = new Dictionary<Rigidbody2D, int>();
    private readonly List<Rigidbody2D> buffer = new List<Rigidbody2D>();
    private Collider2D zone;

    /// <summary>
    /// True while the body is inside an active lift current. Used to pause effects that cap upward speed
    /// (e.g. walk grounding of the player).
    /// </summary>
    public static bool IsLifting(Rigidbody2D body) {
        return body != null && liftedBodies.ContainsKey(body);
    }

    /// <summary>
    /// Exit speed (m/s) at the top of the current so that a body with the given gravity (m/s², positive)
    /// coasts <paramref name="coastHeight"/> higher before falling back.
    /// </summary>
    public static float ComputeExitSpeed(float coastHeight, float gravity) {
        return Mathf.Sqrt(2f * Mathf.Max(0f, gravity) * Mathf.Max(0f, coastHeight));
    }

    /// <summary>
    /// Target upward speed (m/s) for a body <paramref name="distanceBelowTop"/> metres below the top of the trigger.
    /// Constant speed below the brake zone, constant deceleration inside it down to the exit speed, then the
    /// ballistic speed above the top (no extra push once the body is out).
    /// </summary>
    public static float ComputeTargetSpeed(float distanceBelowTop, float riseSpeed, float brakeZoneHeight, float exitSpeed, float gravity) {
        riseSpeed = Mathf.Max(0f, riseSpeed);
        float exit = Mathf.Clamp(exitSpeed, 0f, riseSpeed);

        if (distanceBelowTop <= 0f) {
            return Mathf.Sqrt(Mathf.Max(0f, exit * exit + 2f * Mathf.Max(0f, gravity) * distanceBelowTop));
        }
        if (brakeZoneHeight <= 0f || distanceBelowTop >= brakeZoneHeight) {
            return riseSpeed;
        }

        float t = distanceBelowTop / brakeZoneHeight;
        return Mathf.Sqrt(exit * exit + (riseSpeed * riseSpeed - exit * exit) * t);
    }

    /// <summary>
    /// Upward acceleration (m/s²) to apply to a body: cancels gravity and linear damping, then corrects the
    /// speed error, clamped between -<paramref name="maxBrakeDeceleration"/> and <paramref name="maxAcceleration"/>.
    /// Multiply by the body mass to get the force.
    /// </summary>
    public static float ComputeAcceleration(float currentSpeed, float targetSpeed, float gravity, float linearDamping,
        float response, float maxAcceleration, float maxBrakeDeceleration) {
        float control = (targetSpeed - currentSpeed) * response;
        control = Mathf.Clamp(control, -Mathf.Max(0f, maxBrakeDeceleration), Mathf.Max(0f, maxAcceleration));
        return Mathf.Max(0f, gravity) + Mathf.Max(0f, linearDamping) * currentSpeed + control;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() {
        liftedBodies.Clear();
    }

    private void Awake() {
        zone = GetComponent<Collider2D>();
    }

    private void OnDisable() {
        foreach (Rigidbody2D body in bodies.Keys) {
            Unregister(body);
        }
        bodies.Clear();
    }

    private void OnTriggerEnter2D(Collider2D other) {
        Rigidbody2D body = GetBody(other);
        if (body == null) return;
        bodies.TryGetValue(body, out int count);
        bodies[body] = count + 1;
        if (count == 0) Register(body);
    }

    private void OnTriggerExit2D(Collider2D other) {
        Rigidbody2D body = GetBody(other);
        if (body == null || !bodies.TryGetValue(body, out int count)) return;
        if (count <= 1) {
            bodies.Remove(body);
            Unregister(body);
        } else {
            bodies[body] = count - 1;
        }
    }

    private void FixedUpdate() {
        if (bodies.Count == 0) return;
        if (zone == null) zone = GetComponent<Collider2D>();

        buffer.Clear();
        buffer.AddRange(bodies.Keys);
        float topY = zone.bounds.max.y;
        float worldGravity = -Physics2D.gravity.y;

        foreach (Rigidbody2D body in buffer) {
            if (body == null || !body.gameObject.activeInHierarchy) {
                bodies.Remove(body);
                Unregister(body);
                continue;
            }
            if (body.bodyType != RigidbodyType2D.Dynamic || !body.simulated) continue;

            float gravity = worldGravity * body.gravityScale;
            float exitSpeed = ComputeExitSpeed(coastHeight, gravity);
            float target = ComputeTargetSpeed(topY - body.worldCenterOfMass.y, riseSpeed, brakeZoneHeight, exitSpeed, gravity);
            float acceleration = ComputeAcceleration(body.linearVelocity.y, target, gravity, body.linearDamping,
                response, maxAcceleration, maxBrakeDeceleration);
            body.AddForce(Vector2.up * (acceleration * body.mass), ForceMode2D.Force);
        }
    }

    private Rigidbody2D GetBody(Collider2D other) {
        if (other == null || (affectedLayers.value & (1 << other.gameObject.layer)) == 0) return null;
        return other.attachedRigidbody;
    }

    private static void Register(Rigidbody2D body) {
        liftedBodies.TryGetValue(body, out int count);
        liftedBodies[body] = count + 1;
    }

    private static void Unregister(Rigidbody2D body) {
        if (ReferenceEquals(body, null) || !liftedBodies.TryGetValue(body, out int count)) return;
        if (count <= 1) liftedBodies.Remove(body);
        else liftedBodies[body] = count - 1;
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected() {
        Collider2D c = zone != null ? zone : GetComponent<Collider2D>();
        if (c == null) return;
        Bounds b = c.bounds;
        float brakeBottom = Mathf.Max(b.min.y, b.max.y - brakeZoneHeight);
        Gizmos.color = new Color(1f, 0.5f, 0f, 0.35f);
        Gizmos.DrawCube(new Vector3(b.center.x, (brakeBottom + b.max.y) * 0.5f, b.center.z),
            new Vector3(b.size.x, b.max.y - brakeBottom, 0.01f));
        Gizmos.color = Color.cyan;
        float apex = b.max.y + coastHeight;
        Gizmos.DrawLine(new Vector3(b.min.x, apex, b.center.z), new Vector3(b.max.x, apex, b.center.z));
    }
#endif
}
