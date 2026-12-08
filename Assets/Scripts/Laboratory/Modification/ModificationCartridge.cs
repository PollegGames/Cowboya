using System;
using UnityEngine;

/// <summary>
/// Cartridge of the modification machine (SampleModification = Normal, WheelsModification = Wheels, BoxingModification = Boxing). Picked up and carried like a junk;
/// brought to the slot in the middle of the machine, it is plugged in (<see cref="ModificationMachine"/>).
/// Plugged, it can be pulled out again while the machine waits for the player.
/// </summary>
[RequireComponent(typeof(Rigidbody2D), typeof(TargetJoint2D))]
public sealed class ModificationCartridge : MonoBehaviour, IGrabbable, IGrabControllerDetachReceiver, IHandHeld {
    [SerializeField] private ModificationId modification = ModificationId.Normal;

    [Header("Target Joint Settings")]
    [SerializeField, Range(5f, 15f)] private float frequency = 10f;
    [SerializeField, Range(0f, 1f)] private float dampingRatio = 0.9f;
    [SerializeField, Range(500f, 3000f)] private float maxForce = 2000f;

    [Header("Visuals")]
    [SerializeField] private int heldSortingOrder = 20;
    [SerializeField] private int idleSortingOrder = 0;

    [Header("Weight")]
    [SerializeField, Min(0f), Tooltip("Top speed right after the hand lets go: a cartridge is dropped or tossed, never launched.")]
    private float maxReleaseSpeed = 4f;

    private static readonly System.Collections.Generic.List<ModificationCartridge> active =
        new System.Collections.Generic.List<ModificationCartridge>();

    /// <summary>Cartridges currently enabled in the scene (the machine looks for them around its slot).</summary>
    public static System.Collections.Generic.IReadOnlyList<ModificationCartridge> Active => active;

    private Coroutine plugSlide;

    // Grab is "hold to grab": the hand that plugged the cartridge would take it back the very next frame.
    // Once plugged, pulling it out needs a new press of a grab button.
    private IPlayerInput plugInput;
    private uint plugLeftPress;
    private uint plugRightPress;

    private Rigidbody2D body;
    private TargetJoint2D joint;
    private Transform followTarget;
    private Vector2 overrideAttractPoint;
    private bool hasOverrideAttractPoint;
    private bool rigidAttachment;
    private RigidbodyInterpolation2D interpolationBeforeHold;
    private bool fullKinematicContactsBeforeHold;
    private SpriteRenderer[] spriteRenderers;
    private Collider2D[] colliders;
    private bool[] originalTriggerStates;
    private ModificationMachine pluggedInto;

    /// <summary>Raised when a hand takes the cartridge (also when it is pulled out of the machine).</summary>
    public event Action<ModificationCartridge> Grabbed;

    public ModificationId Modification => modification;
    public bool IsHeld { get; private set; }
    public Transform CurrentHolder { get; private set; }
    public bool IsPlugged => pluggedInto != null;
    public ModificationMachine PluggedInto => pluggedInto;

    /// <summary>Sets the modification carried. Used by the prefab baker and tests.</summary>
    public void Configure(ModificationId carried) {
        modification = carried;
    }

    private void Awake() {
        CacheComponents();
        ApplySortingOrder(idleSortingOrder);

        if (joint != null) {
            joint.enabled = false;
            joint.autoConfigureTarget = false;
            joint.target = body.position;
            joint.frequency = frequency;
            joint.dampingRatio = dampingRatio;
            joint.maxForce = maxForce;
        }
    }

    private void OnEnable() {
        if (!active.Contains(this)) {
            active.Add(this);
        }
    }

    private void OnDisable() {
        active.Remove(this);
        StopPlugSlide();
    }

    private void CacheComponents() {
        if (body == null) {
            body = GetComponent<Rigidbody2D>();
        }

        if (joint == null) {
            joint = GetComponent<TargetJoint2D>();
        }

        if (spriteRenderers == null) {
            spriteRenderers = GetComponentsInChildren<SpriteRenderer>(true);
        }

        if (colliders == null) {
            colliders = GetComponentsInChildren<Collider2D>(true);
            originalTriggerStates = new bool[colliders.Length];
            for (int i = 0; i < colliders.Length; i++) {
                originalTriggerStates[i] = colliders[i].isTrigger;
            }
        }
    }

