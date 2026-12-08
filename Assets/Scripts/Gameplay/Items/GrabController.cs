using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

[DisallowMultipleComponent]
public class CowboyGrabController : MonoBehaviour
{
    private static readonly PickupType[] InventoryPickupTypes =
        (PickupType[])Enum.GetValues(typeof(PickupType));

    private sealed class ArmGrabState
    {
        public IGrabbable HeldObject;
    }

    private struct GrabDetection
    {
        public IGrabbable Grabbable;
        public Collider2D SourceCollider;
    }

    [Header("Grab Settings")]
    [SerializeField] private float grabRadius = 0.4f;
    [SerializeField, Min(0f), Tooltip("Maximum distance for stealing a badge that is attached to a living enemy.")]
    private float livingEnemyBadgeGrabRadius = 0.25f;
    [SerializeField, Min(0f), Tooltip("A machine switch (power lever, power plug) this close to the hand is grabbed before any other object, even a closer cube.")]
    private float switchPriorityRadius = 0.6f;
    [SerializeField] private LayerMask grabbableLayers = ~0;
    [SerializeField] private float throwStrength = 5f;
    [SerializeField] private Transform leftHandGrabAnchor;
    [SerializeField] private Transform rightHandGrabAnchor;
    [SerializeField] private Transform leftHandHoldParent;
    [SerializeField] private Transform rightHandHoldParent;
    [SerializeField] private Inventory inventory;
    [SerializeField] private GrabHandAttractor leftHandAttractor;
    [SerializeField] private GrabHandAttractor rightHandAttractor;
    [SerializeField] private ToggleBox leftHandToggleBox;
    [SerializeField] private ToggleBox rightHandToggleBox;
    [SerializeField] private RobotStateController robotBehaviour;
    [SerializeField] private EnergyBot energyBot;
    [SerializeField] private PlayerBrain playerBrain;

    [Header("Held Depth")]
    [SerializeField, Tooltip("Brings a held object to the hand's depth so the room geometry in front of it stops hiding it.")]
    private bool matchHandDepth = true;
    [SerializeField, Tooltip("Sorting order of the temporary sorting group put on held multi-sprite objects (robots), so they draw as one piece next to the player.")]
    private int heldSortingGroupOrder = 20;

    private sealed class HeldDepthEntry
    {
        public IGrabbable Item;
        public Transform Target;
        public float OriginalZ;
        public float AppliedZ;
        public SortingGroup AddedGroup;
    }

    private const float HeldDepthRestoreTolerance = 0.05f;

    private readonly ArmGrabState leftGrab = new ArmGrabState();
    private readonly ArmGrabState rightGrab = new ArmGrabState();
    private readonly List<HeldDepthEntry> heldDepthEntries = new List<HeldDepthEntry>();
    private bool isPlayerResolved;
    private bool isPlayerController;

    /// <summary>
    /// World depth (z) of the hands. Held objects are brought to this depth.
    /// </summary>
    public float HoldDepthZ
    {
        get
        {
            Transform hand = GetHoldParent(CowboyArmSide.Right) ?? GetGrabAnchor(CowboyArmSide.Right)
                ?? GetHoldParent(CowboyArmSide.Left) ?? GetGrabAnchor(CowboyArmSide.Left);
            return hand != null ? hand.position.z : transform.position.z;
        }
    }

    private void Awake()
    {
        CacheRobotSystems();
        CacheGrabAnchors();
        CacheInventory();
        CacheHandAttractors();
        CacheToggleBoxes();
    }

    private void OnEnable()
    {
        CacheGrabAnchors();
        CacheInventory();
        CacheHandAttractors();
        CacheToggleBoxes();
        CacheRobotSystems();
    }

    private void LateUpdate()
    {
        RestoreReleasedDepths(false);
    }

    private void OnDisable()
    {
        RestoreReleasedDepths(true);
    }

