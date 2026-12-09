using System;
using System.Collections.Generic;
using UnityEngine;


[Flags]
public enum BrainOption
{
    None = 0,
    Dead = 1 << 0,
    InDanger = 1 << 1,
    CanAttack = 1 << 2,
    PlayerDetected = 1 << 3,
    NeedMachine = 1 << 4,
    MachineUnavailable = 1 << 5,
    CollectorHasMission = 1 << 6,
    CollectorCargoSecure = 1 << 7,
    CollectorTargetUnavailable = 1 << 8,
    CollectorDockAccessGranted = 1 << 9,
    CollectorFlightFault = 1 << 10
}

/// <summary>
/// Brain mediates between perception/events and the Heart intent stack,
/// applying a role config to decide which task to surface.
/// </summary>
[RequireComponent(typeof(RobotHeartNew))]
public class RobotBrainNew : MonoBehaviour
{
    public event Action<BrainOption> UpdateBrainOption;
    public event Action<RobotTask> UpdatePlannedTask;

    [SerializeField] private RobotHeartNew heart;
    [SerializeField] private RobotBodyController body;

    // Memory holds contextual facts used to compute brain options.
    [SerializeField] private RobotMemoryNew memory;

    private BrainOption options;
    private RobotTask lastPlannedTask;
    private bool planPublicationSuspended;
    private RoomManager alarmRoom;
    public BrainOption CurrentOptions => options;
    public RobotHeartNew Heart => heart;
    public RobotBodyController Body => body;
    public RobotMemoryNew Memory => memory;
    public bool IsSecurityGuard => heart != null && heart.Role == RobotRole.SecurityGuard;

    private void Awake()
    {
        ResolveReferences();
        // Workers see the player through this sensor (they have no perception zone); it idles for other roles.
        if (GetComponent<PlayerBrain>() == null && GetComponent<RobotMoralitySensor>() == null)
            gameObject.AddComponent<RobotMoralitySensor>();
    }

    private void ResolveReferences()
    {
        if (heart == null)
            heart = GetComponent<RobotHeartNew>();
        if (body == null)
            body = GetComponent<RobotBodyController>();
        if (memory == null)
            memory = GetComponent<RobotMemoryNew>();
    }

    private void OnEnable()
    {
        if (memory != null)
        {
            memory.OnMemoryChanged -= UpdateMemoryState;
            memory.OnMemoryChanged += UpdateMemoryState;
            if (!planPublicationSuspended)
                PublishPlan(memory.Snapshot);
        }
    }

    private void OnDisable()
    {
        if (memory != null)
            memory.OnMemoryChanged -= UpdateMemoryState;
        WatchAlarmRoom(null);
        RobotMachineDestinationBalancer.ReleaseRobot(gameObject.GetInstanceID());
    }

    private void UpdateMemoryState(MemoryChangeEvent e)
    {
        PublishPlan(e.Snapshot);
    }

    public void OnPerceptionChanged(
        bool playerInDetectZone,
        bool playerInAttackZone,
        Vector3 playerPosition,
        bool hasKnownPosition = true,
        Transform playerTransform = null,
        RoomWaypoint playerWaypoint = null)
    {
        if (memory == null)
            return;

        bool seesPlayer = playerInDetectZone || playerInAttackZone;
        float playerMorality = 0f;
        if (seesPlayer)
        {
            // Each robot keeps the morality it saw; the brain plans with it.
            playerMorality = RobotMoralityRules.ReadPlayerMorality(playerTransform);
            memory.RememberPlayerMorality(playerMorality);
        }

        if (seesPlayer && heart != null && heart.Role == RobotRole.SecurityReception)
        {
            if (!RobotMoralityRules.ReceptionStaysAwake(playerMorality)
                && TryGetComponent(out SecurityReceptionFaintLock faintLock))
            {
                // A sleeping guard: a decent player walks past him.
                faintLock.TriggerFaint();
                return;
            }

            if (RobotMoralityRules.ReceptionRaisesAlarm(playerMorality))
                RaiseReceptionAlarm(playerTransform != null ? playerTransform.position : playerPosition);
        }

        RobotEcosystemProbe.RecordBrainCall(
            this,
            "OnPerceptionChanged",
            "detect=" + playerInDetectZone
            + " attack=" + playerInAttackZone
            + " knownPos=" + hasKnownPosition
            + " playerRef=" + (playerTransform != null ? playerTransform.name : "null")
            + " playerWaypoint=" + DescribeWaypoint(playerWaypoint));

        if (playerWaypoint != null)
            memory.RememberPlayerWaypoint(playerWaypoint, playerPosition);
        else if (playerTransform != null)
            memory.RememberPlayerTransform(playerTransform);
        else if (hasKnownPosition)
            memory.RememberPlayerPosition(playerPosition);

        memory.SetPlayerInDetectZone(playerInDetectZone);
        memory.SetPlayerInAttackZone(playerInAttackZone);

        if (!hasKnownPosition && playerTransform == null && !playerInDetectZone && !playerInAttackZone)
            memory.ClearPlayerPosition();
    }

