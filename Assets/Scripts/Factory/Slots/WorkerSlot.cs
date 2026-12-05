using System.Collections.Generic;
using UnityEngine;

public class WorkerSlot : MonoBehaviour
{
    [SerializeField] private BaseMachine machine;
    [SerializeField] private RoomWaypoint machineWaypoint;
    [SerializeField] private bool logSlotDecisions = false;
    [SerializeField] private bool logIgnoredTasks = false;
    [Tooltip("Seconds between two checks of the robots standing in the slot (one worker per slot).")]
    [SerializeField, Min(0.05f)] private float occupancyCheckInterval = 0.25f;

    private readonly Dictionary<int, int> colliderPresenceCount = new Dictionary<int, int>();
    private readonly Dictionary<int, RobotBrainNew> robotsInside = new Dictionary<int, RobotBrainNew>();
    private readonly List<RobotBrainNew> robotsInsideBuffer = new List<RobotBrainNew>();
    private RoomWaypoint cachedMachineWaypoint;
    private string cachedMachineWaypointSource = "none";
    private float cachedMachineWaypointDistance = -1f;
    private Collider2D slotCollider;
    private float nextOccupancyCheckTime;

    private void OnDisable()
    {
        colliderPresenceCount.Clear();
        robotsInside.Clear();
    }

    private void Update()
    {
        if (robotsInside.Count == 0 || Time.time < nextOccupancyCheckTime)
            return;

        nextOccupancyCheckTime = Time.time + occupancyCheckInterval;
        CheckRobotsInside();
    }

    /// <summary>
    /// Enforces one worker per slot for every robot standing in it. A worker that reached the
    /// slot (so its task became WorkAtMachine) without being the machine's worker is sent to
    /// another machine; it is attached instead when the machine is free. Runs on a timer
    /// because trigger stay callbacks stop while the robot's body sleeps.
    /// </summary>
    public void CheckRobotsInside()
    {
        robotsInsideBuffer.Clear();
        robotsInsideBuffer.AddRange(robotsInside.Values);
        foreach (RobotBrainNew brain in robotsInsideBuffer)
        {
            if (brain == null || !brain.gameObject.activeInHierarchy)
                continue;

            if (TrySendAwayUnassignedWorker(brain))
                continue;

            if (machine is FactoryMachine factoryMachine
                && factoryMachine.IsOn
                && factoryMachine.CurrentWorker == null
                && IsUnassignedWorkerAtThisSlot(brain, out _))
            {
                TryAttachOrReplace(brain);
            }
        }
    }

    private void OnTriggerEnter2D(Collider2D collision)
    {
        var brain = collision.GetComponentInParent<RobotBrainNew>();
        if (brain == null)
            return;

        var heart = brain.Heart;
        if (!TryTrackEnter(brain, heart))
            return;

        if (TryHandleAssignedWorkerReturned(brain))
            return;

        if (heart == null || heart.Role != RobotRole.Worker)
        {
            RobotEcosystemProbe.RecordSlotDecision(this, "WorkerSlot", "ignored_role", brain, machine, heart != null ? heart.CurrentTask : null);
            if (logSlotDecisions)
                Debug.Log($"[WorkerSlot] Ignored {brain.name} role={heart?.Role}", this);
            return;
        }

        bool incomingTargetsThisSlot = IsIncomingWorkerTargetingThisSlot(brain);
        if (!incomingTargetsThisSlot)
        {
            RobotEcosystemProbe.RecordSlotDecision(this, "WorkerSlot", "rejected_task", brain, machine, heart.CurrentTask);
            if (logSlotDecisions && logIgnoredTasks)
                Debug.Log($"[WorkerSlot] Ignored {brain.name} task={(heart.CurrentTask != null ? heart.CurrentTask.Type.ToString() : "None")}", this);
            return;
        }

        if (machine == null)
            return;

        if (!machine.IsOn)
        {
            HandlePoweredOffMachineArrival(brain, heart.CurrentTask);
            return;
        }

        RobotEcosystemProbe.RecordSlotDecision(this, "WorkerSlot", "attach_requested", brain, machine, heart.CurrentTask);

        if (TryAttachOrReplace(brain))
            return;

        if (logSlotDecisions)
            Debug.Log($"[WorkerSlot] Attach rejected {brain.name} machine={machine.name}", this);
    }