    public bool TryGrab(CowboyArmSide arm)
    {
        if (HasHeldObject(arm))
        {
            return false;
        }

        Transform anchor = GetGrabAnchor(arm);
        if (anchor == null)
        {
            return false;
        }

        Inventory currentInventory = GetInventory();
        GrabDetection detection = DetectGrabbable(anchor.position, currentInventory);
        IGrabbable candidate = detection.Grabbable;
        if (candidate == null)
        {
            return false;
        }

        if (candidate is IGrabContextReceiver contextReceiver)
        {
            contextReceiver.SetGrabContext(detection.SourceCollider, anchor.position);
        }

        if (!candidate.CanBeGrabbed(currentInventory))
        {
            return false;
        }

        PickupType? slot = ResolvePickupSlot(candidate);
        if (slot.HasValue && currentInventory != null && currentInventory.HasItem(slot.Value))
        {
            return false;
        }

        Transform parent = GetHoldParent(arm) ?? anchor;
        GrabWithHand(candidate, parent);

        if (currentInventory != null && slot.HasValue)
        {
            currentInventory.SetItem(slot.Value, candidate);
        }

        if (IsInventoryOnlyPickup(candidate))
        {
            return true;
        }

        GetGrabState(arm).HeldObject = candidate;
        SetHandAttractorState(arm, true);
        MaintainHold(arm);
        ApplyHeldDepth(candidate, parent.position.z);

        return true;
    }

    /// <summary>
    /// Hands the object to <paramref name="hand"/>: loose objects (cubes, junk) are held rigidly at the
    /// hand point, everything else (robots, levers, plug...) keeps its own grab behaviour.
    /// </summary>
    private static void GrabWithHand(IGrabbable item, Transform hand)
    {
        if (item is IHandHeld handHeld)
        {
            handHeld.AttachToHand(hand);
            return;
        }

        item.OnGrab(hand);
    }

    /// <summary>
    /// Rooms are opaque meshes that write depth, sprites are only depth-tested: an object kept at
    /// its world depth stays hidden by geometry the player (closer to the camera) is drawn over.
    /// Moves the held object to the hand's depth until it is no longer held.
    /// </summary>
    private void ApplyHeldDepth(IGrabbable item, float handZ)
    {
        if (!matchHandDepth || !(item is Component component) || component == null)
        {
            return;
        }

        // A control fixed on a machine (power lever) stays in its machine: brought to the hand's depth,
        // its knob would be drawn over the hand holding it.
        if (item is IHandLock)
        {
            return;
        }

        for (int i = 0; i < heldDepthEntries.Count; i++)
        {
            if (ReferenceEquals(heldDepthEntries[i].Item, item))
            {
                return;
            }
        }

        Transform target = component.transform;
        // Objects that move their art themselves (the machine head) carry no renderer here.
        Renderer[] renderers = target.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
        {
            return;
        }

        Vector3 position = target.position;
        var entry = new HeldDepthEntry
        {
            Item = item,
            Target = target,
            OriginalZ = position.z,
            AppliedZ = handZ,
        };

        // The player's sprites are in their own band (SceneSorting): what the player holds goes in front of
        // its hands, even a single sprite (a cube), which otherwise keeps its own world order.
        bool heldByPlayer = GetComponentInParent<PlayerMovementController>() != null;
        if ((renderers.Length > 1 || heldByPlayer) && target.GetComponentInParent<SortingGroup>() == null
            && target.GetComponentInChildren<SortingGroup>() == null)
        {
            entry.AddedGroup = target.gameObject.AddComponent<SortingGroup>();
            entry.AddedGroup.sortingLayerID = renderers[0].sortingLayerID;
            entry.AddedGroup.sortingOrder = heldByPlayer
                ? Mathf.Max(heldSortingGroupOrder, SceneSorting.HeldByPlayerOrder)
                : heldSortingGroupOrder;
        }

        target.position = new Vector3(position.x, position.y, handZ);
        heldDepthEntries.Add(entry);
    }

    private void RestoreReleasedDepths(bool restoreAll)
    {
        for (int i = heldDepthEntries.Count - 1; i >= 0; i--)
        {
            HeldDepthEntry entry = heldDepthEntries[i];
            if (!restoreAll && entry.Target != null && IsHeldByAnyArm(entry.Item))
            {
                continue;
            }

            heldDepthEntries.RemoveAt(i);
            if (entry.AddedGroup != null)
            {
                Destroy(entry.AddedGroup);
            }

            if (entry.Target == null)
            {
                continue;
            }

            // Something else (a machine slot) placed the object meanwhile: keep its depth.
            Vector3 position = entry.Target.position;
            if (Mathf.Abs(position.z - entry.AppliedZ) <= HeldDepthRestoreTolerance)
            {
                entry.Target.position = new Vector3(position.x, position.y, entry.OriginalZ);
            }
        }
    }

    private bool IsHeldByAnyArm(IGrabbable item)
    {
        return (HasHeldObject(CowboyArmSide.Left) && ReferenceEquals(leftGrab.HeldObject, item))
            || (HasHeldObject(CowboyArmSide.Right) && ReferenceEquals(rightGrab.HeldObject, item));
    }