    private void Start() {
        // A cartridge lying in a room is at the actors' depth (in front of the machines), never on the wall.
        if (!IsHeld && !IsPlugged && SceneDepth.TryGetRoomWallZ(transform, out float wallZ)) {
            Vector3 position = transform.position;
            position.z = SceneDepth.InFrontOf(wallZ, SceneDepth.ActorOffsetFromWall);
            transform.position = position;
        }
    }

    private void FixedUpdate() {
        if (joint == null || !joint.enabled || followTarget == null) {
            return;
        }

        if (hasOverrideAttractPoint) {
            joint.target = overrideAttractPoint;
            hasOverrideAttractPoint = false;
            return;
        }

        joint.target = followTarget.position;
    }

    public bool CanBeGrabbed(Inventory inventory) {
        _ = inventory;
        if (pluggedInto == null) {
            return true;
        }

        return pluggedInto.CanReleaseCartridge
            && (plugInput == null || IsNewPress(plugLeftPress, plugRightPress, plugInput.LeftGrabPressSequence, plugInput.RightGrabPressSequence));
    }

    /// <summary>
    /// True when a grab button was pressed again since the cartridge was plugged (press counters moved), so a hand
    /// still holding the button from the plug does not pull it straight back out.
    /// </summary>
    public static bool IsNewPress(uint leftAtPlug, uint rightAtPlug, uint leftNow, uint rightNow) {
        return leftNow != leftAtPlug || rightNow != rightAtPlug;
    }

    /// <summary>Notes the player's grab press counters at the plug (the holder's, else the player in the scene).</summary>
    private void RememberGrabPresses() {
        PlayerMovementController player = CurrentHolder != null ? CurrentHolder.GetComponentInParent<PlayerMovementController>() : null;
        if (player == null) {
            player = FindAnyObjectByType<PlayerMovementController>();
        }

        plugInput = player != null ? player.Input : null;
        if (plugInput != null) {
            plugLeftPress = plugInput.LeftGrabPressSequence;
            plugRightPress = plugInput.RightGrabPressSequence;
        }
    }

    /// <summary>Puts the cartridge at the actors' depth of its room: in front of every machine layer.</summary>
    private void MoveToActorDepth() {
        if (!SceneDepth.TryGetActorZNear(transform.position, out float actorZ)) {
            return;
        }

        Vector3 position = transform.position;
        position.z = actorZ;
        transform.position = position;
    }

    public void OnGrab(Transform grabParent) {
        if (grabParent == null) {
            return;
        }

        CacheComponents();
        if (pluggedInto != null) {
            ModificationMachine machine = pluggedInto;
            Unplug();
            machine.NotifyCartridgePulledOut(this);
        }

        RestoreDynamicAttachment();
        IsHeld = true;
        CurrentHolder = grabParent;
        body.simulated = true;
        body.bodyType = RigidbodyType2D.Dynamic;
        transform.SetParent(grabParent, true);
        followTarget = grabParent;
        if (joint != null) {
            joint.target = followTarget.position;
            joint.enabled = true;
        }

        ApplySortingOrder(heldSortingOrder);
        Grabbed?.Invoke(this);
    }

    /// <summary>Held rigidly at the hand point, like the junk and the cubes.</summary>
    public void AttachToHand(Transform hand) {
        OnGrab(hand);
        if (hand == null || !IsHeld || CurrentHolder != hand || transform.parent != hand) {
            return;
        }

        interpolationBeforeHold = body.interpolation;
        fullKinematicContactsBeforeHold = body.useFullKinematicContacts;
        rigidAttachment = true;
        hasOverrideAttractPoint = false;
        if (joint != null) {
            joint.enabled = false;
        }

        body.linearVelocity = Vector2.zero;
        body.angularVelocity = 0f;
        body.bodyType = RigidbodyType2D.Kinematic;
        body.interpolation = RigidbodyInterpolation2D.None;
        body.useFullKinematicContacts = true;
        transform.localPosition = new Vector3(0f, 0f, transform.localPosition.z);
        body.position = transform.position;
    }

    public void OnAttract(Vector2 attractPoint) {
        if (joint == null || !joint.enabled) {
            return;
        }

        overrideAttractPoint = attractPoint;
        hasOverrideAttractPoint = true;
        joint.target = attractPoint;
    }

    public void OnRelease(Vector2 throwForce) {
        ClearHold();
        if (body == null) {
            return;
        }

        if (pluggedInto == null) {
            MoveToActorDepth();
        }

        if (throwForce != Vector2.zero) {
            body.AddForce(throwForce, ForceMode2D.Impulse);
        }

        body.linearVelocity = LimitReleaseVelocity(body.linearVelocity, maxReleaseSpeed);
    }