    private void OnTriggerStay2D(Collider2D collision)
    {
        var brain = collision.GetComponentInParent<RobotBrainNew>();
        if (brain == null || brain.Heart == null || brain.Heart.Role != RobotRole.Worker)
            return;

        if (TrySendAwayUnassignedWorker(brain))
            return;

        if (machine == null || !machine.IsOn || machine.IsOccupied)
            return;

        if (!IsIncomingWorkerTargetingThisSlot(brain))
            return;

        RobotEcosystemProbe.RecordSlotDecision(
            this,
            "WorkerSlot",
            "attach_retried_while_inside",
            brain,
            machine,
            brain.Heart.CurrentTask);
        TryAttachOrReplace(brain);
    }

    private void OnTriggerExit2D(Collider2D collision)
    {
        var brain = collision.GetComponentInParent<RobotBrainNew>();
        if (brain == null)
            return;

        if (!TryTrackExit(brain))
            return;

        if (machine == null)
            return;

        RobotEcosystemProbe.RecordSlotDecision(
            this,
            "WorkerSlot",
            "exit_tracked",
            brain,
            machine,
            brain.Heart != null ? brain.Heart.CurrentTask : null);

        HandleAssignedWorkerLeft(brain);
    }

    /// <summary>
    /// The assigned worker left the slot while still working here: pause the machine and
    /// send the worker back.
    /// </summary>
    private void HandleAssignedWorkerLeft(RobotBrainNew brain)
    {
        if (!(machine is FactoryMachine factoryMachine) || !ReferenceEquals(factoryMachine.CurrentWorker, brain))
            return;

        // Pool release or scene teardown also fire exits: ignore those. The brain component itself
        // is disabled while the worker is grabbed, so check the object, not the component.
        if (!isActiveAndEnabled || !brain.gameObject.activeInHierarchy)
            return;

        if (!factoryMachine.NotifyWorkerLeftSlot(brain))
            return;

        RobotEcosystemProbe.RecordSlotDecision(this, "WorkerSlot", "assigned_worker_left_slot", brain, machine, brain.Heart != null ? brain.Heart.CurrentTask : null);

        WorkerSlotReturn slotReturn = brain.GetComponent<WorkerSlotReturn>();
        if (slotReturn == null)
            slotReturn = brain.gameObject.AddComponent<WorkerSlotReturn>();
        slotReturn.BeginReturn(factoryMachine, ResolveMachineWaypoint(), ResolveSlotCenter());
    }

    /// <summary>
    /// The assigned worker came back into the slot: resume the machine and its work animation.
    /// </summary>
    private bool TryHandleAssignedWorkerReturned(RobotBrainNew brain)
    {
        if (!(machine is FactoryMachine factoryMachine) || !ReferenceEquals(factoryMachine.CurrentWorker, brain))
            return false;

        if (factoryMachine.NotifyWorkerReturnedToSlot(brain))
            RobotEcosystemProbe.RecordSlotDecision(this, "WorkerSlot", "assigned_worker_returned", brain, machine, brain.Heart != null ? brain.Heart.CurrentTask : null);

        WorkerSlotReturn slotReturn = brain.GetComponent<WorkerSlotReturn>();
        if (slotReturn != null)
            slotReturn.EndReturn(stopBody: true);
        return true;
    }

    private Vector3 ResolveSlotCenter()
    {
        if (slotCollider == null)
            slotCollider = GetComponent<Collider2D>();
        return slotCollider != null ? slotCollider.bounds.center : transform.position;
    }