    /// <summary>
    /// A robot without a perception zone (Worker) noticed the player nearby, or lost them: remembers the
    /// player and their morality, so a Worker can flee a player of very low morality.
    /// </summary>
    public void OnPlayerNearbyObserved(Transform player, bool nearby, float morality)
    {
        if (memory == null)
            return;

        if (nearby && player != null)
        {
            memory.RememberPlayerMorality(morality);
            memory.RememberPlayerTransform(player);
        }

        memory.SetPlayerInDetectZone(nearby);
    }

    private void RaiseReceptionAlarm(Vector3 playerPosition)
    {
        RoomWaypoint post = ResolveStartWaypoint();
        RoomManager room = post != null ? post.parentRoom : null;
        if (room == null)
            return;

        if (room.CurrentRoomAlarmState == AlarmState.Normal)
            Debug.Log("[Reception] Very low morality player seen at the entrance: alarm raised.", this);
        room.RaiseRoomThreat(AlarmState.Wanted, RoomThreatSource.ReceptionGuard, playerPosition);
    }

    public void OnDamageTaken(int damage)
    {
        OnDamageTaken(damage, null);
    }

    public void OnDamageTaken(int damage, Vector3? attackerPosition)
    {
        _ = damage;
        if (memory == null)
            return;

        RobotEcosystemProbe.RecordBrainCall(
            this,
            "OnDamageTaken",
            "damage=" + damage
            + " attackerPosition=" + (attackerPosition.HasValue ? attackerPosition.Value.ToString("F2") : "unknown"));

        if (attackerPosition.HasValue)
            memory.RegisterAttack(attackerPosition.Value);
        else
            memory.RegisterAttack();
    }

    /// <summary>
    /// Backward-compatible bridge for legacy trigger handlers.
    /// </summary>
    public void OnPlayerInAttackZoneChanged(bool inZone, Transform playerReference)
    {
        Vector3 playerPosition = playerReference != null ? playerReference.position : Vector3.zero;
        bool playerDetected = memory != null && memory.PlayerInDetectZone;
        OnPerceptionChanged(playerDetected, inZone, playerPosition, hasKnownPosition: playerReference != null, playerTransform: playerReference);
    }

    public void OnMachineStateEvent(object machinePayload, bool isOn)
    {
        if (memory == null)
            return;

        RobotEcosystemProbe.RecordBrainCall(
            this,
            "OnMachineStateEvent",
            "payload=" + DescribePayload(machinePayload) + " isOn=" + isOn);

        RoomWaypoint waypoint = ResolveWaypoint(machinePayload);
        if (waypoint != null)
            memory.SetRoomWaypointAvailability(waypoint, isOn);

        if (!isOn)
            memory.ChangeConnectionToMachine(false);
    }

    public void OnSecurityDispatch(object machinePayload)
    {
        if (memory == null)
            return;

        RobotEcosystemProbe.RecordBrainCall(
            this,
            "OnSecurityDispatch",
            "payload=" + DescribePayload(machinePayload));

        RoomWaypoint waypoint = ResolveWaypoint(machinePayload);
        if (waypoint != null)
            memory.SetLastVisitedPoint(waypoint);
    }

    public bool CanUseMachineSlot(BaseMachine machine, RobotTaskType slotTaskType)
    {
        _ = machine;
        if (heart == null || heart.CurrentTask == null)
            return false;
        return heart.CurrentTask.Type == slotTaskType;
    }

    /// <summary>
    /// Assigns one claimed mission through Memory without directly manipulating Heart.
    /// </summary>
    public bool OnCollectorMissionAssigned(CollectorMissionAssignment assignment)
    {
        if (!CanAcceptCollectorIngress() || assignment == null)
            return false;

        return memory.TryAssignCollectorMission(assignment);
    }

    /// <summary>
    /// Compatibility ingress for recording a Worker Collector route in Memory.
    /// </summary>
    public bool OnWorkerCollectorMissionAssigned(WorkerCollectorMissionAssignment assignment)
    {
        if (!CanAcceptWorkerCollectorIngress() || assignment == null)
            return false;
        return memory.TryAssignWorkerCollectorMission(assignment);
    }

    /// <summary>
    /// Records one physical Worker Collector observation in Memory.
    /// </summary>
    public bool OnWorkerCollectorBodyObservation(WorkerCollectorBodyObservation observation)
    {
        if (!CanAcceptWorkerCollectorIngress())
            return false;
        return memory.TryApplyWorkerCollectorObservation(observation);
    }

    /// <summary>
    /// Clears only the matching Worker Collector assignment through Memory.
    /// </summary>
    public bool OnWorkerCollectorMissionCleared(WorkerCollectorMissionAssignment assignment)
    {
        if (!CanAcceptWorkerCollectorIngress() || assignment == null)
            return false;
        return memory.TryClearWorkerCollectorMission(assignment);
    }

    /// <summary>
    /// Records one discrete physical observation from the Collector body.
    /// </summary>
    public bool OnCollectorBodyObservation(CollectorBodyObservation observation)
    {
        if (!CanAcceptCollectorIngress())
            return false;

        return memory.TryApplyCollectorObservation(observation);
    }

