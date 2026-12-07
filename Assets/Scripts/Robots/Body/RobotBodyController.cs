using UnityEngine;

/// <summary>
/// Executes movement/physics for a robot. This is the Body pillar that drives locomotion
/// and reacts to navigation events, while Brain/Heart decide intent.
/// </summary>
[RequireComponent(typeof(RobotBodyMaintenance))]
public class RobotBodyController : AnimatorBaseAgentController, IPooledObject
{
    [Header("Navigation")]
    [SerializeField] private float arrivalThresholdX = 2f;
    [SerializeField] private float arrivalThresholdY = 2f;
    [SerializeField] private float deadZoneX = 4f;
    [SerializeField] private float deadZoneY = 4f;
    [SerializeField] private UpdateLoop updateLoop = UpdateLoop.Update;

    [SerializeField] private RobotBodyMaintenance bodyMaintenance;
    [Header("Combat")]
    [SerializeField] private RobotAttackController attackController;
    [SerializeField] private bool isBoss;

    private RobotHeartNew heart;
    private WaypointPathFollower pathFollower;
    private IWaypointQueries waypointQueries;
    private IWaypointNotifier waypointNotifier;
    private System.Action stuckHandler;

    protected override void Awake()
    {
        base.Awake();
        heart = GetComponent<RobotHeartNew>();
        if (bodyMaintenance == null)
            bodyMaintenance = GetComponent<RobotBodyMaintenance>();
        if (attackController == null)
            attackController = GetComponent<RobotAttackController>();

        if (heart != null && heart.Role == RobotRole.Follower)
        {
            // Follower prefab sometimes leaves bodyReference at root while hipRb moves; align to hip for correct path origin.
            if (bodyReference == transform && hipRb != null && hipRb.transform != transform)
                bodyReference = hipRb.transform;
        }
    }

    public void Initialize(
        IWaypointQueries waypointQueries,
        IWaypointNotifier waypointNotifier,
        IRobotRespawnService respawnService)
    {
        bool navigationChanged = this.waypointQueries != waypointQueries
            || this.waypointNotifier != waypointNotifier;
        if (navigationChanged && pathFollower != null)
        {
            pathFollower.OnStuck -= stuckHandler;
            this.waypointNotifier?.Unsubscribe(pathFollower);
            pathFollower = null;
            stuckHandler = null;
        }

        this.waypointQueries = waypointQueries;
        this.waypointNotifier = waypointNotifier;
        if (bodyMaintenance != null && respawnService != null)
            bodyMaintenance.SetRespawnService(respawnService);

        AlignBodyReferenceForRole();
        if (pathFollower == null)
            SetupPathFollower();
        if (this.waypointNotifier != null && pathFollower != null)
            this.waypointNotifier.Subscribe(pathFollower);
    }

    public void SetIsBoss(bool value)
    {
        isBoss = value;
    }

    private void Update()
    {
        if (updateLoop == UpdateLoop.Update)
            pathFollower?.Update(Time.deltaTime);

        // Stop locomotion but preserve arrival until the active task observes it.
        if (HasArrivedAtDestination())
            StopLocomotionAtDestination();
    }

    protected override void FixedUpdate()
    {
        base.FixedUpdate();
        if (updateLoop == UpdateLoop.FixedUpdate)
            pathFollower?.Update(Time.fixedDeltaTime);

        if (HasArrivedAtDestination())
            StopLocomotionAtDestination();
    }

    private void StopLocomotionAtDestination() {
        SetMovement(0f);
        SetVerticalMovement(0f);
    }

    private void SetupPathFollower()
    {
        pathFollower = new WaypointPathFollower(bodyReference, this, waypointQueries,
            arrivalThresholdX, arrivalThresholdY, deadZoneX, deadZoneY);
        stuckHandler = HandlePathFollowerStuck;
        pathFollower.OnStuck += stuckHandler;
    }

    private void AlignBodyReferenceForRole()
    {
        if (heart == null)
            heart = GetComponent<RobotHeartNew>();

        if (heart == null || heart.Role != RobotRole.Follower)
            return;
        if (hipRb == null)
            return;
        if (bodyReference != transform)
            return;

        bodyReference = hipRb.transform;
        RobotEcosystemProbe.RecordBodyNavigationReference(this, bodyReference, "follower_hip_reference");
    }

    private void HandlePathFollowerStuck()
    {
        bodyMaintenance?.OnStuck(this, isBoss);
    }

    public void SetDestination(RoomWaypoint target, bool includeUnavailable = false)
    {
        pathFollower?.SetDestination(target, includeUnavailable);
    }

    public void SetDestination(RoomWaypoint target, Vector3? finalPosition, bool includeUnavailable = false)
    {
        pathFollower?.SetDestination(target, finalPosition, includeUnavailable);
    }