    public void MaintainHold(CowboyArmSide arm)
    {
        if (!HasHeldObject(arm))
        {
            return;
        }

        IGrabbable heldObject = GetGrabState(arm).HeldObject;
        if (heldObject == null)
        {
            return;
        }

        CowboyArmSide otherArm = GetOppositeArm(arm);
        if (HasHeldObject(otherArm) && GetGrabState(otherArm).HeldObject == heldObject)
        {
            Vector2 midpoint;
            if (TryGetTwoHandMidpoint(out midpoint))
            {
                heldObject.OnAttract(midpoint);
            }
            return;
        }

        Transform anchor = GetGrabAnchor(arm);
        if (anchor == null)
        {
            return;
        }

        heldObject.OnAttract(anchor.position);
    }

    public void Release(CowboyArmSide arm)
    {
        ReleaseInternal(arm, throwStrength);
    }

    public void Release(CowboyArmSide arm, float overrideStrength)
    {
        ReleaseInternal(arm, overrideStrength);
    }

    public void ReleaseAllImmediate()
    {
        IGrabbable leftObject = HasHeldObject(CowboyArmSide.Left) ? leftGrab.HeldObject : null;
        IGrabbable rightObject = HasHeldObject(CowboyArmSide.Right) ? rightGrab.HeldObject : null;

        if (leftObject != null)
        {
            leftGrab.HeldObject = null;
            leftObject.OnRelease(Vector2.zero);
        }

        if (rightObject != null && rightObject != leftObject)
        {
            rightObject.OnRelease(Vector2.zero);
        }

        rightGrab.HeldObject = null;
        SetHandAttractorState(CowboyArmSide.Left, false);
        SetHandAttractorState(CowboyArmSide.Right, false);
    }

    /// <summary>
    /// Atomically relinquishes this controller's ownership of one precise item without
    /// invoking the item's normal release behaviour.
    /// </summary>
    public bool TryDetachHeldObject(IGrabbable item)
    {
        if (item == null)
        {
            return false;
        }

        if (item is UnityEngine.Object unityItem && unityItem == null)
        {
            return false;
        }

        IGrabControllerDetachReceiver detachReceiver =
            item as IGrabControllerDetachReceiver;
        if (detachReceiver == null)
        {
            return false;
        }

        bool detachLeft = ReferenceEquals(leftGrab.HeldObject, item);
        bool detachRight = ReferenceEquals(rightGrab.HeldObject, item);
        Inventory currentInventory = GetInventory();
        bool detachInventory = InventoryContainsReference(currentInventory, item);
        if (!detachLeft && !detachRight && !detachInventory)
        {
            return false;
        }

        if (detachLeft)
        {
            leftGrab.HeldObject = null;
        }

        if (detachRight)
        {
            rightGrab.HeldObject = null;
        }

        RemoveInventoryReferences(currentInventory, item);

        if (detachLeft)
        {
            SetHandAttractorState(CowboyArmSide.Left, false);
        }

        if (detachRight)
        {
            SetHandAttractorState(CowboyArmSide.Right, false);
        }

        detachReceiver.OnDetachedFromGrabController();

        return true;
    }

    public bool HasHeldObject()
    {
        return HasHeldObject(CowboyArmSide.Left) || HasHeldObject(CowboyArmSide.Right);
    }

    public bool HasHeldObject(CowboyArmSide arm)
    {
        ArmGrabState state = GetGrabState(arm);
        if (state.HeldObject == null)
        {
            return false;
        }

        UnityEngine.Object unityObject = state.HeldObject as UnityEngine.Object;
        if (unityObject == null)
        {
            state.HeldObject = null;
            return false;
        }

        return true;
    }

    public IGrabbable GetHeldObject(CowboyArmSide arm)
    {
        return HasHeldObject(arm) ? GetGrabState(arm).HeldObject : null;
    }

    /// <summary>
    /// The hand-locked control (power lever) held by any arm, or null. While one is held, the hand stays on
    /// it and the holder cannot walk away from it.
    /// </summary>
    public IHandLock GetHandLock()
    {
        return GetHeldObject(CowboyArmSide.Left) as IHandLock ?? GetHeldObject(CowboyArmSide.Right) as IHandLock;
    }

    public CowboyArmSide? GetHoldingArm()
    {
        if (HasHeldObject(CowboyArmSide.Left))
        {
            return CowboyArmSide.Left;
        }

        return HasHeldObject(CowboyArmSide.Right) ? CowboyArmSide.Right : (CowboyArmSide?)null;
    }