    /// <summary>
    /// Records a dock-access grant or revocation from the owning machine.
    /// </summary>
    public bool OnCollectorDockAccessChanged(CollectorMissionAssignment assignment, bool granted)
    {
        if (!CanAcceptCollectorIngress() || assignment == null)
            return false;

        return memory.TrySetCollectorDockAccess(assignment, granted);
    }

    /// <summary>
    /// Invalidates the matching Collector target without destroying it.
    /// </summary>
    public bool OnCollectorTargetInvalidated(CollectorMissionAssignment assignment)
    {
        if (!CanAcceptCollectorIngress() || assignment == null)
            return false;

        return memory.TryInvalidateCollectorTarget(assignment);
    }

    /// <summary>
    /// Confirms a matching normal or abort intake transaction.
    /// </summary>
    public bool OnCollectorIntakeConfirmed(CollectorMissionAssignment assignment)
    {
        if (!CanAcceptCollectorIngress() || assignment == null)
            return false;

        return memory.TryConfirmCollectorIntake(assignment);
    }

    /// <summary>
    /// Cancels the matching mission through Memory.
    /// </summary>
    public bool OnCollectorMissionCancelled(CollectorMissionAssignment assignment)
    {
        if (!CanAcceptCollectorIngress() || assignment == null)
            return false;

        return memory.TryCancelCollectorMission(assignment);
    }

    /// <summary>
    /// Temporarily gates Collector ingress and plan publication during pool transactions.
    /// </summary>
    public void SetPlanPublicationSuspended(bool suspended)
    {
        planPublicationSuspended = suspended;
    }

    /// <summary>
    /// Clears cached options and task identity so a pooled use starts from current Memory facts.
    /// </summary>
    public void ResetPlanningCache()
    {
        options = BrainOption.None;
        lastPlannedTask = null;
    }

    public void CompleteReactivateTask(BaseMachine machine, bool reached)
    {
        _ = reached;
        MachineType? nextDesiredMachineType = IsSecurityGuard
            ? MachineType.SecurityMachine
            : null;

        heart?.CompleteCurrentTask();

        if (memory != null && machine != null)
        {
            Debug.Log(
                $"[RobotBrainNew] Reactivation task completed machine={machine.name} nextDesired={(nextDesiredMachineType.HasValue ? nextDesiredMachineType.Value.ToString() : "none")}",
                this);
            memory.NotifyReactivationCompleted(machine, nextDesiredMachineType);
        }

        if (IsSecurityGuard)
        {
            MachineSecurityManager manager = FindFirstObjectByType<MachineSecurityManager>();
            if (manager == null || !manager.ReturnGuardToAssignedPost(this))
                memory?.SetDesiredMachineType(MachineType.SecurityMachine);
        }
    }

    public bool TryGetCurrentPlan(out BrainOption currentOptions, out RobotTask plannedTask)
    {
        if (memory == null)
        {
            currentOptions = BrainOption.None;
            plannedTask = null;
            return false;
        }

        var snapshot = memory.Snapshot;
        currentOptions = BuildOptions(snapshot);
        plannedTask = BuildTaskFromOptions(currentOptions, snapshot);
        return true;
    }

    private void PublishPlan(RobotMemorySnapshotNew snapshot)
    {
        if (planPublicationSuspended)
            return;

        var nextOptions = BuildOptions(snapshot);
        if (!nextOptions.HasFlag(BrainOption.NeedMachine))
            RobotMachineDestinationBalancer.ReleaseRobot(gameObject.GetInstanceID());

        if (nextOptions != options)
        {
            options = nextOptions;
            UpdateBrainOption?.Invoke(options);
        }

        var nextTask = BuildTaskFromOptions(nextOptions, snapshot);
        if (IsSameTask(nextTask, lastPlannedTask))
            return;

        lastPlannedTask = nextTask;
        if (nextTask != null)
            UpdatePlannedTask?.Invoke(nextTask);

        RobotNewTrace.Log(
            this,
            eventSource: "BrainNew.PublishPlan",
            memoryDelta: "snapshot",
            brainOptions: nextOptions,
            plannedTask: nextTask,
            heartCurrentTask: heart != null ? heart.CurrentTask : null,
            taskSignal: "plan");
    }