    /// <summary>
    /// Navigates through the waypoint graph, then uses a tighter threshold for the exact final position.
    /// </summary>
    public void SetDestination(
        RoomWaypoint target,
        Vector3 finalPosition,
        float preciseFinalArrivalThreshold,
        bool includeUnavailable = false)
    {
        pathFollower?.SetDestination(
            target,
            finalPosition,
            includeUnavailable,
            Mathf.Max(0.01f, preciseFinalArrivalThreshold));
    }

    /// <summary>
    /// Navigates to an exact final position with independent horizontal and vertical tolerances.
    /// </summary>
    public void SetDestination(
        RoomWaypoint target,
        Vector3 finalPosition,
        Vector2 preciseFinalArrivalThreshold,
        bool includeUnavailable = false,
        bool replaceTargetWaypoint = false)
    {
        pathFollower?.SetDestination(
            target,
            finalPosition,
            includeUnavailable,
            Mathf.Max(0.01f, preciseFinalArrivalThreshold.x),
            Mathf.Max(0.01f, preciseFinalArrivalThreshold.y),
            replaceTargetWaypoint);
    }

    public void SetDestination(Vector3 worldPosition, bool includeUnavailable = false)
    {
        if (waypointQueries == null)
        {
            return;
        }
        Vector2 position2D = worldPosition;
        RoomWaypoint waypoint = waypointQueries.GetClosestWaypoint(position2D, includeUnavailable);
        if (waypoint != null)
            pathFollower?.SetDestination(waypoint, worldPosition, includeUnavailable);
    }

    /// <summary>
    /// Waypoints from the one closest to this robot to the one closest to <paramref name="worldPosition"/>,
    /// without moving the robot. Empty when there is no navigation or no path.
    /// </summary>
    public System.Collections.Generic.List<RoomWaypoint> FindWaypointPathTo(
        Vector3 worldPosition,
        bool includeUnavailable = false)
    {
        var path = new System.Collections.Generic.List<RoomWaypoint>();
        if (waypointQueries == null)
            return path;

        if (includeUnavailable && waypointQueries is IWaypointService service)
            service.BuildAllNeighbors(true);

        Vector2 self = bodyReference != null ? bodyReference.position : transform.position;
        RoomWaypoint start = waypointQueries.GetClosestWaypoint(self, includeUnavailable);
        RoomWaypoint end = waypointQueries.GetClosestWaypoint((Vector2)worldPosition, includeUnavailable);
        if (start == null || end == null)
            return path;
        if (start == end)
        {
            path.Add(start);
            return path;
        }

        var found = waypointQueries.FindWorldPath(start, end);
        if (found == null || found.Count == 0)
            return path;

        path.AddRange(found);
        if (path[0] != start)
            path.Insert(0, start);
        return path;
    }

    /// <summary>
    /// Whether the waypoint closest to <paramref name="worldPosition"/> lies in the room the current path ends in.
    /// </summary>
    public bool IsInCurrentTargetRoom(Vector3 worldPosition, bool includeUnavailable = false)
    {
        RoomWaypoint current = CurrentTarget;
        if (waypointQueries == null || current == null || current.parentRoom == null)
            return false;

        RoomWaypoint closest = waypointQueries.GetClosestWaypoint((Vector2)worldPosition, includeUnavailable);
        return closest != null && ReferenceEquals(closest.parentRoom, current.parentRoom);
    }

    public bool HasArrivedAtDestination() => pathFollower != null && pathFollower.HasArrived;
    public RoomWaypoint CurrentTarget => pathFollower != null ? pathFollower.CurrentTarget : null;
    public RoomWaypoint StartPoint => waypointQueries?.GetStartPoint();
    public bool HasActivePath =>
        pathFollower != null
        && pathFollower.CurrentPathCount > 0
        && pathFollower.PathIndex < pathFollower.CurrentPathCount;
    public bool IsNavigationInitialized => waypointQueries != null && pathFollower != null;

    public void OnPathObsoleted(RoomWaypoint blockedWaypoint) =>
        pathFollower?.OnPathObsoleted(blockedWaypoint);

    public RoomWaypoint GetClosestWaypoint(RoomWaypoint exclude = null) =>
        pathFollower != null ? pathFollower.GetClosestWaypoint(exclude) : null;

    public RobotAttackController AttackController => attackController;

    public void OnReleaseToPool()
    {
        StopMovement();
        if (pathFollower != null)
        {
            pathFollower.OnStuck -= stuckHandler;
            waypointNotifier?.Unsubscribe(pathFollower);
        }
        pathFollower = null;
        stuckHandler = null;
    }

    public void OnAcquireFromPool()
    {
        SetMovement(0f);
        SetVerticalMovement(0f);
        if (pathFollower == null && waypointQueries != null)
        {
            AlignBodyReferenceForRole();
            SetupPathFollower();
        }
    }

    public void StopMovement()
    {
        pathFollower?.ClearPath();
    }


    private void OnDrawGizmos()
    {
        pathFollower?.DrawGizmos();
    }

    private void OnDrawGizmosSelected()
    {
        pathFollower?.DrawGizmos();
    }

}