    private void ReleaseInternal(CowboyArmSide arm, float strength)
    {
        if (!HasHeldObject(arm))
        {
            return;
        }

        ArmGrabState state = GetGrabState(arm);
        IGrabbable releasedObject = state.HeldObject;
        state.HeldObject = null;
        SetHandAttractorState(arm, false);

        CowboyArmSide otherArm = GetOppositeArm(arm);
        if (HasHeldObject(otherArm) && GetGrabState(otherArm).HeldObject == releasedObject)
        {
            Transform remainingParent = GetHoldParent(otherArm) ?? GetGrabAnchor(otherArm);
            if (remainingParent != null)
            {
                GrabWithHand(releasedObject, remainingParent);
                releasedObject.OnAttract(remainingParent.position);
            }
            return;
        }

        Transform reference = GetHoldParent(arm) ?? GetGrabAnchor(arm);
        Vector2 throwForce = reference != null ? (Vector2)reference.right * strength : Vector2.zero;

        RemoveInventoryEntry(releasedObject);
        releasedObject.OnRelease(throwForce);
    }

    private bool TryGetTwoHandMidpoint(out Vector2 midpoint)
    {
        Transform leftAnchor = GetGrabAnchor(CowboyArmSide.Left);
        Transform rightAnchor = GetGrabAnchor(CowboyArmSide.Right);
        if (leftAnchor == null || rightAnchor == null)
        {
            midpoint = Vector2.zero;
            return false;
        }

        midpoint = ((Vector2)leftAnchor.position + (Vector2)rightAnchor.position) * 0.5f;
        return true;
    }

    private GrabDetection DetectGrabbable(Vector3 origin, Inventory currentInventory)
    {
        int mask = grabbableLayers.value;
        if (mask == 0)
        {
            mask = ~0;
        }

        Collider2D[] colliders = Physics2D.OverlapCircleAll(origin, grabRadius, mask);
        IGrabbable closestBadge = null;
        Collider2D closestBadgeCollider = null;
        float closestBadgeDistance = float.MaxValue;
        IGrabbable closestSwitch = null;
        Collider2D closestSwitchCollider = null;
        float closestSwitchDistance = float.MaxValue;
        IGrabbable closestOther = null;
        Collider2D closestOtherCollider = null;
        float closestOtherDistance = float.MaxValue;
        IGrabbable closestHeld = null;
        Collider2D closestHeldCollider = null;
        float closestHeldDistance = float.MaxValue;

        foreach (Collider2D collider in colliders)
        {
            if (collider == null)
            {
                continue;
            }

            IGrabbable grabbable = collider.GetComponent<IGrabbable>();
            if (grabbable == null)
            {
                grabbable = collider.GetComponentInParent<IGrabbable>();
            }

            if (grabbable == null)
            {
                continue;
            }

            MonoBehaviour behaviour = grabbable as MonoBehaviour;
            if (behaviour == null)
            {
                continue;
            }

            Vector2 closestPoint = collider.ClosestPoint(origin);
            float distance = Vector2.Distance(origin, closestPoint);
            if (grabbable is SecurityBadgePickup badge)
            {
                if (!badge.CanBeGrabbed(currentInventory))
                    continue;
                if (badge.RequiresCloseRangeWhileAttachedToEnemy()
                    && distance > livingEnemyBadgeGrabRadius)
                {
                    continue;
                }
                if (distance < closestBadgeDistance)
                {
                    closestBadgeDistance = distance;
                    closestBadge = grabbable;
                    closestBadgeCollider = collider;
                }
                continue;
            }

            if (!grabbable.CanBeGrabbed(currentInventory))
                continue;

            // An object already in a hand sits right where both arms aim: the free hand would grab it
            // again instead of the object the player reaches for. It only joins it (two-hand hold)
            // when nothing else is in reach.
            if (IsHeldByAnyArm(grabbable))
            {
                if (distance < closestHeldDistance)
                {
                    closestHeldDistance = distance;
                    closestHeld = grabbable;
                    closestHeldCollider = collider;
                }
                continue;
            }

            // The player cannot take some objects inside a NoGrabZone (cubes on the Worker machine).
            if (IsPlayerController() && NoGrabZone.IsGrabBlocked(grabbable))
                continue;

            if (grabbable is IPriorityGrabTarget && distance <= switchPriorityRadius)
            {
                if (distance < closestSwitchDistance)
                {
                    closestSwitchDistance = distance;
                    closestSwitch = grabbable;
                    closestSwitchCollider = collider;
                }
                continue;
            }

            if (distance < closestOtherDistance)
            {
                closestOtherDistance = distance;
                closestOther = grabbable;
                closestOtherCollider = collider;
            }
        }

        // Priority: badge, then a machine switch close to the hand, then the closest other object, then
        // the object the other hand already holds.
        if (closestBadge != null)
        {
            return new GrabDetection { Grabbable = closestBadge, SourceCollider = closestBadgeCollider };
        }

        if (closestSwitch != null)
        {
            return new GrabDetection { Grabbable = closestSwitch, SourceCollider = closestSwitchCollider };
        }

        if (closestOther != null)
        {
            return new GrabDetection { Grabbable = closestOther, SourceCollider = closestOtherCollider };
        }

        return new GrabDetection { Grabbable = closestHeld, SourceCollider = closestHeldCollider };
    }