    private BrainOption BuildOptions(RobotMemorySnapshotNew s)
    {
        BrainOption o = BrainOption.None;
        if (s.IsDead) o |= BrainOption.Dead;
        if (s.WasRecentlyAttacked) o |= BrainOption.InDanger;
        if (s.PlayerInAttackZone && !HoldsPunches(s)) o |= BrainOption.CanAttack;
        if (s.PlayerInDetectZone) o |= BrainOption.PlayerDetected;

        bool isCollector = heart != null && heart.Role == RobotRole.Collector;
        bool isWorkerCollector = heart != null && heart.Role == RobotRole.WorkerCollector;
        if (!isCollector && !isWorkerCollector)
        {
            if (ShouldNeedMachine(s)) o |= BrainOption.NeedMachine;
            bool machineUnavailable = heart != null && heart.Role switch
            {
                RobotRole.Worker => !HasAnyWorkerMachineWaypoint(s),
                RobotRole.SecurityGuard => !HasAnyGuardMachineWaypoint(s),
                _ => !HasAvailableWaypoint(s)
            };
            if (machineUnavailable) o |= BrainOption.MachineUnavailable;
        }

        if (isCollector)
        {
            if (s.Collector.Assignment != null) o |= BrainOption.CollectorHasMission;
            if (s.Collector.CargoSecure) o |= BrainOption.CollectorCargoSecure;
            if (s.Collector.TargetUnavailable) o |= BrainOption.CollectorTargetUnavailable;
            if (s.Collector.DockAccessGranted) o |= BrainOption.CollectorDockAccessGranted;
            if (s.Collector.FlightFault) o |= BrainOption.CollectorFlightFault;
        }
        return o;
    }

    /// <summary>
    /// Enemies do not punch a player of good morality unless their post room is Wanted; the Boss always fights.
    /// </summary>
    private bool HoldsPunches(RobotMemorySnapshotNew s) {
        if (heart == null || heart.Role == RobotRole.Boss) {
            return false;
        }

        RoomWaypoint post = ResolveStartWaypoint();
        RoomManager room = post != null ? post.parentRoom : null;
        WatchAlarmRoom(room);
        AlarmState alarm = room != null ? room.CurrentRoomAlarmState : AlarmState.Normal;
        return RobotMoralityRules.SparesPlayer(s, alarm);
    }

    /// <summary>Replans when the post room's alarm changes, so a Wanted alarm releases the punches.</summary>
    private void WatchAlarmRoom(RoomManager room) {
        if (ReferenceEquals(alarmRoom, room)) {
            return;
        }

        if (alarmRoom != null) {
            alarmRoom.OnRoomAlarmChanged -= HandleRoomAlarmChanged;
        }

        alarmRoom = room;
        if (alarmRoom != null) {
            alarmRoom.OnRoomAlarmChanged += HandleRoomAlarmChanged;
        }
    }

    private void HandleRoomAlarmChanged(AlarmState _) {
        if (memory != null && isActiveAndEnabled && !planPublicationSuspended) {
            PublishPlan(memory.Snapshot);
        }
    }

    private static bool HasAvailableWaypoint(RobotMemorySnapshotNew s)
    {
        if (s.AllAvailableWaypoints == null || s.AllAvailableWaypoints.Count == 0)
            return false;

        foreach (var entry in s.AllAvailableWaypoints)
        {
            if (entry.Value)
                return true;
        }

        return false;
    }

    private static bool HasAnyWorkerMachineWaypoint(RobotMemorySnapshotNew s)
    {
        if (s.AllAvailableWaypoints == null || s.AllAvailableWaypoints.Count == 0)
            return false;

        foreach (var entry in s.AllAvailableWaypoints)
        {
            if (entry.Key == null)
                continue;

            if (!entry.Value)
                continue;

            if ((entry.Key.type == WaypointType.Work || entry.Key.type == WaypointType.Rest)
                && HasOperationalMachineForWaypoint(entry.Key))
                return true;
        }

        return false;
    }

    private static bool HasAnyGuardMachineWaypoint(RobotMemorySnapshotNew s)
    {
        if (s.AllAvailableWaypoints == null || s.AllAvailableWaypoints.Count == 0)
            return false;

        foreach (var entry in s.AllAvailableWaypoints)
        {
            if (entry.Key == null || !entry.Value)
                continue;
            if ((entry.Key.type == WaypointType.Security || entry.Key.type == WaypointType.Rest)
                && HasOperationalMachineForWaypoint(entry.Key))
                return true;
        }

        return false;
    }

    private static bool ShouldNeedMachine(RobotMemorySnapshotNew s)
    {
        if (s.IsConnectedToMachine)
            return false;

        // If a desired machine is known, we must keep planning toward it even while
        // a transition flag is active (handoff/replacement path).
        if (s.DesiredMachineType.HasValue)
            return true;

        return !s.IsMachineTransitionInProgress;
    }