    private bool TryAttachOrReplace(RobotBrainNew incoming)
    {
        if (machine is FactoryMachine factoryMachine)
        {
            if (factoryMachine.CurrentWorker == null)
                return factoryMachine.TryAttachWorker(incoming, "enter_attach");
            if (ReferenceEquals(factoryMachine.CurrentWorker, incoming))
                return true;
            HandleOccupiedWorkMachineArrival(incoming);
            return false;
        }

        if (machine is RestingMachine restingMachine)
        {
            if (restingMachine.CurrentWorker == null)
                return restingMachine.TryAttachWorker(incoming, "enter_attach");
            if (ReferenceEquals(restingMachine.CurrentWorker, incoming))
                return true;
            // Rest is short-lived and exclusive. The trigger keeps this robot
            // queued and OnTriggerStay2D retries after the current rest ends.
            return false;
        }

        return machine.TryAttachWorker(incoming, "enter_attach");
    }

    /// <summary>
    /// A worker standing in the slot with a work task for this machine, that the machine did not
    /// attach. Reaching the work waypoint completes GoToMachine and connects the worker in Memory
    /// even when the slot rejected it, so it would work next to the real one.
    /// </summary>
    private bool IsUnassignedWorkerAtThisSlot(RobotBrainNew brain, out RobotTask task)
    {
        task = null;
        if (!(machine is FactoryMachine factoryMachine))
            return false;
        if (brain == null || brain.Heart == null || brain.Heart.Role != RobotRole.Worker || brain.Memory == null)
            return false;
        if (ReferenceEquals(factoryMachine.CurrentWorker, brain))
            return false;

        task = brain.Heart.CurrentTask;
        return task != null
            && task.Type == RobotTaskType.WorkAtMachine
            && IsWorkAtMachineTaskTargetingThisMachine(task, brain);
    }

    /// <summary>
    /// Sends away a worker that works here without owning the slot: the machine is off, or it
    /// already has another worker (possibly away from the slot for a moment).
    /// </summary>
    private bool TrySendAwayUnassignedWorker(RobotBrainNew brain)
    {
        if (!IsUnassignedWorkerAtThisSlot(brain, out RobotTask task))
            return false;

        if (!machine.IsOn)
        {
            HandlePoweredOffMachineArrival(brain, task);
            return true;
        }

        if (!(machine is FactoryMachine factoryMachine) || factoryMachine.CurrentWorker == null)
            return false;

        RobotEcosystemProbe.RecordSlotDecision(this, "WorkerSlot", "rejected_second_worker", brain, machine, task);
        if (logSlotDecisions)
            Debug.Log($"[WorkerSlot] {brain.name} sent away: {machine.name} already has {factoryMachine.CurrentWorker.name}", this);
        HandleOccupiedWorkMachineArrival(brain);
        return true;
    }

    private void HandleOccupiedWorkMachineArrival(RobotBrainNew incoming)
    {
        if (incoming == null || incoming.Memory == null || machine == null)
            return;

        RoomWaypoint machinePoint = ResolveMachineWaypoint();
        if (machinePoint != null)
            incoming.Memory.SetRoomWaypointAvailability(machinePoint, false);
        else
            incoming.Memory.SetMachineWaypointAvailability(machine, false);

        incoming.Memory.ChangeConnectionToMachine(false);
        incoming.Memory.SetDesiredMachineType(MachineType.WorkStation);
        RobotEcosystemProbe.RecordSlotDecision(
            this,
            "WorkerSlot",
            "rejected_occupied_replan",
            incoming,
            machine,
            incoming.Heart != null ? incoming.Heart.CurrentTask : null);
    }

    private void HandlePoweredOffMachineArrival(RobotBrainNew brain, RobotTask currentTask)
    {
        RecordTargetingDecision(brain, currentTask, "rejected_machine_off_replan");

        if (brain != null && brain.Memory != null)
        {
            RoomWaypoint machinePoint = ResolveMachineWaypoint();
            if (machinePoint != null)
                brain.Memory.SetRoomWaypointAvailability(machinePoint, false);
            else
                brain.Memory.SetMachineWaypointAvailability(machine, false);
            brain.Memory.ChangeConnectionToMachine(false);
            brain.Memory.SetDesiredMachineType(machine.Type);
            RobotEcosystemProbe.RecordBrainCall(
                brain,
                "WorkerSlot.HandlePoweredOffMachineArrival",
                "machine=" + machine.name
                + " localObservation=True"
                + " memoryUpdated=True"
                + " taskBlocked=False"
                + " currentTask=" + (currentTask != null ? currentTask.Type.ToString() : "None"));
        }
    }