    /// <summary>NoGrabZones only apply to the player's hands, not to the boss using the same controller.</summary>
    private bool IsPlayerController()
    {
        if (!isPlayerResolved)
        {
            isPlayerController = GetComponentInParent<PlayerMovementController>() != null;
            isPlayerResolved = true;
        }

        return isPlayerController;
    }

    private static PickupType? ResolvePickupSlot(IGrabbable grabbable)
    {
        if (grabbable is SecurityBadgePickup)
        {
            return PickupType.SecurityBadge;
        }

        if (grabbable is BatteryPickup battery)
        {
            // A bonus battery (battery machine) is used up when grabbed: it never takes the battery slot.
            return battery.LevelMaxEnergyBonus > 0f ? (PickupType?)null : PickupType.Battery;
        }

        return null;
    }

    private static bool IsInventoryOnlyPickup(IGrabbable grabbable)
    {
        return grabbable is SecurityBadgePickup || grabbable is BatteryPickup;
    }

    private Transform GetGrabAnchor(CowboyArmSide arm)
    {
        return arm == CowboyArmSide.Right
            ? (rightHandGrabAnchor != null ? rightHandGrabAnchor : rightHandHoldParent)
            : (leftHandGrabAnchor != null ? leftHandGrabAnchor : leftHandHoldParent);
    }

    private Transform GetHoldParent(CowboyArmSide arm)
    {
        return arm == CowboyArmSide.Right
            ? (rightHandHoldParent != null ? rightHandHoldParent : rightHandGrabAnchor)
            : (leftHandHoldParent != null ? leftHandHoldParent : leftHandGrabAnchor);
    }

    private void CacheGrabAnchors()
    {
        if (leftHandGrabAnchor == null)
        {
            leftHandGrabAnchor = leftHandHoldParent;
        }

        if (rightHandGrabAnchor == null)
        {
            rightHandGrabAnchor = rightHandHoldParent;
        }

        if (leftHandHoldParent == null)
        {
            leftHandHoldParent = leftHandGrabAnchor;
        }

        if (rightHandHoldParent == null)
        {
            rightHandHoldParent = rightHandGrabAnchor;
        }
    }

    public void SetHandAttractorState(CowboyArmSide arm, bool active)
    {
        GrabHandAttractor attractor = GetHandAttractor(arm);
        if (attractor == null)
        {
            SetToggleBoxState(arm, false);
            return;
        }

        if (active)
        {
            attractor.Activate();
        }
        else
        {
            attractor.Deactivate();
        }

        if (HasHeldObject(arm))
        {
            SetToggleBoxState(arm, false);
            return;
        }

        SetToggleBoxState(arm, active);
    }

    public void SetAllHandAttractorsInactive()
    {
        leftHandAttractor?.Deactivate();
        rightHandAttractor?.Deactivate();
        SetAllToggleBoxesInactive();
    }

    private GrabHandAttractor GetHandAttractor(CowboyArmSide arm)
    {
        CacheHandAttractors();
        return arm == CowboyArmSide.Right ? rightHandAttractor : leftHandAttractor;
    }

    private void CacheHandAttractors()
    {
        if (leftHandAttractor == null)
        {
            leftHandAttractor = ResolveHandAttractor(leftHandGrabAnchor) ?? ResolveHandAttractor(leftHandHoldParent);
        }

        if (rightHandAttractor == null)
        {
            rightHandAttractor = ResolveHandAttractor(rightHandGrabAnchor) ?? ResolveHandAttractor(rightHandHoldParent);
        }
    }