    private RobotTask BuildTaskFromOptions(BrainOption o, RobotMemorySnapshotNew snapshot)
    {
        if (o.HasFlag(BrainOption.Dead))
            return new RobotTask(RobotTaskType.Dead);

        if (heart == null)
            throw new InvalidOperationException($"{nameof(RobotHeartNew)} is required to resolve role in {nameof(RobotBrainNew)}.");

        switch (heart.Role)
        {
            case RobotRole.Worker:
                if (o.HasFlag(BrainOption.InDanger) || RobotMoralityRules.WorkerFearsPlayer(snapshot))
                    return new RobotTask(RobotTaskType.Flee);

                if (o.HasFlag(BrainOption.NeedMachine))
                {
                    if (o.HasFlag(BrainOption.MachineUnavailable))
                        return new RobotTask(RobotTaskType.ReturnHome, ResolveStartWaypoint());

                    int robotId = gameObject.GetInstanceID();
                    var waypoint = FindBestWaypointForRole(RobotRole.Worker, snapshot, robotId);
                    if (waypoint == null)
                        return new RobotTask(RobotTaskType.ReturnHome, ResolveStartWaypoint());

                    RobotMachineDestinationBalancer.AssignDestination(robotId, waypoint);
                    return new RobotTask(RobotTaskType.GoToMachine, waypoint);
                }

                if (snapshot.LastVisitedPoint != null)
                {
                    if (snapshot.LastVisitedPoint.type == WaypointType.Work)
                        return new RobotTask(RobotTaskType.WorkAtMachine, snapshot.LastVisitedPoint);
                    else if (snapshot.LastVisitedPoint.type == WaypointType.Rest)
                        return new RobotTask(RobotTaskType.Rest, snapshot.LastVisitedPoint);
                    else
                    {
                        return new RobotTask(RobotTaskType.SearchForMachine);
                    }
                }

                return new RobotTask(RobotTaskType.WorkAtMachine);

            case RobotRole.SecurityGuard:
                if (o.HasFlag(BrainOption.CanAttack))
                    return new RobotTask(RobotTaskType.AttackTarget, BuildPlayerPayload(snapshot));
                if (o.HasFlag(BrainOption.PlayerDetected))
                    return new RobotTask(RobotTaskType.ChasePlayer, BuildPlayerPayload(snapshot));
                if (o.HasFlag(BrainOption.InDanger))
                    return new RobotTask(RobotTaskType.Flee);
                if (snapshot.PendingReactivationMachine != null)
                    return new RobotTask(RobotTaskType.ReactivateMachine, snapshot.PendingReactivationMachine);
                if (o.HasFlag(BrainOption.NeedMachine))
                {
                    if (o.HasFlag(BrainOption.MachineUnavailable))
                        return new RobotTask(RobotTaskType.ReturnHome, ResolveStartWaypoint());

                    var securityWaypoint = FindBestWaypointForRole(RobotRole.SecurityGuard, snapshot, gameObject.GetInstanceID());
                    if (securityWaypoint == null)
                        return new RobotTask(RobotTaskType.Idle);

                    if (IsBalancedMachineWaypointType(securityWaypoint.type))
                        RobotMachineDestinationBalancer.AssignDestination(gameObject.GetInstanceID(), securityWaypoint);
                    return new RobotTask(RobotTaskType.GoToMachine, securityWaypoint);
                }
                if (snapshot.LastVisitedPoint != null)
                {
                    if (snapshot.LastVisitedPoint.type == WaypointType.Security)
                        return new RobotTask(RobotTaskType.GuardPost, snapshot.LastVisitedPoint);
                    if (snapshot.LastVisitedPoint.type == WaypointType.Rest)
                        return new RobotTask(RobotTaskType.Rest, snapshot.LastVisitedPoint);
                }
                return new RobotTask(RobotTaskType.GuardPost);

            case RobotRole.SecurityReception:
                if (o.HasFlag(BrainOption.CanAttack))
                    return new RobotTask(RobotTaskType.AttackTarget, BuildPlayerPayload(snapshot));
                return new RobotTask(RobotTaskType.Idle);

            case RobotRole.WorkerSpawner:
                if (o.HasFlag(BrainOption.Dead))
                    return new RobotTask(RobotTaskType.Dead);
                if (o.HasFlag(BrainOption.InDanger))
                    return new RobotTask(RobotTaskType.Faint);
                if (o.HasFlag(BrainOption.NeedMachine))
                {
                    var spawnWaypoint = FindBestWaypointForRole(RobotRole.WorkerSpawner, snapshot, gameObject.GetInstanceID());
                    return spawnWaypoint != null
                        ? new RobotTask(RobotTaskType.GoToMachine, spawnWaypoint)
                        : new RobotTask(RobotTaskType.Idle);
                }
                return new RobotTask(RobotTaskType.SpawnFollowers);

            case RobotRole.Follower:
                if (o.HasFlag(BrainOption.PlayerDetected) || o.HasFlag(BrainOption.CanAttack))
                    return new RobotTask(RobotTaskType.ChasePlayer, BuildFollowerPlayerPayload(snapshot));
                if (snapshot.HasLastKnownPlayerPosition)
                    return new RobotTask(RobotTaskType.ChasePlayer, BuildFollowerPlayerPayload(snapshot));
                return new RobotTask(RobotTaskType.Idle);

            case RobotRole.Boss:
                if (o.HasFlag(BrainOption.CanAttack))
                {
                    Debug.Log(
                        $"[Boss] Planning attack target={DescribePayload(BuildPlayerPayload(snapshot))}.",
                        this);
                    return new RobotTask(RobotTaskType.AttackTarget, BuildPlayerPayload(snapshot));
                }
                if (o.HasFlag(BrainOption.PlayerDetected))
                    Debug.Log("[Boss] Player detected outside attack range; holding the end-room position.", this);
                if (o.HasFlag(BrainOption.InDanger))
                    Debug.Log("[Boss] Damage/danger detected; holding the end-room position.", this);
                return new RobotTask(RobotTaskType.Idle);

            case RobotRole.Collector:
                return BuildCollectorTask(snapshot);

            case RobotRole.WorkerCollector:
                return BuildWorkerCollectorTask(snapshot);

            default:
                throw new ArgumentOutOfRangeException();
        }
    }

