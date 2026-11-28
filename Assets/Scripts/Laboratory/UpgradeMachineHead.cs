using UnityEngine;

/// <summary>
/// Grabbable head of the colored-cube machine. The player grabs it, brings its mouth onto their own
/// head and it plugs itself (the hand is freed). Plugged, it follows the player's head; past the link's
/// maximum distance, or at the end of the procedure, it unplugs and goes back to its rest position.
/// The Head art moves with it and the Tube art stretches between the machine and the head.
/// The room warp (<see cref="WarpMeshXYSkew"/>) is followed through <see cref="WarpSurfaceFollower"/>
/// markers on the machine body; the Head and Tube art stop warping by themselves, since moving them
/// would change their own warp.
/// Put it on a world-aligned object (centered on the head art) with a trigger Collider2D on a grabbable layer.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public sealed class UpgradeMachineHead : MonoBehaviour, IGrabbable, IGrabControllerDetachReceiver {
    [SerializeField] private UpgradeMachineHeadLink link;

    [Header("Art")]
    [Tooltip("Head art (the Head mesh). Moves with this object.")]
    [SerializeField] private Transform headVisual;
    [Tooltip("Tube art (the Tube mesh). Stretched between Tube Anchor and Tube End.")]
    [SerializeField] private Transform tubeVisual;
    [Tooltip("Where the tube leaves the machine (follows the machine warp).")]
    [SerializeField] private Transform tubeAnchor;
    [Tooltip("Where the tube enters the head, as a child of this object.")]
    [SerializeField] private Transform tubeEnd;
    [Tooltip("Point of the head that plugs on the player's head (the cyan mouth), as a child of this object.")]
    [SerializeField] private Transform mouth;
    [Tooltip("Where the head hangs when unplugged (follows the machine warp). Empty: its start position.")]
    [SerializeField] private Transform restPoint;

    [Header("Plug")]
    [Tooltip("Where the mouth sits, relative to the player's head transform.")]
    [SerializeField] private Vector2 playerHeadOffset = new Vector2(0f, 0.45f);
    [Tooltip("The held head plugs when its mouth is this close to that point.")]
    [SerializeField, Min(0.01f)] private float plugRadius = 0.8f;
    [Tooltip("The held head's mouth stays this much inside the link max distance, so plugging never breaks at once.")]
    [SerializeField, Min(0f)] private float reachMargin = 0.4f;
    [Tooltip("Speed (units/second) at which the released head goes back to its rest position.")]
    [SerializeField, Min(0f)] private float returnSpeed = 8f;

    [Header("Depth")]
    [Tooltip("Held, the head art sits this much in front of the player's depth so the player's sprites never cover it.")]
    [SerializeField, Min(0f)] private float inFrontOfPlayerOffset = 0.1f;
    [Tooltip("Plugged (and the tube while the head is out), the art sits this much behind the player's depth: behind the player, in front of the machine.")]
    [SerializeField, Min(0f)] private float behindPlayerOffset = 0.1f;

    [Header("Charging Glow")]
    [Tooltip("Glow between the plugged head and the player's head while the cubes are applied: one fade in/out per cube. "
        + "Empty: Resources/Menu/Screen/CollectingCubePlayerHead.")]
    [SerializeField] private Sprite chargeGlowSprite;
    [Tooltip("Multiplies the glow size painted on the machine art (1 = as painted).")]
    [SerializeField, Min(0f)] private float chargeGlowScale = 2f;
    [Tooltip("Above the player's sprites (0 to 100), so the glow is drawn in front of the player and the head.")]
    [SerializeField] private int chargeGlowSortingOrder = 110;

    private const string ChargeGlowResourcePath = "Menu/Screen/CollectingCubePlayerHead";
    private const float TubeBehindHeadOffset = 0.02f;
    private Transform chargeGlowRoot;
    private SpriteRenderer chargeGlow;
    private float chargePulseElapsed;
    private float chargePulseDuration;
    private bool chargePulsePlugged;
    private Vector3 lastGlowPosition;
    private bool hasGlowPlacement;
    private Vector2 glowOffset;
    private Vector2 glowWorldSize;
    private float tubePivotRestZ;

    private bool initialized;
    private Vector3 restPositionStatic;
    private Vector3 restHeadVisualPosition;
    private Transform tubePivot;
    private Vector2 tubeRestVector;
    private bool returning;

    private bool isHeld;
    private Vector2 handPoint;
    private bool hasHandPoint;
    private CowboyGrabController holder;

    public bool IsHeld => isHeld;
    public bool IsPlugged => link != null && link.IsConnected;
    public UpgradeMachineHeadLink Link => link;
    public Transform Mouth => mouth;

    /// <summary>Current rest position (follows the machine warp).</summary>
    public Vector3 RestPosition => restPoint != null ? restPoint.position : restPositionStatic;

    /// <summary>Assigns the parts. Used by the layout builder and tests.</summary>
    public void Configure(
        UpgradeMachineHeadLink headLink,
        Transform head,
        Transform tube,
        Transform anchor,
        Transform end,
        Transform mouthPoint,
        Transform rest = null) {
        link = headLink;
        headVisual = head;
        tubeVisual = tube;
        tubeAnchor = anchor;
        tubeEnd = end;
        mouth = mouthPoint;
        restPoint = rest;
        initialized = false;
    }

    private void Awake() {
        GetComponent<Collider2D>().isTrigger = true;
    }

    private void Start() {
        Initialize();
    }

    /// <summary>
    /// Captures the rest pose (undeformed) and prepares the tube stretch. Runs once, when every part is assigned.
    /// </summary>
    public void Initialize() {
        if (initialized || link == null) {
            return;
        }

        initialized = true;
        restPositionStatic = RestPointStatic();
        transform.position = restPositionStatic;
        restHeadVisualPosition = headVisual != null ? headVisual.position : Vector3.zero;

        if (Application.isPlaying) {
            DisableOwnWarp(headVisual);
            DisableOwnWarp(tubeVisual);
        }

        if (tubeVisual != null && tubeAnchor != null && tubeEnd != null) {
            Vector3 anchorStatic = AnchorStatic();
            tubeRestVector = tubeEnd.position - anchorStatic;
            if (tubeRestVector.sqrMagnitude < 1e-6f) {
                tubeRestVector = Vector2.right;
            }

            // World-aligned pivot at the anchor: its local X follows the anchor -> head direction,
            // so scaling X stretches the tube art along its length only.
            float restAngle = Mathf.Atan2(tubeRestVector.y, tubeRestVector.x) * Mathf.Rad2Deg;
            tubePivot = new GameObject("TubeStretchPivot").transform;
            tubePivot.SetParent(tubeVisual.parent, false);
            tubePivot.SetPositionAndRotation(anchorStatic, Quaternion.Euler(0f, 0f, restAngle));
            tubePivot.localScale = Vector3.one;
            tubePivotRestZ = tubePivot.position.z;
            tubeVisual.SetParent(tubePivot, true);
        }
    }

    private void LateUpdate() {
        Step(Time.deltaTime);
    }

    /// <summary>Moves the head for one frame: plugged, held or resting. Public for tests.</summary>
    public void Step(float deltaTime) {
        Initialize();
        if (!initialized) {
            return;
        }

        if (IsPlugged && link.ConnectedHead != null) {
            returning = true;
            transform.position = GrabPointForMouthAt(link.PlugPoint);
        }
        else if (isHeld && hasHandPoint) {
            returning = true;
            transform.position = ClampToReach(new Vector3(handPoint.x, handPoint.y, restPositionStatic.z));
            ApplyArt();
            TryPlug();
            UpdateChargeGlow(deltaTime);
            return;
        }
        else {
            Vector3 rest = RestPosition;
            rest.z = restPositionStatic.z;
            if (returning) {
                transform.position = Vector3.MoveTowards(transform.position, rest, returnSpeed * deltaTime);
                returning = (transform.position - rest).sqrMagnitude > 1e-6f;
            }
            else {
                transform.position = rest; // Hanging: stick to the (warped) machine.
            }
        }

        ApplyArt();
        UpdateChargeGlow(deltaTime);
    }

    // ---- Charging glow ----

    /// <summary>Current opacity of the charging glow (0 when hidden).</summary>
    public float ChargeGlowAlpha => chargeGlow != null && chargeGlow.enabled ? chargeGlow.color.a : 0f;

    /// <summary>
    /// Places the glow where it is painted on the machine art: its center relative to the mouth and its
    /// world size. Without it, the glow is centered on the mouth at its sprite size. Set by the machine.
    /// </summary>
    public void ConfigureChargeGlowPlacement(Vector2 offsetFromMouth, Vector2 worldSize) {
        glowOffset = offsetFromMouth;
        glowWorldSize = worldSize;
        hasGlowPlacement = worldSize.x > 0f && worldSize.y > 0f;
        if (chargeGlowRoot != null) {
            ApplyChargeGlowScale();
        }
    }

    /// <summary>
    /// Starts one glow pulse (opacity 0 -> 1 -> 0 over the duration). Called for each cube applied.
    /// A pulse started while plugged plays to its end, even when the head unplugs at the end of the procedure.
    /// </summary>
    public void PlayChargePulse(float duration) {
        chargePulseDuration = Mathf.Max(0.05f, duration);
        chargePulseElapsed = 0f;
        chargePulsePlugged = IsPlugged && link.ConnectedHead != null;
    }

    private void UpdateChargeGlow(float deltaTime) {
        bool pulsing = chargePulseDuration > 0f && chargePulseElapsed < chargePulseDuration && chargePulsePlugged;
        if (!pulsing) {
            chargePulseDuration = 0f;
            if (chargeGlow != null) {
                chargeGlow.enabled = false;
            }
            return;
        }

        EnsureChargeGlow();
        if (chargeGlow == null) {
            return;
        }

        chargePulseElapsed += deltaTime;
        float k = Mathf.Clamp01(chargePulseElapsed / chargePulseDuration);

        // Where the head meets the player's head, in front of the player (depth and sorting order).
        // Once unplugged (last cube), the glow stays where the contact was and fades out there.
        if (IsPlugged && link.ConnectedHead != null) {
            Vector3 contact = mouth != null ? mouth.position : transform.position;
            float playerZ = link.ConnectedHead.position.z;
            Vector2 offset = hasGlowPlacement ? glowOffset : Vector2.zero;
            lastGlowPosition = new Vector3(contact.x + offset.x, contact.y + offset.y, playerZ - inFrontOfPlayerOffset);
        }

        chargeGlowRoot.position = lastGlowPosition;

        chargeGlow.enabled = true;
        Color color = chargeGlow.color;
        color.a = Mathf.Sin(k * Mathf.PI);
        chargeGlow.color = color;
    }

    private void EnsureChargeGlow() {
        if (chargeGlow != null) {
            return;
        }

        if (ChargeGlowSprite == null) {
            return;
        }

        // Not under the head: the glow must stay at the contact point when the head goes back to the machine.
        chargeGlowRoot = new GameObject("ChargeGlow").transform;
        chargeGlowRoot.SetParent(transform.parent, false);
        chargeGlowRoot.rotation = Quaternion.identity;
        ApplyChargeGlowScale();
        chargeGlow = ColorCubeSlot.CreateCenteredSprite(chargeGlowRoot, chargeGlowSprite, chargeGlowSortingOrder);
    }

    /// <summary>Charge glow sprite (the inspector one, else Resources/Menu/Screen/CollectingCubePlayerHead).</summary>
    public Sprite ChargeGlowSprite {
        get {
            if (chargeGlowSprite == null) {
                Sprite[] loaded = Resources.LoadAll<Sprite>(ChargeGlowResourcePath);
                chargeGlowSprite = loaded != null && loaded.Length > 0 ? loaded[0] : null;
            }

            return chargeGlowSprite;
        }
    }

    private void ApplyChargeGlowScale() {
        Vector2 spriteSize = chargeGlowSprite != null ? (Vector2)chargeGlowSprite.bounds.size : Vector2.zero;
        Vector2 worldScale = hasGlowPlacement && spriteSize.x > 0f && spriteSize.y > 0f
            ? new Vector2(glowWorldSize.x / spriteSize.x, glowWorldSize.y / spriteSize.y) * chargeGlowScale
            : Vector2.one * chargeGlowScale;
        chargeGlowRoot.localScale = Vector3.one;
        Vector3 lossy = chargeGlowRoot.lossyScale;
        chargeGlowRoot.localScale = new Vector3(
            worldScale.x / Mathf.Max(0.0001f, Mathf.Abs(lossy.x)),
            worldScale.y / Mathf.Max(0.0001f, Mathf.Abs(lossy.y)),
            1f);
    }

    private void OnDestroy() {
        if (chargeGlowRoot == null) {
            return;
        }

        if (Application.isPlaying) {
            Destroy(chargeGlowRoot.gameObject);
        }
        else {
            DestroyImmediate(chargeGlowRoot.gameObject);
        }
    }

    // ---- IGrabbable ----

    public bool CanBeGrabbed(Inventory inventory) {
        return isActiveAndEnabled;
    }

    public void OnGrab(Transform grabParent) {
        isHeld = true;
        hasHandPoint = false;
        holder = grabParent != null ? grabParent.GetComponentInParent<CowboyGrabController>() : null;
        if (IsPlugged) {
            link.Disconnect(); // Pulling the head off the player's head.
        }
    }

    public void OnAttract(Vector2 attractPoint) {
        if (!isHeld) {
            return;
        }

        handPoint = attractPoint;
        hasHandPoint = true;
    }

    public void OnRelease(Vector2 throwForce) {
        StopHolding();
    }

    public void OnDetachedFromGrabController() {
        StopHolding();
    }

    // ---- Plug ----

    /// <summary>Plugs the held head when its mouth reaches the player's head. Returns true when plugged.</summary>
    public bool TryPlug() {
        if (!isHeld || IsPlugged || link == null || mouth == null) {
            return false;
        }

        if (!link.TryResolvePlayer(out Transform playerHead, out RobotStateController player)) {
            return false;
        }

        Vector2 plugPoint = (Vector2)playerHead.position + playerHeadOffset;
        if (Vector2.Distance(mouth.position, plugPoint) > plugRadius) {
            return false;
        }

        // Plug only where the link can hold it, otherwise it would break on the next frame.
        if (tubeAnchor != null && Vector2.Distance(plugPoint, tubeAnchor.position) > link.MaxDistance - reachMargin * 0.5f) {
            return false;
        }

        if (!link.Connect(playerHead, player, playerHeadOffset)) {
            return false;
        }

        // Free the hand: the head now stays on the player's head by itself.
        CowboyGrabController grabController = holder;
        StopHolding();
        grabController?.TryDetachHeldObject(this);
        return true;
    }

    private Vector3 GrabPointForMouthAt(Vector2 mouthTarget) {
        Vector2 grabPoint = mouthTarget - MouthOffset();
        return new Vector3(grabPoint.x, grabPoint.y, restPositionStatic.z);
    }

    /// <summary>Keeps the mouth inside the link max distance (minus the margin) around the tube anchor.</summary>
    private Vector3 ClampToReach(Vector3 grabPoint) {
        if (link == null || tubeAnchor == null) {
            return grabPoint;
        }

        Vector2 anchor = tubeAnchor.position;
        Vector2 mouthOffset = MouthOffset();
        Vector2 mouthPoint = (Vector2)grabPoint + mouthOffset;
        float reach = Mathf.Max(0.1f, link.MaxDistance - reachMargin);
        Vector2 fromAnchor = mouthPoint - anchor;
        if (fromAnchor.magnitude <= reach) {
            return grabPoint;
        }

        Vector2 clampedMouth = anchor + fromAnchor.normalized * reach;
        Vector2 clampedGrab = clampedMouth - mouthOffset;
        return new Vector3(clampedGrab.x, clampedGrab.y, grabPoint.z);
    }

    private Vector2 MouthOffset() {
        return mouth != null ? (Vector2)(mouth.position - transform.position) : Vector2.zero;
    }

    private void StopHolding() {
        isHeld = false;
        hasHandPoint = false;
        holder = null;
    }

    // ---- Art ----

    private void ApplyArt() {
        // The art meshes no longer warp: move them by the head's offset from its undeformed rest pose.
        Vector3 delta = transform.position - restPositionStatic;
        delta.z = 0f;
        // The machine sits far behind the player. Pulled out, the art comes forward to the player:
        // held, the head is in the hand (in front of the player); plugged, the head is worn as a helmet and
        // the tube runs to it, both behind the player but still in front of the machine.
        bool outOfMachine = TryGetPlayerDepth(out float playerZ);
        if (headVisual != null) {
            Vector3 headPosition = restHeadVisualPosition + delta;
            if (outOfMachine) {
                headPosition.z = IsPlugged
                    ? Mathf.Min(restHeadVisualPosition.z, playerZ + behindPlayerOffset)
                    : playerZ - inFrontOfPlayerOffset;
            }

            headVisual.position = headPosition;
        }

        if (tubePivot == null || tubeEnd == null || tubeAnchor == null) {
            return;
        }

        // The art hangs under the pivot as captured at rest (pivot X = rest direction): scaling X stretches it
        // along its length, then the rotation turns that length toward the head. At rest this is the identity.
        Vector3 anchor = tubeAnchor.position;
        Vector2 current = tubeEnd.position - anchor;
        float length = Mathf.Max(0.01f, current.magnitude);
        float angle = Mathf.Atan2(current.y, current.x) * Mathf.Rad2Deg;
        // Slightly behind the plugged head so the helmet covers the tube's end.
        float tubeZ = outOfMachine
            ? Mathf.Min(tubePivotRestZ, playerZ + behindPlayerOffset + TubeBehindHeadOffset)
            : tubePivotRestZ;
        tubePivot.position = new Vector3(anchor.x, anchor.y, tubeZ);
        tubePivot.rotation = Quaternion.Euler(0f, 0f, angle);
        tubePivot.localScale = new Vector3(length / tubeRestVector.magnitude, 1f, 1f);
    }

    private bool TryGetPlayerDepth(out float playerZ) {
        if (IsPlugged && link.ConnectedHead != null) {
            playerZ = link.ConnectedHead.position.z;
            return true;
        }

        if (isHeld && holder != null) {
            playerZ = holder.HoldDepthZ;
            return true;
        }

        playerZ = 0f;
        return false;
    }

    private Vector3 RestPointStatic() {
        if (restPoint == null) {
            return transform.position;
        }

        WarpSurfaceFollower follower = restPoint.GetComponent<WarpSurfaceFollower>();
        return follower != null ? follower.RestPosition : restPoint.position;
    }

    private Vector3 AnchorStatic() {
        WarpSurfaceFollower follower = tubeAnchor.GetComponent<WarpSurfaceFollower>();
        return follower != null ? follower.RestPosition : tubeAnchor.position;
    }

    private static void DisableOwnWarp(Transform art) {
        WarpMeshXYSkew warp = art != null ? art.GetComponent<WarpMeshXYSkew>() : null;
        if (warp != null) {
            warp.enabled = false;
        }
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected() {
        if (mouth != null) {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(mouth.position, plugRadius);
        }

        if (tubeAnchor != null && tubeEnd != null) {
            Gizmos.color = Color.green;
            Gizmos.DrawLine(tubeAnchor.position, tubeEnd.position);
        }
    }
#endif
}