    private bool TryTrackEnter(RobotBrainNew brain, RobotHeartNew heart)
    {
        int id = brain.GetInstanceID();
        if (colliderPresenceCount.TryGetValue(id, out int count))
        {
            colliderPresenceCount[id] = count + 1;
            RobotEcosystemProbe.RecordSlotDecision(this, "WorkerSlot", "attach_ignored_duplicate", brain, machine, heart != null ? heart.CurrentTask : null);
            return false;
        }

        colliderPresenceCount[id] = 1;
        robotsInside[id] = brain;
        return true;
    }

    private bool TryTrackExit(RobotBrainNew brain)
    {
        int id = brain.GetInstanceID();
        if (!colliderPresenceCount.TryGetValue(id, out int count))
            return false;

        count--;
        if (count > 0)
        {
            colliderPresenceCount[id] = count;
            return false;
        }

        colliderPresenceCount.Remove(id);
        robotsInside.Remove(id);
        return true;
    }

    private bool IsIncomingWorkerTargetingThisSlot(RobotBrainNew brain)
    {
        if (brain == null || machine == null || brain.Heart == null)
            return false;

        RobotTask currentTask = brain.Heart.CurrentTask;
        if (currentTask == null)
            return false;

        if (currentTask.Type == RobotTaskType.WorkAtMachine)
        {
            if (IsWorkAtMachineTaskTargetingThisMachine(currentTask, brain))
            {
                RecordTargetingDecision(brain, currentTask, "accepted_work_at_machine_exact");
                return true;
            }

            RecordTargetingDecision(brain, currentTask, "rejected_work_at_machine_not_this_slot");
            return false;
        }

        if (currentTask.Type != RobotTaskType.GoToMachine)
            return false;

        if (IsGoToMachineTaskTargetingThisMachine(currentTask, brain))
        {
            RecordTargetingDecision(brain, currentTask, "accepted_exact_go_to_machine");
            return true;
        }

        // Fallback when destination payload is temporarily missing: keep legacy type match.
        bool wouldAcceptByDesiredType = brain.Memory != null
            && brain.Memory.DesiredMachineType.HasValue
            && brain.Memory.DesiredMachineType.Value == machine.Type;

        if (wouldAcceptByDesiredType)
            RecordTargetingDecision(brain, currentTask, "rejected_desired_type_fallback_removed");

        return false;
    }

    private bool IsGoToMachineTaskTargetingThisMachine(RobotTask task, RobotBrainNew brain)
    {
        if (task == null || machine == null)
            return false;

        RoomWaypoint targetWaypoint = task.Payload as RoomWaypoint;
        if (targetWaypoint == null && brain != null && brain.Body != null)
            targetWaypoint = brain.Body.CurrentTarget;
        if (targetWaypoint == null)
            return false;

        RoomWaypoint thisMachineWaypoint = ResolveMachineWaypoint();
        return thisMachineWaypoint != null && ReferenceEquals(targetWaypoint, thisMachineWaypoint);
    }

    private bool IsWorkAtMachineTaskTargetingThisMachine(RobotTask task, RobotBrainNew brain)
    {
        if (task == null || machine == null)
            return false;

        RoomWaypoint thisMachineWaypoint = ResolveMachineWaypoint();
        if (thisMachineWaypoint == null)
            return false;

        RoomWaypoint taskWaypoint = task.Payload as RoomWaypoint;
        if (ReferenceEquals(taskWaypoint, thisMachineWaypoint))
            return true;

        RoomWaypoint lastVisited = brain != null && brain.Memory != null ? brain.Memory.LastVisitedPoint : null;
        return ReferenceEquals(lastVisited, thisMachineWaypoint);
    }