    private static RobotTask BuildCollectorTask(RobotMemorySnapshotNew snapshot)
    {
        CollectorMissionFacts facts = snapshot.Collector;
        CollectorMissionAssignment assignment = facts.Assignment;
        if (assignment == null || facts.IntakeConfirmed)
            return new RobotTask(RobotTaskType.CollectorStandby);

        bool mustAbort = facts.TargetUnavailable || facts.MissionCancelled || facts.FlightFault;
        if (mustAbort)
        {
            return new RobotTask(
                facts.DockAccessGranted
                    ? RobotTaskType.CollectorDock
                    : RobotTaskType.CollectorAbortAndReturn,
                assignment);
        }

        if (!facts.LaunchExitReached)
            return new RobotTask(RobotTaskType.CollectorLaunch, assignment);
        if (facts.CargoLost)
            return new RobotTask(RobotTaskType.CollectorGatherCargo, assignment);
        if (!facts.TargetApproachReached)
            return new RobotTask(RobotTaskType.CollectorFlyToTarget, assignment);
        if (!facts.CargoSecure)
            return new RobotTask(RobotTaskType.CollectorGatherCargo, assignment);
        if (!facts.DockAccessGranted)
            return new RobotTask(RobotTaskType.CollectorReturnHome, assignment);
        return new RobotTask(RobotTaskType.CollectorDock, assignment);
    }

    private RobotTask BuildWorkerCollectorTask(RobotMemorySnapshotNew snapshot)
    {
        WorkerCollectorMissionFacts facts = snapshot.WorkerCollector;
        WorkerCollectorMissionAssignment assignment = facts.Assignment;
        if (assignment == null)
            return new RobotTask(RobotTaskType.WorkerCollectorFindCube);
        if (facts.DeliveryAccepted)
        {
            if (!facts.WaitingForBatch || facts.RestCompleted)
                return new RobotTask(RobotTaskType.WorkerCollectorFindCube, assignment);
            if (!facts.BatchCompleted)
                return new RobotTask(RobotTaskType.WorkerCollectorWaitForBatch, assignment);
            if (assignment.Rest == null)
                return new RobotTask(RobotTaskType.ReturnHome, ResolveStartWaypoint());
            if (!facts.RestApproachReached)
                return new RobotTask(RobotTaskType.WorkerCollectorMoveToRest, assignment);
            return new RobotTask(RobotTaskType.WorkerCollectorRest, assignment, facts.RestUntil);
        }
        if (facts.TargetUnavailable || facts.CargoLost)
            return new RobotTask(RobotTaskType.WorkerCollectorFindCube, assignment);
        if (!assignment.HasClaimedTarget) {
            return new RobotTask(
                facts.SourceApproachReached
                    ? RobotTaskType.WorkerCollectorAcquireCube
                    : RobotTaskType.WorkerCollectorMoveToSource,
                assignment);
        }
        if (!facts.TargetApproachReached)
            return new RobotTask(RobotTaskType.WorkerCollectorMoveToCube, assignment);
        if (!facts.CargoSecured)
            return new RobotTask(RobotTaskType.WorkerCollectorGrabCube, assignment);
        if (!facts.GarageAvailable)
            return new RobotTask(RobotTaskType.WorkerCollectorWaitForGarage, assignment);
        if (!facts.DropOffApproachReached)
            return new RobotTask(RobotTaskType.WorkerCollectorMoveToGarage, assignment);
        return new RobotTask(RobotTaskType.WorkerCollectorDepositCube, assignment);
    }

    private bool CanAcceptCollectorIngress()
    {
        ResolveReferences();
        return !planPublicationSuspended
            && memory != null
            && heart != null
            && heart.Role == RobotRole.Collector;
    }

    private bool CanAcceptWorkerCollectorIngress()
    {
        ResolveReferences();
        return !planPublicationSuspended
            && memory != null
            && heart != null
            && heart.Role == RobotRole.WorkerCollector;
    }

    private static RoomWaypoint FindBestWaypointForRole(RobotRole role, RobotMemorySnapshotNew snapshot, int robotId)
    {
        switch (role)
        {
            case RobotRole.Worker:
                return FindBestWaypointForWorker(snapshot, robotId);
            case RobotRole.SecurityGuard:
                return FindBestWaypointForGuard(snapshot, robotId);
            case RobotRole.WorkerSpawner:
                return FindBestWaypointForSpawner(snapshot);
            default:
                return null;
        }
    }

