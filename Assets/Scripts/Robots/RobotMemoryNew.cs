using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Stores information remembered by the enemy such as the last known player position and received attacks.
/// </summary>
public class RobotMemoryNew : MonoBehaviour, IRobotMemoryNew
{
    [Header("Player Memory")]

    private readonly RobotMemoryStateNew memoryState = new RobotMemoryStateNew();
    public Vector3 LastKnownPlayerPosition => memoryState.LastKnownPlayerPosition;
    public Transform LastKnownPlayerTransform => memoryState.LastKnownPlayerTransform;
    public RoomWaypoint LastKnownPlayerWaypoint => memoryState.LastKnownPlayerWaypoint;
    public bool PlayerInAttackZone => memoryState.PlayerInAttackZone;
    public bool PlayerInDetectZone => memoryState.PlayerInDetectZone;

    [Header("Aggression Memory")]
    public bool WasRecentlyAttacked => memoryState.WasRecentlyAttacked;
    public Vector3 LastAttackPosition => memoryState.LastAttackPosition;
    public bool HasLastAttackPosition => memoryState.HasLastAttackPosition;
    public bool IsConnectedToMachine => memoryState.IsConnectedToMachine;
    public bool IsDead => memoryState.IsDead;
    public RoomWaypoint LastVisitedPoint => memoryState.LastVisitedPoint;
    public MachineType? DesiredMachineType => memoryState.DesiredMachineType;
    public BaseMachine PendingReactivationMachine => memoryState.PendingReactivationMachine;
    public Dictionary<RoomWaypoint, bool> AllAvailableWaypoints => memoryState.AllAvailableWaypoints;
    public CollectorMissionFacts Collector => memoryState.Snapshot.Collector;
    public event Action<MemoryChangeEvent> OnMemoryChanged;
    public RobotMemorySnapshotNew Snapshot => memoryState.Snapshot;

    private void Awake()
    {
        memoryState.OnChanged -= HandleStateChanged;
        memoryState.OnChanged += HandleStateChanged;
    }
    private void OnDestroy()
    {
        memoryState.OnChanged -= HandleStateChanged;
    }

    private void HandleStateChanged(MemoryChangeEvent e)
    {
        OnMemoryChanged?.Invoke(e); // Brain listens here
        RobotNewTrace.Log(
            this,
            eventSource: "MemoryNew.OnChanged",
            memoryDelta: e.Type.ToString(),
            brainOptions: BrainOption.None,
            plannedTask: null,
            heartCurrentTask: null,
            taskSignal: "none");
    }

    public void InitializeWaypointAvailability(IEnumerable<RoomWaypoint> waypoints)
    {
        memoryState.ReplaceWaypointAvailability(waypoints);
    }

    public void SetMachineWaypointAvailability(BaseMachine machine, bool isAvailable)
    {
        if (machine == null)
            return;

        var waypoint = MachineWaypointResolver.Resolve(machine);
        if (waypoint == null)
            return;

        memoryState.SetRoomWaypointAvailability(waypoint, isAvailable);
    }

    public void NotifyReactivationCompleted(BaseMachine machine, MachineType? nextDesiredMachineType)
    {
        if (machine == null)
            return;

        var waypoint = MachineWaypointResolver.Resolve(machine);
        bool connectedToReactivatedMachine = machine.IsOn && !nextDesiredMachineType.HasValue;
        Debug.Log(
            $"[RobotMemoryNew] Reactivation completed machine={machine.name} nextDesired={(nextDesiredMachineType.HasValue ? nextDesiredMachineType.Value.ToString() : "none")} connectedToReactivatedMachine={connectedToReactivatedMachine}",
            this);
        memoryState.NotifyReactivationCompleted(waypoint, nextDesiredMachineType, connectedToReactivatedMachine);
    }

    /// <summary>
    /// Remembers the powered-off machine this guard must reactivate after interruptions.
    /// </summary>
    public void AssignReactivationMachine(BaseMachine machine) => memoryState.AssignReactivationMachine(machine);