    private static GrabHandAttractor ResolveHandAttractor(Transform reference)
    {
        if (reference == null)
        {
            return null;
        }

        GrabHandAttractor attractor = reference.GetComponent<GrabHandAttractor>();
        if (attractor != null)
        {
            return attractor;
        }

        return reference.GetComponentInChildren<GrabHandAttractor>(true);
    }

    private void CacheToggleBoxes()
    {
        if (leftHandToggleBox == null)
        {
            leftHandToggleBox = ResolveToggleBox(leftHandAttractor, leftHandGrabAnchor, leftHandHoldParent);
        }

        if (rightHandToggleBox == null)
        {
            rightHandToggleBox = ResolveToggleBox(rightHandAttractor, rightHandGrabAnchor, rightHandHoldParent);
        }
    }

    private ToggleBox GetToggleBox(CowboyArmSide arm)
    {
        CacheToggleBoxes();
        return arm == CowboyArmSide.Right ? rightHandToggleBox : leftHandToggleBox;
    }

    private static ToggleBox ResolveToggleBox(GrabHandAttractor attractor, Transform grabAnchor, Transform holdParent)
    {
        if (attractor != null)
        {
            ToggleBox attractorToggle = attractor.GetToggleBox();
            if (attractorToggle != null)
            {
                return attractorToggle;
            }
        }

        ToggleBox anchorToggle = FindToggleBox(grabAnchor);
        if (anchorToggle != null)
        {
            return anchorToggle;
        }

        return FindToggleBox(holdParent);
    }

    private static ToggleBox FindToggleBox(Transform reference)
    {
        if (reference == null)
        {
            return null;
        }

        ToggleBox direct = reference.GetComponent<ToggleBox>();
        if (direct != null)
        {
            return direct;
        }

        return reference.GetComponentInChildren<ToggleBox>(true);
    }

    private void SetToggleBoxState(CowboyArmSide arm, bool active)
    {
        ToggleBox toggleBox = GetToggleBox(arm);
        if (toggleBox == null)
        {
            return;
        }

        if (active)
        {
            toggleBox.Activate();
        }
        else
        {
            toggleBox.Deactivate();
        }
    }

    private void SetAllToggleBoxesInactive()
    {
        SetToggleBoxState(CowboyArmSide.Left, false);
        SetToggleBoxState(CowboyArmSide.Right, false);
    }

    private void CacheInventory()
    {
        if (inventory != null)
        {
            return;
        }

        inventory = GetComponentInParent<Inventory>();
        if (inventory == null)
        {
            inventory = GetComponent<Inventory>();
        }
    }

    private Inventory GetInventory()
    {
        if (inventory == null)
        {
            CacheInventory();
        }

        return inventory;
    }

    private void CacheRobotSystems()
    {
        if (robotBehaviour == null)
            robotBehaviour = GetComponent<RobotStateController>();
        if (energyBot == null)
            energyBot = GetComponent<EnergyBot>();
        if (playerBrain == null)
            playerBrain = GetComponent<PlayerBrain>();
    }

    private ArmGrabState GetGrabState(CowboyArmSide arm)
    {
        return arm == CowboyArmSide.Right ? rightGrab : leftGrab;
    }

    private static CowboyArmSide GetOppositeArm(CowboyArmSide arm)
    {
        return arm == CowboyArmSide.Right ? CowboyArmSide.Left : CowboyArmSide.Right;
    }

    private void RemoveInventoryEntry(IGrabbable grabbable)
    {
        Inventory currentInventory = GetInventory();
        if (currentInventory == null)
        {
            return;
        }

        PickupType? slot = ResolvePickupSlot(grabbable);
        if (slot.HasValue)
        {
            currentInventory.RemoveItem(slot.Value);
        }
    }

    private static bool InventoryContainsReference(Inventory currentInventory, IGrabbable item)
    {
        if (currentInventory == null)
        {
            return false;
        }

        for (int i = 0; i < InventoryPickupTypes.Length; i++)
        {
            if (ReferenceEquals(currentInventory.GetItem(InventoryPickupTypes[i]), item))
            {
                return true;
            }
        }

        return false;
    }

    private static void RemoveInventoryReferences(Inventory currentInventory, IGrabbable item)
    {
        if (currentInventory == null)
        {
            return;
        }

        for (int i = 0; i < InventoryPickupTypes.Length; i++)
        {
            PickupType pickupType = InventoryPickupTypes[i];
            if (ReferenceEquals(currentInventory.GetItem(pickupType), item))
            {
                currentInventory.RemoveItem(pickupType);
            }
        }
    }
}