    private void RecordTargetingDecision(RobotBrainNew brain, RobotTask currentTask, string outcome)
    {
        RoomWaypoint taskWaypoint = currentTask != null ? currentTask.Payload as RoomWaypoint : null;
        RoomWaypoint bodyTarget = brain != null && brain.Body != null ? brain.Body.CurrentTarget : null;
        RoomWaypoint memoryLastVisited = brain != null && brain.Memory != null ? brain.Memory.LastVisitedPoint : null;
        RoomWaypoint resolvedMachineWaypoint = ResolveMachineWaypoint();
        MachineType? desiredType = brain != null && brain.Memory != null
            ? brain.Memory.DesiredMachineType
            : null;

        string detail =
            "taskPayload=" + DescribeWaypoint(taskWaypoint)
            + " bodyTarget=" + DescribeWaypoint(bodyTarget)
            + " lastVisited=" + DescribeWaypoint(memoryLastVisited)
            + " desiredType=" + (desiredType.HasValue ? desiredType.Value.ToString() : "none")
            + " machineType=" + (machine != null ? machine.Type.ToString() : "none")
            + " machineWaypoint=" + DescribeWaypoint(resolvedMachineWaypoint)
            + " machineWaypointSource=" + cachedMachineWaypointSource
            + " machineWaypointDistance=" + cachedMachineWaypointDistance.ToString("F2")
            + " payloadMatchesMachine=" + WaypointsMatch(taskWaypoint, resolvedMachineWaypoint)
            + " bodyTargetMatchesMachine=" + WaypointsMatch(bodyTarget, resolvedMachineWaypoint)
            + " lastVisitedMatchesMachine=" + WaypointsMatch(memoryLastVisited, resolvedMachineWaypoint);

        RobotEcosystemProbe.RecordSlotDecisionDetail(
            this,
            "WorkerSlot",
            outcome,
            brain,
            machine,
            currentTask,
            detail);
    }

    private RoomWaypoint ResolveMachineWaypoint()
    {
        if (machineWaypoint != null)
        {
            cachedMachineWaypointSource = "serialized";
            cachedMachineWaypointDistance = machine != null ? Vector2.Distance(machine.transform.position, machineWaypoint.WorldPos) : -1f;
            return machineWaypoint;
        }

        if (cachedMachineWaypoint != null)
            return cachedMachineWaypoint;

        if (machine == null)
            return null;

        cachedMachineWaypoint = machine.GetComponent<RoomWaypoint>() ?? machine.GetComponentInParent<RoomWaypoint>();
        if (cachedMachineWaypoint != null)
        {
            cachedMachineWaypointSource = "component";
            cachedMachineWaypointDistance = Vector2.Distance(machine.transform.position, cachedMachineWaypoint.WorldPos);
            return cachedMachineWaypoint;
        }

        WaypointType? targetType = MachineWaypointResolver.MapMachineTypeToWaypointType(machine.Type);
        if (!targetType.HasValue)
            return null;

        RoomWaypoint best = FindClosestMachineWaypoint(targetType.Value, out float bestDistance);

        cachedMachineWaypoint = best;
        cachedMachineWaypointSource = best != null ? "nearest_" + targetType.Value : "none";
        cachedMachineWaypointDistance = best != null ? bestDistance : -1f;
        return cachedMachineWaypoint;
    }

    private RoomWaypoint FindClosestMachineWaypoint(WaypointType targetType, out float bestDistance)
    {
        bestDistance = float.MaxValue;
        RoomWaypoint best = null;
        if (machine == null || machine.WaypointService == null)
            return null;

        var waypoints = machine.WaypointService.GetAllWaypoints();
        foreach (var waypoint in waypoints)
        {
            if (waypoint == null || waypoint.type != targetType)
                continue;

            float distance = Vector2.Distance(machine.transform.position, waypoint.WorldPos);
            if (distance < bestDistance)
            {
                best = waypoint;
                bestDistance = distance;
            }
        }

        return best;
    }

    private static bool WaypointsMatch(RoomWaypoint left, RoomWaypoint right)
    {
        return left != null && right != null && ReferenceEquals(left, right);
    }

    private static string DescribeWaypoint(RoomWaypoint waypoint)
    {
        if (waypoint == null)
            return "none";

        return waypoint.type + "@" + waypoint.WorldPos.ToString("F2");
    }

}