    public void SetLastVisitedPoint(RoomWaypoint point) => memoryState.SetLastVisitedPoint(point);

    /// <summary>
    /// Updates the last known player position.
    /// </summary>
    /// <param name="playerPosition">Detected player position.</param>
    public void RememberPlayerPosition(Vector3 playerPosition) => memoryState.RememberPlayerPosition(playerPosition);

    /// <summary>
    /// Updates the currently detected player target reference and position.
    /// </summary>
    /// <param name="playerTransform">Detected player transform.</param>
    public void RememberPlayerTransform(Transform playerTransform) => memoryState.RememberPlayerTransform(playerTransform);

    /// <summary>
    /// Updates the waypoint currently nearest to the player for navigation-based chasing.
    /// </summary>
    /// <param name="playerWaypoint">Nearest waypoint to the player.</param>
    /// <param name="playerPosition">Current player position.</param>
    public void RememberPlayerWaypoint(RoomWaypoint playerWaypoint, Vector3 playerPosition) =>
        memoryState.RememberPlayerWaypoint(playerWaypoint, playerPosition);

    /// <summary>
    /// Clears the memory of the player's position.
    /// </summary>
    public void ClearPlayerPosition() => memoryState.ClearPlayerPosition();

    /// <summary>
    /// Records whether the player is currently within the attack zone.
    /// </summary>
    /// <param name="inZone">True if the player is in range.</param>
    public void SetPlayerInAttackZone(bool inZone) => memoryState.SetPlayerInAttackZone(inZone);


    /// <summary>
    /// Records whether the player is currently within the detection zone.
    /// </summary>
    /// <param name="inZone">True if the player is in range.</param>
    public void SetPlayerInDetectZone(bool inZone) => memoryState.SetPlayerInDetectZone(inZone);

    /// <summary>Remembers the player's morality as this robot saw it (each robot keeps its own).</summary>
    public void RememberPlayerMorality(float morality) => memoryState.RememberPlayerMorality(morality);

    /// <summary>
    /// Backward-compatible alias for older code paths.
    /// </summary>
    public void SetCanSeePlayer(bool canSeePlayer)
    {
        SetPlayerInDetectZone(canSeePlayer);
        if (!canSeePlayer && !PlayerInAttackZone)
            ClearPlayerPosition();
    }


    /// <summary>
    /// Records that the enemy has just been attacked.
    /// </summary>
    public void RegisterAttack() => memoryState.RegisterAttack();

    /// <summary>
    /// Records that the enemy has just been attacked from a known position.
    /// </summary>
    /// <param name="attackerPosition">World position of the attacker.</param>
    public void RegisterAttack(Vector3 attackerPosition) => memoryState.RegisterAttack(attackerPosition);

    /// <summary>
    /// Resets the aggression state after a certain period.
    /// </summary>
    public void ResetAttackMemory() => memoryState.ResetAttackMemory();

    public void SetRoomWaypointAvailability(RoomWaypoint point, bool isAvailable) => memoryState.SetRoomWaypointAvailability(point, isAvailable);

    public void ChangeConnectionToMachine(bool isConnected) => memoryState.ChangeConnectionToMachine(isConnected);

    public void SetDead(bool isDead) => memoryState.SetDead(isDead);

    public void NotifyMachineSlotAttached(RoomWaypoint point) => memoryState.NotifyMachineSlotAttached(point);

    public void NotifyMachineSlotReleased() => memoryState.NotifyMachineSlotReleased();

    public void NotifyMachineSlotReleasedTransient() => memoryState.NotifyMachineSlotReleasedTransient();

    public void NotifyMachineSlotReleasedFinal() => memoryState.NotifyMachineSlotReleasedFinal();

    public void SetDesiredMachineType(MachineType? machineType) => memoryState.SetDesiredMachineType(machineType);

