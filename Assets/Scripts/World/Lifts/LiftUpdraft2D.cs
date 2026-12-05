using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Upward lift current for the shaft trigger (in place of an AreaEffector2D).
/// A robot (every Rigidbody2D under its <see cref="RobotStateController"/>, e.g. the 13 bones of the player
/// ragdoll) is pushed as one block as soon as any of its parts is inside the trigger, so the parts that
/// already left the top keep being carried instead of hanging on the parts still inside. Loose objects
/// (cubes, batteries) are pushed on their own.
/// Each body gets its gravity (with its gravity scale) and linear damping cancelled, plus a strong common
/// acceleration toward a rise speed. Near the top a strong counter force brakes the block so that its lowest
/// part stops <see cref="stopHeightAboveTop"/> above the top of the trigger, above the arrival floor; the
/// block stays carried up to that point, then is released at <see cref="releaseSpeed"/> and lands on the floor.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class LiftUpdraft2D : MonoBehaviour {
    [Header("Rise")]
    [Tooltip("Rise speed (m/s) the current aims for in the shaft. Same for every body, whatever its mass.")]
    [SerializeField, Min(0.1f)] private float riseSpeed = 14f;
    [Tooltip("Maximum upward acceleration (m/s²) added on top of cancelled gravity to reach the rise speed.")]
    [SerializeField, Min(0f)] private float maxAcceleration = 120f;
    [Tooltip("How fast the speed error is corrected (1/s). Higher = stiffer current.")]
    [SerializeField, Min(0.1f)] private float response = 12f;

    [Header("Counter force at the top")]
    [Tooltip("Height (m) above the top of the trigger where the lowest part of a robot is stopped and released. Must be above the arrival floor (about 0.4 m above the top) and well below the next floor.")]
    [SerializeField, Min(0f)] private float stopHeightAboveTop = 1f;
    [Tooltip("Height (m) of the brake zone, measured down from the stop point, where the counter force slows the rise.")]
    [SerializeField, Min(0f)] private float brakeZoneHeight = 4f;
    [Tooltip("Upward speed (m/s) left when the robot is released at the stop point.")]
    [SerializeField, Min(0f)] private float releaseSpeed = 2f;
    [Tooltip("Maximum braking deceleration (m/s²) of the counter force. Above gravity it pushes down.")]
    [SerializeField, Min(0f)] private float maxBrakeDeceleration = 120f;

    [Header("Filter")]
    [Tooltip("Layers affected (Player and Enemy by default).")]
    [SerializeField] private LayerMask affectedLayers = 192;

    private const float StickBelowTop = 0.5f;

    private static readonly Dictionary<Rigidbody2D, int> liftedBodies = new Dictionary<Rigidbody2D, int>();

    private readonly Dictionary<Rigidbody2D, int> contacts = new Dictionary<Rigidbody2D, int>();
    private readonly Dictionary<Transform, List<Rigidbody2D>> groupCache = new Dictionary<Transform, List<Rigidbody2D>>();
    private readonly HashSet<Transform> touchingGroups = new HashSet<Transform>();
    private readonly HashSet<Transform> activeGroups = new HashSet<Transform>();
    private readonly HashSet<Transform> rising = new HashSet<Transform>();
    private readonly HashSet<Transform> risingNext = new HashSet<Transform>();
    private readonly HashSet<Rigidbody2D> carried = new HashSet<Rigidbody2D>();
    private readonly HashSet<Rigidbody2D> carriedNext = new HashSet<Rigidbody2D>();
    private readonly List<Rigidbody2D> buffer = new List<Rigidbody2D>();
    private Collider2D zone;

    /// <summary>
    /// True while the body is carried by an active lift current. Used to pause effects that cap upward speed
    /// (e.g. walk grounding of the player).
    /// </summary>
    public static bool IsLifting(Rigidbody2D body) {
        return body != null && liftedBodies.ContainsKey(body);
    }

    /// <summary>
    /// Target upward speed (m/s) for a body <paramref name="distanceBelowStop"/> metres below the stop point.
    /// Rise speed below the brake zone, constant deceleration inside it down to the release speed, then the
    /// ballistic speed above the stop point (anything faster is braked).
    /// </summary>
    public static float ComputeTargetSpeed(float distanceBelowStop, float riseSpeed, float brakeZoneHeight, float releaseSpeed, float gravity) {
        riseSpeed = Mathf.Max(0f, riseSpeed);
        float release = Mathf.Clamp(releaseSpeed, 0f, riseSpeed);

        if (distanceBelowStop <= 0f) {
            return Mathf.Sqrt(Mathf.Max(0f, release * release + 2f * Mathf.Max(0f, gravity) * distanceBelowStop));
        }
        if (brakeZoneHeight <= 0f || distanceBelowStop >= brakeZoneHeight) {
            return riseSpeed;
        }

        float t = distanceBelowStop / brakeZoneHeight;
        return Mathf.Sqrt(release * release + (riseSpeed * riseSpeed - release * release) * t);
    }

    /// <summary>
    /// Rate (m/s², negative or zero) at which the target speed falls for a body rising at
    /// <paramref name="currentSpeed"/>. Added to the control so the body follows the brake curve without lag.
    /// </summary>
    public static float ComputeTargetSlope(float distanceBelowStop, float currentSpeed, float riseSpeed, float brakeZoneHeight,
        float releaseSpeed, float gravity) {
        float speed = Mathf.Max(0f, currentSpeed);
        bool belowBrake = brakeZoneHeight > 0f ? distanceBelowStop >= brakeZoneHeight : distanceBelowStop > 0f;
        if (speed <= 0f || belowBrake) return 0f;

        float target = ComputeTargetSpeed(distanceBelowStop, riseSpeed, brakeZoneHeight, releaseSpeed, gravity);
        if (target < 0.01f) return -Mathf.Max(0f, gravity);

        if (distanceBelowStop > 0f) {
            float rise = Mathf.Max(0f, riseSpeed);
            float release = Mathf.Clamp(releaseSpeed, 0f, rise);
            return -(rise * rise - release * release) / (2f * brakeZoneHeight * target) * speed;
        }
        return -Mathf.Max(0f, gravity) / target * speed;
    }

    /// <summary>
    /// Common control acceleration (m/s², on top of cancelled gravity and damping) for a robot whose lowest part
    /// is <paramref name="distanceBelowStop"/> metres below the stop point: strong push up to the rise speed,
    /// then the counter force of the brake zone, clamped between -<paramref name="maxBrakeDeceleration"/>
    /// and <paramref name="maxAcceleration"/>.
    /// </summary>
    public static float ComputeLiftControl(float distanceBelowStop, float currentSpeed, float gravity, float riseSpeed,
        float maxAcceleration, float response, float brakeZoneHeight, float releaseSpeed, float maxBrakeDeceleration) {
        float target = ComputeTargetSpeed(distanceBelowStop, riseSpeed, brakeZoneHeight, releaseSpeed, gravity);
        float slope = ComputeTargetSlope(distanceBelowStop, currentSpeed, riseSpeed, brakeZoneHeight, releaseSpeed, gravity);
        float control = (target - currentSpeed) * Mathf.Max(0f, response) + slope;
        return Mathf.Clamp(control, -Mathf.Max(0f, maxBrakeDeceleration), Mathf.Max(0f, maxAcceleration));
    }

    /// <summary>
    /// Upward acceleration (m/s²) to apply to one body: cancels its gravity and linear damping, then adds the
    /// common control (see <see cref="ComputeLiftControl"/>). Multiply by the body mass to get the force.
    /// </summary>
    public static float ComputeBodyAcceleration(float bodySpeed, float bodyGravity, float linearDamping, float control) {
        return Mathf.Max(0f, bodyGravity) + Mathf.Max(0f, linearDamping) * bodySpeed + control;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() {
        liftedBodies.Clear();
    }

    private void Awake() {
        zone = GetComponent<Collider2D>();
    }

    private void OnDisable() {
        foreach (Rigidbody2D body in carried) {
            Unregister(body);
        }
        carried.Clear();
        contacts.Clear();
        groupCache.Clear();
        rising.Clear();
    }

    private void OnTriggerEnter2D(Collider2D other) {
        Rigidbody2D body = GetBody(other);
        if (body == null) return;
        contacts.TryGetValue(body, out int count);
        contacts[body] = count + 1;
    }

    private void OnTriggerExit2D(Collider2D other) {
        Rigidbody2D body = GetBody(other);
        if (body == null || !contacts.TryGetValue(body, out int count)) return;
        if (count <= 1) contacts.Remove(body);
        else contacts[body] = count - 1;
    }

    private void FixedUpdate() {
        carriedNext.Clear();
        risingNext.Clear();
        if (contacts.Count > 0 || rising.Count > 0) {
            if (zone == null) zone = GetComponent<Collider2D>();
            CollectActiveGroups();
            float topY = zone.bounds.max.y;
            float stopY = topY + stopHeightAboveTop;
            float worldGravity = -Physics2D.gravity.y;
            foreach (Transform root in activeGroups) {
                PushGroup(root, topY, stopY, worldGravity);
            }
        }
        rising.Clear();
        rising.UnionWith(risingNext);
        SyncCarried();
    }

    /// <summary>
    /// Robots with a part inside the trigger, plus robots carried last step that have not reached the stop
    /// point yet (their parts may all be above the top of the trigger by then).
    /// </summary>
    private void CollectActiveGroups() {
        touchingGroups.Clear();
        buffer.Clear();
        buffer.AddRange(contacts.Keys);
        foreach (Rigidbody2D body in buffer) {
            if (body == null || !body.gameObject.activeInHierarchy) {
                contacts.Remove(body);
                continue;
            }
            Transform root = GetGroupRoot(body);
            if (!groupCache.ContainsKey(root)) {
                groupCache[root] = BuildGroup(root, body);
            }
            touchingGroups.Add(root);
        }

        activeGroups.Clear();
        activeGroups.UnionWith(touchingGroups);
        foreach (Transform root in rising) {
            if (root != null && groupCache.ContainsKey(root)) activeGroups.Add(root);
        }
    }

    /// <summary>Pushes every body of one robot with the same control, driven by its lowest part.</summary>
    private void PushGroup(Transform root, float topY, float stopY, float worldGravity) {
        List<Rigidbody2D> group = groupCache[root];
        float totalMass = 0f;
        float momentum = 0f;
        float weightedGravity = 0f;
        float lowestY = float.MaxValue;
        foreach (Rigidbody2D body in group) {
            if (!IsPushable(body)) continue;
            float mass = body.mass;
            totalMass += mass;
            momentum += mass * body.linearVelocity.y;
            weightedGravity += mass * worldGravity * body.gravityScale;
            lowestY = Mathf.Min(lowestY, body.worldCenterOfMass.y);
        }
        if (totalMass <= 0f) return;

        float distanceBelowStop = stopY - lowestY;
        bool touching = touchingGroups.Contains(root);
        if (distanceBelowStop <= 0f && !touching) return; // reached the stop point: released

        // Keep carrying it once it has passed the top of the trigger, until the stop point. Lower down it must
        // touch the trigger, so a robot that walks out of the shaft sideways is not carried up the wall.
        if (distanceBelowStop > 0f && lowestY > topY - StickBelowTop) risingNext.Add(root);

        float speed = momentum / totalMass;
        float gravity = weightedGravity / totalMass;
        float control = ComputeLiftControl(distanceBelowStop, speed, gravity, riseSpeed, maxAcceleration, response,
            brakeZoneHeight, releaseSpeed, maxBrakeDeceleration);

        foreach (Rigidbody2D body in group) {
            if (!IsPushable(body)) continue;
            float acceleration = ComputeBodyAcceleration(body.linearVelocity.y, worldGravity * body.gravityScale, body.linearDamping, control);
            body.AddForce(Vector2.up * (acceleration * body.mass), ForceMode2D.Force);
            carriedNext.Add(body);
        }
    }

    private void SyncCarried() {
        foreach (Rigidbody2D body in carried) {
            if (!carriedNext.Contains(body)) Unregister(body);
        }
        foreach (Rigidbody2D body in carriedNext) {
            if (!carried.Contains(body)) Register(body);
        }
        carried.Clear();
        carried.UnionWith(carriedNext);
    }

    private static bool IsPushable(Rigidbody2D body) {
        return body != null && body.gameObject.activeInHierarchy && body.simulated && body.bodyType == RigidbodyType2D.Dynamic;
    }

    private static Transform GetGroupRoot(Rigidbody2D body) {
        RobotStateController robot = body.GetComponentInParent<RobotStateController>();
        return robot != null ? robot.transform : body.transform;
    }

    private List<Rigidbody2D> BuildGroup(Transform root, Rigidbody2D enteringBody) {
        var group = new List<Rigidbody2D>();
        if (root == enteringBody.transform) {
            group.Add(enteringBody);
            return group;
        }
        foreach (Rigidbody2D body in root.GetComponentsInChildren<Rigidbody2D>()) {
            if ((affectedLayers.value & (1 << body.gameObject.layer)) != 0) group.Add(body);
        }
        if (!group.Contains(enteringBody)) group.Add(enteringBody);
        return group;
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
        float stopY = b.max.y + stopHeightAboveTop;
        float brakeBottom = Mathf.Max(b.min.y, stopY - brakeZoneHeight);
        Gizmos.color = new Color(1f, 0.5f, 0f, 0.35f);
        Gizmos.DrawCube(new Vector3(b.center.x, (brakeBottom + stopY) * 0.5f, b.center.z),
            new Vector3(b.size.x, stopY - brakeBottom, 0.01f));
        Gizmos.color = Color.cyan;
        Gizmos.DrawLine(new Vector3(b.min.x, stopY, b.center.z), new Vector3(b.max.x, stopY, b.center.z));
    }
#endif
}
