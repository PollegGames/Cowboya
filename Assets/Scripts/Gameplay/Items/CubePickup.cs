using System;
using UnityEngine;

[RequireComponent(typeof(Rigidbody2D), typeof(TargetJoint2D))]
public class CubePickup : MonoBehaviour, IGrabbable, IGrabControllerDetachReceiver, IHandHeld
{

    [Header("Target Joint Settings")]
    [Tooltip("How springy the joint movement is. Recommended range: 5â€“15.")]
    [SerializeField, Range(5f, 15f)] private float frequency = 10f;
    [Tooltip("How much the joint resists oscillation. Recommended range: 0â€“1.")]
    [SerializeField, Range(0f, 1f)] private float dampingRatio = 0.9f;
    [Tooltip("Maximum force the joint can apply. Recommended range: 500â€“3000.")]
    [SerializeField, Range(500f, 3000f)] private float maxForce = 2000f;

    /// <summary>
    /// How springy the joint movement is.
    /// </summary>
    public float Frequency
    {
        get => frequency;
        set
        {
            frequency = value;
            if (joint != null)
                joint.frequency = frequency;
        }
    }

    /// <summary>
    /// How much the joint resists oscillation.
    /// </summary>
    public float DampingRatio
    {
        get => dampingRatio;
        set
        {
            dampingRatio = value;
            if (joint != null)
                joint.dampingRatio = dampingRatio;
        }
    }

    /// <summary>
    /// Maximum force the joint can apply.
    /// </summary>
    public float MaxForce
    {
        get => maxForce;
        set
        {
            maxForce = value;
            if (joint != null)
                joint.maxForce = maxForce;
        }
    }

    [Header("Visuals")]
    [SerializeField, Tooltip("Sorting order applied while the cube is held.")] private int heldSortingOrder = 20;
    [SerializeField, Tooltip("Sorting order applied when the cube is idle.")] private int idleSortingOrder = 0;

    private Rigidbody2D rb;
    private TargetJoint2D joint;
    private Transform followTarget;
    private Vector2 overrideAttractPoint;
    private bool hasOverrideAttractPoint;
    private bool attached = false;
    private bool wasStolen = false;
    private bool rigidAttachment;
    private RigidbodyInterpolation2D interpolationBeforeCarry;
    private bool fullKinematicContactsBeforeCarry;
    private Transform pendingDetachParent;

    /// <summary>True while a hand or a carrier (player, robot) holds this cube.</summary>
    public bool IsHeld => attached;