    /// <summary>
    /// Atomically installs a claimed Collector mission and clears prior mission progress.
    /// </summary>
    public bool TryAssignCollectorMission(CollectorMissionAssignment assignment) =>
        memoryState.TryAssignCollectorMission(assignment);

    /// <summary>
    /// Applies one discrete observation emitted by the Collector body.
    /// </summary>
    public bool TryApplyCollectorObservation(CollectorBodyObservation observation) =>
        memoryState.TryApplyCollectorObservation(observation);

    /// <summary>
    /// Remembers this Worker's source, garage, and rest route before local cube acquisition.
    /// </summary>
    public bool TryAssignWorkerCollectorMission(WorkerCollectorMissionAssignment assignment) =>
        memoryState.TryAssignWorkerCollectorMission(assignment);

    /// <summary>
    /// Remembers the cube observed and claimed after reaching the assigned source.
    /// </summary>
    public bool TryAcquireWorkerCollectorTarget(
        WorkerCollectorMissionAssignment sourceAssignment,
        WorkerCollectorMissionAssignment claimedAssignment) =>
        memoryState.TryAcquireWorkerCollectorTarget(sourceAssignment, claimedAssignment);

    /// <summary>
    /// Resets collection progress while keeping the same remembered source and garage.
    /// </summary>
    public bool TryResetWorkerCollectorMission(
        WorkerCollectorMissionAssignment assignment, bool sourceApproachReached = false) =>
        memoryState.TryResetWorkerCollectorMission(assignment, sourceApproachReached);

    /// <summary>
    /// Applies a physical Worker Collector observation.
    /// </summary>
    public bool TryApplyWorkerCollectorObservation(WorkerCollectorBodyObservation observation) =>
        memoryState.TryApplyWorkerCollectorObservation(observation);

    /// <summary>Moves this collector into the synchronized rest phase for its Garage team.</summary>
    public bool TryStartWorkerCollectorTeamRest(WorkerCollectorMissionAssignment assignment) =>
        memoryState.TryStartWorkerCollectorTeamRest(assignment);

    /// <summary>Replaces only the Rest destination while preserving the active collector route.</summary>
    public bool TryReplaceWorkerCollectorRest(
        WorkerCollectorMissionAssignment current,
        WorkerCollectorMissionAssignment replacement) =>
        memoryState.TryReplaceWorkerCollectorRest(current, replacement);

    /// <summary>
    /// Clears a matching Worker Collector mission.
    /// </summary>
    public bool TryClearWorkerCollectorMission(WorkerCollectorMissionAssignment assignment) =>
        memoryState.TryClearWorkerCollectorMission(assignment);

    /// <summary>
    /// Records whether the owning machine currently grants dock access.
    /// </summary>
    public bool TrySetCollectorDockAccess(CollectorMissionAssignment assignment, bool granted) =>
        memoryState.TrySetCollectorDockAccess(assignment, granted);

    /// <summary>
    /// Confirms that the current Collector reached a valid success or abort intake.
    /// </summary>
    public bool TryConfirmCollectorIntake(CollectorMissionAssignment assignment) =>
        memoryState.TryConfirmCollectorIntake(assignment);

    /// <summary>
    /// Marks the matching target unavailable without mutating the target object.
    /// </summary>
    public bool TryInvalidateCollectorTarget(CollectorMissionAssignment assignment) =>
        memoryState.TryInvalidateCollectorTarget(assignment);

    /// <summary>
    /// Marks the matching Collector mission as externally cancelled.
    /// </summary>
    public bool TryCancelCollectorMission(CollectorMissionAssignment assignment) =>
        memoryState.TryCancelCollectorMission(assignment);

    /// <summary>
    /// Clears only the matching Collector mission.
    /// </summary>
    public bool TryClearCollectorMission(CollectorMissionAssignment assignment, bool notify) =>
        memoryState.TryClearCollectorMission(assignment, notify);

    /// <summary>
    /// Clears every remembered fact. Pool cleanup can suppress the change event.
    /// </summary>
    public void ResetAll(bool notify = true) => memoryState.ResetAll(notify);

}
