using UnityEngine;

/// <summary>
/// Saves a Worker or a Security Guard when it reaches the start room because it has nowhere left to go:
/// a robot heading home (ReturnHome), or a Security Guard whose security machines are all switched off,
/// even while it chases the player. Already saved robots and allies are never saved again.
/// </summary>
public class FollowEnemyTriggerHandler : MonoBehaviour
{
    private const float StayCheckInterval = 0.25f;

    [Header("Zone Detection")]
    public PositionTriggerZone roomsZone;
    [SerializeField] private RobotStateController stateController;

    private RobotHeartNew heart;
    private RobotBrainNew brain;
    private bool listening;
    private float nextStayCheckTime;

    private void Awake()
    {
        ResolveReferences();
    }

    private void OnEnable()
    {
        // Pooled robots are disabled and enabled again: listen on every enable, not only once.
        ResolveReferences();
        if (roomsZone != null && !listening)
        {
            roomsZone.onEnter.AddListener(OnEnemyEnterRoomZone);
            listening = true;
        }
    }

    private void OnDisable()
    {
        if (roomsZone != null && listening)
            roomsZone.onEnter.RemoveListener(OnEnemyEnterRoomZone);
        listening = false;
    }

    private void Update()
    {
        // The zone only reports entering; a robot may become rescuable while already standing in the start room.
        if (Time.time < nextStayCheckTime || roomsZone == null)
            return;

        nextStayCheckTime = Time.time + StayCheckInterval;
        if (!IsRescuable())
            return;

        // A guard chasing the player stops at the player, not at the room's center waypoint (the only thing the
        // zone can see): standing anywhere between the start room's doors counts.
        if (IsInsideStartRoom(ResolveBodyPosition()))
        {
            stateController.MarkAsSaved();
            return;
        }

        foreach (Collider2D collider in roomsZone.GetOverlappingColliders())
        {
            if (IsStartRoom(collider))
            {
                stateController.MarkAsSaved();
                return;
            }
        }
    }

    private Vector2 ResolveBodyPosition()
    {
        RobotBodyController body = stateController != null ? stateController.GetComponent<RobotBodyController>() : null;
        return body != null && body.BodyReference != null ? body.BodyReference.position : transform.position;
    }

    private static bool IsInsideStartRoom(Vector2 position)
    {
        foreach (RoomManager room in FindObjectsByType<RoomManager>(FindObjectsSortMode.None))
        {
            if (room == null || room.roomProperties == null || room.roomProperties.usageType != UsageType.Start)
                continue;
            if (IsInsideRoom(position, room.GetWaypoints()))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Whether <paramref name="position"/> is on the floor of the room whose waypoints are given: between its
    /// leftmost and rightmost waypoints (its doors) and level with them.
    /// </summary>
    public static bool IsInsideRoom(Vector2 position, System.Collections.Generic.IReadOnlyList<RoomWaypoint> waypoints)
    {
        const float FloorHalfHeight = 4f;
        if (waypoints == null || waypoints.Count == 0)
            return false;

        float minX = float.MaxValue;
        float maxX = float.MinValue;
        float floorY = 0f;
        int count = 0;
        foreach (RoomWaypoint waypoint in waypoints)
        {
            if (waypoint == null)
                continue;

            Vector3 point = waypoint.WorldPos;
            minX = Mathf.Min(minX, point.x);
            maxX = Mathf.Max(maxX, point.x);
            floorY += point.y;
            count++;
        }

        if (count == 0)
            return false;

        floorY /= count;
        return position.x >= minX && position.x <= maxX && Mathf.Abs(position.y - floorY) <= FloorHalfHeight;
    }

    private void OnEnemyEnterRoomZone(Collider2D collider)
    {
        if (stateController == null || collider == null)
            return;

        if (IsStartRoom(collider) && IsRescuable())
            stateController.MarkAsSaved();
    }

    private static bool IsStartRoom(Collider2D collider)
    {
        if (collider == null)
            return false;

        var room = collider.GetComponentInParent<RoomManager>();
        var roomProps = collider.GetComponentInParent<RoomProperties>();
        return room != null && room.roomProperties != null
            ? room.roomProperties.usageType == UsageType.Start
            : roomProps != null && roomProps.usageType == UsageType.Start;
    }

    /// <summary>Whether reaching the start room now saves this robot.</summary>
    public bool IsRescuable()
    {
        if (stateController == null || heart == null)
            return false;
        // An ally (or a robot already counted) was saved once: walking back into the start room does not count.
        if (stateController.IsSaved || RobotAllegiance.IsAlly(stateController))
            return false;
        if (stateController.CurrentState != RobotState.Alive)
            return false;

        return IsRescuable(
            heart.Role,
            heart.CurrentTask != null ? heart.CurrentTask.Type : (RobotTaskType?)null,
            brain != null ? brain.CurrentOptions : BrainOption.None);
    }

    /// <summary>
    /// Rescue rule: a save-eligible robot heading home, or a Security Guard left without any powered security
    /// machine (it chases the player into the start room rather than going home, it is still out of work).
    /// </summary>
    public static bool IsRescuable(RobotRole role, RobotTaskType? currentTask, BrainOption options)
    {
        if (!FactoryManager.IsSaveEligibleRole(role))
            return false;
        if (currentTask == RobotTaskType.ReturnHome)
            return true;

        return role == RobotRole.SecurityGuard && options.HasFlag(BrainOption.MachineUnavailable);
    }

    private void ResolveReferences()
    {
        if (stateController == null)
            stateController = GetComponent<RobotStateController>();
        if (roomsZone == null)
            roomsZone = GetComponent<PositionTriggerZone>();
        if (heart == null && stateController != null)
            heart = stateController.GetComponent<RobotHeartNew>();
        if (brain == null && stateController != null)
            brain = stateController.GetComponent<RobotBrainNew>();
    }
}