    public event Action<CubePickup> OnGrabbed;
    public event Action<CubePickup> OnReleased;
    private SpriteRenderer[] spriteRenderers;

    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        joint = GetComponent<TargetJoint2D>();
        CacheSpriteRenderers();
        ApplySortingOrder(idleSortingOrder);
        if (joint != null)
        {
            joint.enabled = false;
            joint.autoConfigureTarget = false;
            joint.target = rb.position;
            joint.frequency = frequency;
            joint.dampingRatio = dampingRatio;
            joint.maxForce = maxForce;
        }
    }

    private void FixedUpdate()
    {
        FlushPendingDetach();

        if (joint == null || !joint.enabled || followTarget == null)
            return;

        if (hasOverrideAttractPoint)
        {
            joint.target = overrideAttractPoint;
            hasOverrideAttractPoint = false;
            return;
        }

        joint.target = followTarget.position;
    }

    public void SetFollowTarget(Transform target)
    {
        followTarget = target;
        if (joint == null)
            joint = GetComponent<TargetJoint2D>();

        if (joint != null)
        {
            if (followTarget != null)
                joint.target = followTarget.position;
            joint.enabled = !rigidAttachment;
        }
        else
        {
            Debug.LogWarning($"{nameof(CubePickup)} on {name} is missing a {nameof(TargetJoint2D)} component.");
        }
    }

    public bool CanBeGrabbed(Inventory inventory)
    {
        return true;
    }

    public void OnGrab(Transform grabParent)
    {
        if (grabParent == null)
        {
            Debug.LogWarning($"{nameof(CubePickup)} received a null grab parent.");
            return;
        }

        var player = grabParent.GetComponentInParent<PlayerMovementController>();

        if (!wasStolen && transform.parent != null)
        {
            var brain = transform.parent.GetComponentInParent<RobotBrainNew>();
            var stateController = brain != null ? brain.GetComponent<RobotStateController>() : null;
            if (brain != null && stateController != null && stateController.CurrentState != RobotState.Dead && player != null)
            {
                wasStolen = true;
            }
        }

        RestoreDynamicAttachment();
        hasOverrideAttractPoint = false;
        attached = true;
        rb.simulated = true;

        pendingDetachParent = null;
        transform.SetParent(grabParent, true);
        TakeHolderDepth(grabParent);
        SetFollowTarget(grabParent);
        ApplySortingOrder(heldSortingOrder);

        OnGrabbed?.Invoke(this);
    }

    /// <summary>
    /// Secures cargo to one carrier anchor without a spring pulling against its parent transform.
    /// The collider stays simulated so another character can still take the cube.
    /// </summary>
    public void AttachToCarrier(Transform carryAnchor) {
        OnGrab(carryAnchor);
        // Grab listeners may release or transfer the cube. Do not reclaim it afterwards.
        if (carryAnchor == null || !attached || followTarget != carryAnchor
            || transform.parent != carryAnchor)
            return;

        interpolationBeforeCarry = rb.interpolation;
        fullKinematicContactsBeforeCarry = rb.useFullKinematicContacts;
        rigidAttachment = true;
        hasOverrideAttractPoint = false;
        joint.enabled = false;
        rb.linearVelocity = Vector2.zero;
        rb.angularVelocity = 0f;
        // Conveyor grab listeners restore dynamic physics, so apply carrier settings
        // after those notifications. Only the selected hand now drives cargo motion.
        rb.bodyType = RigidbodyType2D.Kinematic;
        rb.interpolation = RigidbodyInterpolation2D.None;
        transform.localPosition = Vector3.zero;
        rb.position = transform.position;
    }

    /// <summary>
    /// A held cube is an actor: it takes the depth (world Z) of the hand holding it, so it is drawn in front of
    /// the machines like its holder, wherever it was picked up (a conveyor cube spawns close to the wall).
    /// See Docs/Rendering_Depth_Convention.md.
    /// </summary>
    private void TakeHolderDepth(Transform holder) {
        Vector3 position = transform.position;
        position.z = holder.position.z;
        transform.position = position;
    }

    /// <summary>
    /// The player's hand holds the cube like a carrier does: exactly at the hand point, with no spring.
    /// The hand parent and a dynamic body pulled by the joint were two motion drivers, which kept the
    /// cube away from the hand (A_Corriger #29). Kinematic contacts stay on so the held cube still
    /// triggers the machines it is brought to (laboratory slots, collector...).
    /// </summary>
    public void AttachToHand(Transform hand) {
        AttachToCarrier(hand);
        if (rigidAttachment && transform.parent == hand)
            rb.useFullKinematicContacts = true;
    }

    private void RestoreDynamicAttachment() {
        if (!rigidAttachment)
            return;
        rigidAttachment = false;
        rb.bodyType = RigidbodyType2D.Dynamic;
        rb.interpolation = interpolationBeforeCarry;
        rb.useFullKinematicContacts = fullKinematicContactsBeforeCarry;
    }

    public void OnAttract(Vector2 attractPoint)
    {
        if (joint == null)
            return;

        if (attached && joint.enabled)
        {
            overrideAttractPoint = attractPoint;
            hasOverrideAttractPoint = true;
            joint.target = attractPoint;
        }
    }

    /// <summary>
    /// Called when a grab controller hands the cube over (for example to a laboratory machine)
    /// without a throw: the cube stops following the hand and keeps its current position.
    /// </summary>
    public void OnDetachedFromGrabController()
    {
        RestoreDynamicAttachment();
        attached = false;
        if (joint != null)
            joint.enabled = false;

        followTarget = null;
        hasOverrideAttractPoint = false;
        DetachFromParent(false);
        ApplySortingOrder(idleSortingOrder);
    }

    public void OnRelease(Vector2 throwForce)
    {
        Release(false);
    }

    /// <summary>
    /// Releases the cube from a carrier whose hierarchy is being deactivated or destroyed.
    /// Unity rejects reparenting during that step, so the detach waits for the next physics tick.
    /// </summary>
    public void ReleaseFromDeactivatingCarrier()
    {
        Release(true);
    }

    private void Release(bool carrierDeactivating)
    {
        RestoreDynamicAttachment();
        attached = false;
        if (joint != null)
            joint.enabled = false;

        followTarget = null;
        hasOverrideAttractPoint = false;
        DetachFromParent(carrierDeactivating);

        OnReleased?.Invoke(this);
        ApplySortingOrder(idleSortingOrder);
    }

    private void DetachFromParent(bool carrierDeactivating)
    {
        Transform parent = transform.parent;
        if (parent == null)
            return;

        // Inside OnEnable/OnDisable of this hierarchy, SetParent logs an error and is ignored.
        if (carrierDeactivating || !gameObject.activeInHierarchy || !parent.gameObject.activeInHierarchy)
        {
            pendingDetachParent = parent;
            return;
        }

        pendingDetachParent = null;
        transform.SetParent(null, true);
    }

    private void FlushPendingDetach()
    {
        if (pendingDetachParent == null)
            return;

        Transform parent = pendingDetachParent;
        pendingDetachParent = null;
        // Skip if something else (a grab, a garage slot) reparented the cube meanwhile.
        if (!attached && transform.parent == parent)
            transform.SetParent(null, true);
    }

    private void CacheSpriteRenderers()
    {
        if (spriteRenderers != null)
            return;

        spriteRenderers = GetComponentsInChildren<SpriteRenderer>(true);
    }

    private void ApplySortingOrder(int order)
    {
        if (spriteRenderers == null || spriteRenderers.Length == 0)
            return;

        for (int i = 0; i < spriteRenderers.Length; i++)
        {
            SpriteRenderer renderer = spriteRenderers[i];
            if (renderer != null)
                renderer.sortingOrder = order;
        }
    }
}