    private static RoomWaypoint FindBestWaypointForWorker(RobotMemorySnapshotNew snapshot, int robotId)
    {
        if (snapshot.DesiredMachineType.HasValue)
        {
            var desired = FindByDesiredMachineTypeBalanced(snapshot, snapshot.DesiredMachineType.Value, availableOnly: true, robotId);
            if (desired != null)
                return desired;

            var fallback = FindFallbackWaypointForUnavailableDesiredMachine(snapshot, snapshot.DesiredMachineType.Value, robotId);
            if (fallback != null)
                return fallback;
        }

        // Cycle preference: after Work go to Rest, after Rest go to Work.
        if (snapshot.LastVisitedPoint != null)
        {
            if (snapshot.LastVisitedPoint.type == WaypointType.Work)
                return FindByPriorityBalanced(snapshot, availableOnly: true, robotId, WaypointType.Rest, WaypointType.Work);
            if (snapshot.LastVisitedPoint.type == WaypointType.Rest)
                return FindByPriorityBalanced(snapshot, availableOnly: true, robotId, WaypointType.Work, WaypointType.Rest);
        }

        return FindByPriorityBalanced(snapshot, availableOnly: true, robotId, WaypointType.Work, WaypointType.Rest);
    }

    private static RoomWaypoint FindFallbackWaypointForUnavailableDesiredMachine(
        RobotMemorySnapshotNew snapshot,
        MachineType desiredMachineType,
        int robotId)
    {
        switch (desiredMachineType)
        {
            case MachineType.WorkStation:
                return FindByPriorityBalanced(snapshot, availableOnly: true, robotId, WaypointType.Rest);
            case MachineType.RestStation:
                return FindByPriorityBalanced(snapshot, availableOnly: true, robotId, WaypointType.Work);
            default:
                return null;
        }
    }

    private static RoomWaypoint FindByDesiredMachineTypeBalanced(RobotMemorySnapshotNew snapshot, MachineType desiredMachineType, bool availableOnly, int robotId)
    {
        WaypointType? desiredWaypointType = null;
        switch (desiredMachineType)
        {
            case MachineType.WorkStation:
                desiredWaypointType = WaypointType.Work;
                break;
            case MachineType.RestStation:
                desiredWaypointType = WaypointType.Rest;
                break;
            case MachineType.SecurityMachine:
                desiredWaypointType = WaypointType.Security;
                break;
        }

        if (!desiredWaypointType.HasValue)
            return null;

        return FindByPriorityBalanced(snapshot, availableOnly, robotId, desiredWaypointType.Value);
    }

    private static RoomWaypoint FindByPriorityBalanced(RobotMemorySnapshotNew snapshot, bool availableOnly, int robotId, params WaypointType[] orderedTypes)
    {
        if (snapshot.AllAvailableWaypoints == null || snapshot.AllAvailableWaypoints.Count == 0)
            return null;

        var candidates = new List<RoomWaypoint>();
        foreach (WaypointType type in orderedTypes)
        {
            candidates.Clear();
            foreach (var pair in snapshot.AllAvailableWaypoints)
            {
                if (pair.Key == null)
                    continue;
                if (availableOnly && !pair.Value)
                    continue;
                if (pair.Key.type != type)
                    continue;
                if (IsBalancedMachineWaypointType(type)
                    && !HasOperationalMachineForWaypoint(pair.Key))
                    continue;

                candidates.Add(pair.Key);
            }

            if (!IsBalancedMachineWaypointType(type))
            {
                if (candidates.Count > 0)
                    return candidates[0];
                continue;
            }

            RoomWaypoint selected = RobotMachineDestinationBalancer.SelectLeastTargeted(candidates, robotId);
            if (selected != null)
                return selected;
        }

        return null;
    }

    private static RoomWaypoint FindBestWaypointForGuard(RobotMemorySnapshotNew snapshot, int robotId)
    {
        if (snapshot.DesiredMachineType.HasValue)
        {
            var desired = FindByDesiredMachineTypeBalanced(snapshot, snapshot.DesiredMachineType.Value, availableOnly: true, robotId);
            if (desired != null)
                return desired;
        }

        if (snapshot.LastVisitedPoint != null && snapshot.LastVisitedPoint.type == WaypointType.Rest)
            return FindByPriorityBalanced(snapshot, availableOnly: true, robotId, WaypointType.Rest, WaypointType.Security);

        // Security guards only use security/rest stations during normal machine cycles.
        return FindByPriorityBalanced(snapshot, availableOnly: true, robotId, WaypointType.Security, WaypointType.Rest);
    }

    private static bool IsBalancedMachineWaypointType(WaypointType type)
    {
        return type == WaypointType.Work
            || type == WaypointType.Rest
            || type == WaypointType.Security;
    }

    private static bool HasOperationalMachineForWaypoint(RoomWaypoint waypoint)
    {
        if (waypoint == null)
            return false;

        RoomManager room = waypoint.parentRoom;
        if (room == null)
            return true;

        switch (waypoint.type)
        {
            case WaypointType.Work:
                return room.factorymMachinesInRoom != null
                    && room.factorymMachinesInRoom.Exists(machine => machine != null && machine.IsOn);
            case WaypointType.Rest:
                return room.restingMachinesInRoom != null
                    && room.restingMachinesInRoom.Exists(machine => machine != null && machine.IsOn);
            case WaypointType.Security:
                return room.securityMachinesInRoom != null
                    && room.securityMachinesInRoom.Exists(machine => machine != null && machine.IsOn);
            default:
                return true;
        }
    }

