using CowBoya.Robots;
using UnityEngine;

/// <summary>
/// Lets the Evil Boss catch the player with its hands, the way the player catches robots.
/// Added to the player at runtime by <see cref="EvilBossBrain"/> (the player prefab is not modified).
/// Only a grabber carrying an <see cref="EvilBossBrain"/> may grab: the player's own hands ignore it.
/// While held, the player goes limp (puppet binder off) and is pulled toward the hand by a capped
/// TargetJoint2D; on release it gets the throw impulse.
/// </summary>
[DisallowMultipleComponent]
public class PlayerGrabbableByEnemy : MonoBehaviour, IGrabbable, IGrabContextReceiver, IGrabControllerDetachReceiver {
    [SerializeField, Range(1f, 15f)] private float frequency = 6f;
    [SerializeField, Range(0f, 1f)] private float dampingRatio = 0.8f;
    [SerializeField, Min(0f), Tooltip("Largest pull acceleration (m/s²) on the whole player toward the hand.")]
    private float maxPullAcceleration = 90f;
    [SerializeField, Min(0f), Tooltip("Multiplier on the grabber's throw force, applied as an impulse scaled by the player's mass.")]
    private float throwImpulseMultiplier = 1f;
    [SerializeField, Min(0f)] private float releaseVelocityLimit = 18f;

    private RobotStateController stateController;
    private SimplePuppetBinder puppetBinder;
    private Collider2D sourceCollider;
    private Rigidbody2D activeBody;
    private TargetJoint2D activeJoint;
    private bool binderWasEnabled;
    private bool grabbed;

    /// <summary>True while an Evil Boss holds the player.</summary>
    public bool IsGrabbed => grabbed;

    /// <summary>
    /// Adds the component to the player root when it is missing and returns it.
    /// </summary>
    public static PlayerGrabbableByEnemy Ensure(GameObject player) {
        if (player == null) {
            return null;
        }

        return player.TryGetComponent(out PlayerGrabbableByEnemy existing)
            ? existing
            : player.AddComponent<PlayerGrabbableByEnemy>();
    }

    /// <summary>
    /// Whether a grabber owning <paramref name="grabberInventory"/> may grab this player.
    /// Only Evil Bosses may, and never the player itself.
    /// </summary>
    public static bool IsAllowedGrabber(Inventory grabberInventory, Transform player) {
        if (grabberInventory == null || player == null) {
            return false;
        }

        if (grabberInventory.transform.IsChildOf(player) || player.IsChildOf(grabberInventory.transform)) {
            return false;
        }

        return EvilBossRules.IsEvilBoss(grabberInventory);
    }

    private void Awake() {
        stateController = GetComponent<RobotStateController>();
        puppetBinder = GetComponent<SimplePuppetBinder>();
    }

    private void OnDisable() {
        if (grabbed) {
            EndGrab(Vector2.zero);
        }
    }

    /// <inheritdoc />
    public bool CanBeGrabbed(Inventory inventory) {
        if (grabbed || !IsAllowedGrabber(inventory, transform)) {
            return false;
        }

        return stateController == null || stateController.CurrentState != RobotState.Dead;
    }

    /// <inheritdoc />
    public void SetGrabContext(Collider2D collider, Vector2 grabOrigin) {
        sourceCollider = collider;
    }

    /// <inheritdoc />
    public void OnGrab(Transform grabParent) {
        if (grabbed || grabParent == null) {
            return;
        }

        activeBody = ResolveBody();
        if (activeBody == null) {
            return;
        }

        grabbed = true;
        if (puppetBinder != null) {
            binderWasEnabled = puppetBinder.enabled;
            puppetBinder.enabled = false;
        }

        activeJoint = activeBody.gameObject.AddComponent<TargetJoint2D>();
        activeJoint.autoConfigureTarget = false;
        activeJoint.anchor = activeBody.transform.InverseTransformPoint(activeBody.worldCenterOfMass);
        activeJoint.frequency = frequency;
        activeJoint.dampingRatio = dampingRatio;
        activeJoint.maxForce = TotalMass() * maxPullAcceleration;
        activeJoint.target = grabParent.position;
    }

    /// <inheritdoc />
    public void OnAttract(Vector2 attractPoint) {
        if (grabbed && activeJoint != null) {
            activeJoint.target = attractPoint;
        }
    }

    /// <inheritdoc />
    public void OnRelease(Vector2 throwForce) {
        EndGrab(throwForce);
    }

    /// <inheritdoc />
    public void OnDetachedFromGrabController() {
        EndGrab(Vector2.zero);
    }

    private void EndGrab(Vector2 throwForce) {
        if (!grabbed) {
            return;
        }

        grabbed = false;
        if (activeJoint != null) {
            Destroy(activeJoint);
        }

        activeJoint = null;
        if (activeBody != null) {
            activeBody.linearVelocity = Vector2.ClampMagnitude(activeBody.linearVelocity, releaseVelocityLimit);
            if (throwForce != Vector2.zero) {
                activeBody.AddForce(throwForce * throwImpulseMultiplier * activeBody.mass, ForceMode2D.Impulse);
            }
        }

        bool alive = stateController == null || stateController.CurrentState == RobotState.Alive;
        if (puppetBinder != null && binderWasEnabled && alive) {
            puppetBinder.enabled = true;
        }

        activeBody = null;
        sourceCollider = null;
    }

    private Rigidbody2D ResolveBody() {
        if (sourceCollider != null && sourceCollider.attachedRigidbody != null
            && sourceCollider.attachedRigidbody.transform.IsChildOf(transform)) {
            return sourceCollider.attachedRigidbody;
        }

        if (TryGetComponent(out PlayerMovementController movement) && movement.BodyReference != null) {
            return movement.BodyReference;
        }

        return GetComponentInChildren<Rigidbody2D>();
    }

    private float TotalMass() {
        float mass = 0f;
        foreach (Rigidbody2D body in GetComponentsInChildren<Rigidbody2D>()) {
            if (body.bodyType == RigidbodyType2D.Dynamic) {
                mass += body.mass;
            }
        }

        return Mathf.Max(0.1f, mass);
    }
}