    /// <summary>Velocity kept after the hand lets go: same direction, at most <paramref name="maxSpeed"/>.</summary>
    public static Vector2 LimitReleaseVelocity(Vector2 velocity, float maxSpeed) {
        return Vector2.ClampMagnitude(velocity, Mathf.Max(0f, maxSpeed));
    }

    public void OnDetachedFromGrabController() {
        ClearHold();
    }

    /// <summary>
    /// Plugs the cartridge in the machine slot: no physics, colliders as triggers (it can still be grabbed to
    /// pull it out), placed and turned as drawn. Called by the machine; the hand holding it lets it go first.
    /// </summary>
    public void PlugInto(ModificationMachine machine, Vector3 worldPosition, float slideSeconds = 0f) {
        CacheComponents();
        StopPlugSlide();
        RememberGrabPresses();
        if (IsHeld) {
            CowboyGrabController holder = CurrentHolder != null ? CurrentHolder.GetComponentInParent<CowboyGrabController>() : null;
            if (holder == null || !holder.TryDetachHeldObject(this)) {
                ClearHold();
            }
        }

        pluggedInto = machine;
        // Not parented to the machine: its room instance is scaled, the cartridge would grow in the slot.
        transform.SetParent(null, true);
        body.linearVelocity = Vector2.zero;
        body.angularVelocity = 0f;
        body.bodyType = RigidbodyType2D.Kinematic;
        body.simulated = true;
        SetCollidersAsTriggers(true);
        transform.rotation = Quaternion.identity;
        body.rotation = 0f;
        ApplySortingOrder(idleSortingOrder);

        if (slideSeconds > 0f && Application.isPlaying && isActiveAndEnabled) {
            // Straight to the slot depth (behind the overlay), then slides in: the plug reads clearly.
            Vector3 start = transform.position;
            start.z = worldPosition.z;
            transform.position = start;
            body.position = start;
            plugSlide = StartCoroutine(SlideInto(worldPosition, slideSeconds));
            return;
        }

        transform.position = worldPosition;
        body.position = worldPosition;
    }

    private System.Collections.IEnumerator SlideInto(Vector3 target, float seconds) {
        Vector3 start = transform.position;
        for (float t = 0f; t < seconds; t += Time.deltaTime) {
            float k = t / seconds;
            float eased = k * k * (3f - 2f * k);
            Vector3 position = Vector3.Lerp(start, target, eased);
            transform.position = position;
            body.position = position;
            yield return null;
        }

        transform.position = target;
        body.position = target;
        plugSlide = null;
    }

    private void StopPlugSlide() {
        if (plugSlide != null) {
            StopCoroutine(plugSlide);
            plugSlide = null;
        }
    }

    /// <summary>Gives the cartridge its physics back (pulled out of the machine).</summary>
    public void Unplug() {
        if (pluggedInto == null) {
            return;
        }

        StopPlugSlide();
        pluggedInto = null;
        transform.SetParent(null, true);
        body.bodyType = RigidbodyType2D.Dynamic;
        SetCollidersAsTriggers(false);
        plugInput = null;
        // Out of the slot: back in front of the machine (in the slot it sits behind the overlay).
        MoveToActorDepth();
    }

    private void ClearHold() {
        RestoreDynamicAttachment();
        IsHeld = false;
        CurrentHolder = null;
        if (joint != null) {
            joint.enabled = false;
        }

        followTarget = null;
        hasOverrideAttractPoint = false;
        if (pluggedInto == null) {
            transform.SetParent(null, true);
        }

        ApplySortingOrder(idleSortingOrder);
    }

    private void RestoreDynamicAttachment() {
        if (!rigidAttachment) {
            return;
        }

        rigidAttachment = false;
        body.bodyType = RigidbodyType2D.Dynamic;
        body.interpolation = interpolationBeforeHold;
        body.useFullKinematicContacts = fullKinematicContactsBeforeHold;
    }

    private void SetCollidersAsTriggers(bool asTriggers) {
        for (int i = 0; i < colliders.Length; i++) {
            if (colliders[i] != null) {
                colliders[i].isTrigger = asTriggers || originalTriggerStates[i];
            }
        }
    }

    private void ApplySortingOrder(int order) {
        if (spriteRenderers == null) {
            return;
        }

        foreach (SpriteRenderer spriteRenderer in spriteRenderers) {
            if (spriteRenderer != null) {
                spriteRenderer.sortingOrder = order;
            }
        }
    }
}