    private static RoomWaypoint FindBestWaypointForSpawner(RobotMemorySnapshotNew snapshot)
    {
        // Priority: original spawner point if still available.
        var last = snapshot.LastVisitedPoint;
        if (last != null
            && last.type == WaypointType.Spawner
            && snapshot.AllAvailableWaypoints != null
            && snapshot.AllAvailableWaypoints.TryGetValue(last, out bool isAvailable)
            && isAvailable)
        {
            return last;
        }

        return FindByPriority(snapshot, availableOnly: true, WaypointType.Spawner);
    }

    private static RoomWaypoint FindRandomEndRoomWaypoint(RobotMemorySnapshotNew snapshot)
    {
        if (snapshot.AllAvailableWaypoints == null || snapshot.AllAvailableWaypoints.Count == 0)
            return null;

        var candidates = new List<RoomWaypoint>();
        foreach (var pair in snapshot.AllAvailableWaypoints)
        {
            var waypoint = pair.Key;
            if (waypoint == null || waypoint.parentRoom == null || waypoint.parentRoom.roomProperties == null)
                continue;
            if (waypoint.parentRoom.roomProperties.usageType != UsageType.End)
                continue;
            if (waypoint.type != WaypointType.Center)
                continue;

            candidates.Add(waypoint);
        }

        if (candidates.Count == 0)
            return null;

        if (snapshot.LastVisitedPoint != null && candidates.Count > 1)
            candidates.Remove(snapshot.LastVisitedPoint);

        return candidates[UnityEngine.Random.Range(0, candidates.Count)];
    }

    private static RoomWaypoint FindByPriority(RobotMemorySnapshotNew snapshot, bool availableOnly, params WaypointType[] orderedTypes)
    {
        if (snapshot.AllAvailableWaypoints == null || snapshot.AllAvailableWaypoints.Count == 0)
            return null;

        foreach (var type in orderedTypes)
        {
            foreach (var pair in snapshot.AllAvailableWaypoints)
            {
                if (pair.Key == null)
                    continue;
                if (availableOnly && !pair.Value)
                    continue;

                if (pair.Key.type == type)
                    return pair.Key;
            }
        }

        return null;
    }

    private static object BuildPlayerPayload(RobotMemorySnapshotNew snapshot)
    {
        if (snapshot.LastKnownPlayerTransform != null)
            return snapshot.LastKnownPlayerTransform;

        return snapshot.HasLastKnownPlayerPosition ? snapshot.LastKnownPlayerPosition : null;
    }

    private static object BuildFollowerPlayerPayload(RobotMemorySnapshotNew snapshot)
    {
        if (snapshot.LastKnownPlayerWaypoint != null)
        {
            return new RobotPlayerChaseTarget(
                snapshot.LastKnownPlayerWaypoint,
                snapshot.LastKnownPlayerPosition,
                snapshot.HasLastKnownPlayerPosition);
        }

        return snapshot.HasLastKnownPlayerPosition ? snapshot.LastKnownPlayerPosition : null;
    }

    private RoomWaypoint ResolveStartWaypoint()
    {
        return body != null ? body.StartPoint : null;
    }

    private static bool IsSameTask(RobotTask left, RobotTask right)
    {
        if (left == null && right == null)
            return true;
        if (left == null || right == null)
            return false;

        return left.Type == right.Type && Equals(left.Payload, right.Payload);
    }

    private static RoomWaypoint ResolveWaypoint(object payload)
    {
        if (payload is RoomWaypoint waypoint)
            return waypoint;

        if (payload is BaseMachine machine && machine != null)
            return MachineWaypointResolver.Resolve(machine);

        if (payload is Component component && component != null)
            return component.GetComponent<RoomWaypoint>() ?? component.GetComponentInParent<RoomWaypoint>();

        if (payload is GameObject gameObject && gameObject != null)
            return gameObject.GetComponent<RoomWaypoint>() ?? gameObject.GetComponentInParent<RoomWaypoint>();

        return null;
    }

    private static string DescribePayload(object payload)
    {
        if (payload == null)
            return "null";
        if (payload is RoomWaypoint waypoint && waypoint != null)
            return "RoomWaypoint:" + waypoint.type;
        if (payload is BaseMachine machine && machine != null)
            return "BaseMachine:" + machine.name;
        if (payload is Component component && component != null)
            return "Component:" + component.name;
        if (payload is GameObject gameObject && gameObject != null)
            return "GameObject:" + gameObject.name;
        return payload.GetType().Name;
    }

    private static string DescribeWaypoint(RoomWaypoint waypoint)
    {
        return waypoint != null ? waypoint.type + "@" + waypoint.WorldPos.ToString("F2") : "null";
    }
}
