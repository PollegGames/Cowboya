using UnityEngine;

/// <summary>
/// Added at runtime to a worker by its <see cref="WorkerSlot"/>. When the worker is moved out of
/// the slot while still assigned to the machine (grabbed, thrown, pushed...), this walks it back
/// into the slot. The machine stays paused until the slot reports the worker inside again.
/// </summary>
[DisallowMultipleComponent]
public sealed class WorkerSlotReturn : MonoBehaviour
{
    [SerializeField, Min(0f), Tooltip("Seconds to wait after a release before walking back (lets the ragdoll settle).")]
    private float settleDelay = 0.6f;
    [SerializeField, Min(0.1f), Tooltip("Seconds between two path requests while walking back.")]
    private float repathInterval = 1f;
    [SerializeField, Tooltip("Horizontal/vertical tolerance around the slot center for the final approach.")]
    private Vector2 arrivalTolerance = new Vector2(0.25f, 2f);
    [SerializeField, Min(0f), Tooltip("Gives the machine back after this many seconds away (0 = never).")]
    private float releaseAfterSeconds = 30f;

    private RobotBrainNew brain;
    private RobotHeartNew heart;
    private RobotBodyController body;
    private RobotStateController stateController;
    private EnemyGrabbable grabbable;

    private FactoryMachine machine;
    private RoomWaypoint machineWaypoint;
    private Vector3 slotCenter;
    private bool isAwayFromSlot;
    private float awaySince;
    private float settledAt;
    private float nextPathTime;
    private bool wasGrabbed;

    /// <summary>True while the worker is assigned to a machine but outside its slot.</summary>
    public bool IsAwayFromSlot => isAwayFromSlot;

    /// <summary>Machine the worker is walking back to, if any.</summary>
    public FactoryMachine Machine => machine;

    private void Awake()
    {
        ResolveReferences();
    }

    /// <summary>
    /// Starts walking the worker back to <paramref name="slotPosition"/>.
    /// </summary>
    public void BeginReturn(FactoryMachine targetMachine, RoomWaypoint waypoint, Vector3 slotPosition)
    {
        ResolveReferences();
        machine = targetMachine;
        machineWaypoint = waypoint;
        slotCenter = slotPosition;
        isAwayFromSlot = targetMachine != null;
        awaySince = Time.time;
        settledAt = Time.time + settleDelay;
        nextPathTime = 0f;
        wasGrabbed = false;
    }

    /// <summary>
    /// Stops the walk back (worker inside the slot again, or no longer owned by the machine).
    /// </summary>
    public void EndReturn(bool stopBody)
    {
        bool wasAway = isAwayFromSlot;
        isAwayFromSlot = false;
        machine = null;
        machineWaypoint = null;
        if (wasAway && stopBody && body != null)
            body.StopMovement();
    }

    /// <summary>
    /// Whether the worker should be steered back right now. Pure rule, shared with tests.
    /// </summary>
    public static bool ShouldSteerBack(
        bool isAway,
        bool machineOwnsWorker,
        bool isGrabbed,
        bool isAlive,
        bool isWorkTask,
        bool settled)
    {
        return isAway && machineOwnsWorker && !isGrabbed && isAlive && isWorkTask && settled;
    }

    private void Update()
    {
        if (!isAwayFromSlot)
            return;

        if (machine == null || !machine.IsOn || !ReferenceEquals(machine.CurrentWorker, brain))
        {
            // Machine turned off or worker released: the normal brain flow takes over.
            EndReturn(stopBody: false);
            return;
        }

        bool grabbed = grabbable != null && grabbable.IsGrabbed;
        if (grabbed)
        {
            wasGrabbed = true;
            return;
        }

        if (wasGrabbed)
        {
            // Just released: wait for the body to settle, then ask for a fresh path.
            wasGrabbed = false;
            settledAt = Time.time + settleDelay;
            nextPathTime = 0f;
        }

        if (releaseAfterSeconds > 0f && Time.time - awaySince >= releaseAfterSeconds)
        {
            Debug.Log($"[WorkerSlotReturn] Worker {name} could not get back to {machine.name}, releasing it.", this);
            FactoryMachine owner = machine;
            EndReturn(stopBody: true);
            owner.TryReleaseWorker(brain, "slot_return_timeout");
            return;
        }

        bool steer = ShouldSteerBack(
            isAway: true,
            machineOwnsWorker: true,
            isGrabbed: false,
            isAlive: stateController == null || stateController.CurrentState == RobotState.Alive,
            isWorkTask: IsWorkTask(),
            settled: Time.time >= settledAt && body != null && body.isActiveAndEnabled);
        if (!steer || Time.time < nextPathTime)
            return;

        nextPathTime = Time.time + repathInterval;
        if (body.HasActivePath && !body.HasArrivedAtDestination())
            return;

        RoomWaypoint target = machineWaypoint != null ? machineWaypoint : body.GetClosestWaypoint();
        if (target == null)
        {
            body.SetDestination(slotCenter, includeUnavailable: true);
            return;
        }

        body.SetDestination(target, slotCenter, arrivalTolerance, includeUnavailable: true);
    }

    private bool IsWorkTask()
    {
        RobotTask task = heart != null ? heart.CurrentTask : null;
        return task == null || task.Type == RobotTaskType.WorkAtMachine;
    }

    private void ResolveReferences()
    {
        if (brain == null)
            brain = GetComponent<RobotBrainNew>();
        if (heart == null)
            heart = GetComponent<RobotHeartNew>();
        if (body == null)
            body = GetComponent<RobotBodyController>();
        if (stateController == null)
            stateController = GetComponent<RobotStateController>();
        if (grabbable == null)
            grabbable = GetComponent<EnemyGrabbable>();

        WorkerWorkAnimationController workAnimation = GetComponent<WorkerWorkAnimationController>();
        if (workAnimation != null)
            workAnimation.BindSlotReturn(this);
    }
}
