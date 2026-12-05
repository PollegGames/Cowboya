using System;
using UnityEngine;

[RequireComponent(typeof(MeshRenderer))]
public sealed class FactoryMachine : BaseMachine
{
    [Header("Visuals")]
    [SerializeField] private Material materialOn;
    [SerializeField] private Material materialOff;

    [Header("Conveyor Settings")]
    [SerializeField] private CubeConveyorController cubeConveyorController;
    [SerializeField] private FactoryAlarmStatus factoryAlarmStatus;
    [Min(0f)]
    [SerializeField] private float spawnCooldown = 1f;

    private MeshRenderer meshRenderer;
    private float lastSpawnTime = -Mathf.Infinity;
    private bool cubeActive;
    private RobotBrainNew currentWorker;
    private RobotStateController currentWorkerState;
    private bool workerInSlot;

    private const string SpawnMethodName = nameof(SpawnCubeIfPossible);

    public bool HasWorker => currentWorker != null;
    public RobotBrainNew CurrentWorker => currentWorker;

    /// <summary>True while the attached worker is physically inside its work slot.</summary>
    public bool IsWorkerInSlot => currentWorker != null && workerInSlot;

    /// <summary>True when the machine is on and owns a worker that was moved out of its slot.</summary>
    public bool IsPausedForAbsentWorker => isOn && currentWorker != null && !workerInSlot;

    /// <summary>Raised when the attached worker leaves (false) or comes back to (true) its slot.</summary>
    public event Action<FactoryMachine, bool> OnWorkerSlotPresenceChanged;

    protected override void Awake()
    {
        base.Awake();

        meshRenderer = GetComponent<MeshRenderer>();
        ResolveCubeConveyorController();
        ApplyMaterial();
        SubscribeCoreEvents();
        SubscribeConveyorEvents();
    }

    private void OnEnable() => SubscribeAlarmEvents();

    private void OnDisable()
    {
        UnsubscribeAlarmEvents();
        HaltConveyor();
    }

    private void OnDestroy()
    {
        UnsubscribeAlarmEvents();
        UnsubscribeCoreEvents();
        UnsubscribeConveyorEvents();
        UnsubscribeFromWorkerState();
    }

    public override void PowerOn()
    {
        base.PowerOn();
        ApplyMaterial();

        RefreshProduction();
    }

    public override void PowerOff()
    {
        if (!isOn) return;

        var releasedWorker = currentWorker;
        Debug.Log(
            $"[FactoryMachine] PowerOff begin machine={name} worker={(releasedWorker != null ? releasedWorker.name : "none")} occupied={isOccupied}",
            this);

        base.PowerOff();

        if (isOccupied)
            ReleaseRobot();

        if (releasedWorker != null)
            NotifyWorkerReleased(releasedWorker, this, "power_off");

        ApplyMaterial();

        ResetWorkerTracking();
        HaltConveyor();
    }

    /// <summary>
    /// Called when a worker arrives at this machine.
    /// The machine only validates/updates occupancy and emits machine events.
    /// </summary>
    public override void AttachRobot(GameObject robot)
    {
        if (robot == null) return;

        var newWorker = robot.GetComponent<RobotBrainNew>();
        if (newWorker == null) return;

        if (!CanAcceptWorker(newWorker)) return;
        if (ReferenceEquals(newWorker, currentWorker)) return;

        TrackWorker(newWorker);
        base.AttachRobot(robot);

        RefreshProduction();
    }

    public override void ReleaseRobot()
    {
        if (!isOccupied && currentWorker == null)
            return;

        UnsubscribeFromWorkerState();
        base.ReleaseRobot();
        ResetWorkerTracking();
        HaltConveyor();
    }

    public void ReleaseWorker(RobotBrainNew worker)
    {
        if (worker == null) return;
        if (!ReferenceEquals(worker, currentWorker)) return;

        ReleaseRobot();
    }

    public override bool TryAttachWorker(RobotBrainNew worker, string reason)
    {
        _ = reason;
        if (worker == null || !isOn)
            return false;
        if (ReferenceEquals(currentWorker, worker))
            return false;
        if (currentWorker != null)
            return false;
        if (!CanAcceptWorker(worker))
            return false;

        AttachRobot(worker.gameObject);
        NotifyWorkerAttached(worker, this);
        return true;
    }

    public override bool TryReplaceWorker(RobotBrainNew incoming, string reason)
    {
        if (incoming == null || !isOn)
            return false;
        if (ReferenceEquals(currentWorker, incoming))
            return false;
        if (currentWorker == null)
            return TryAttachWorker(incoming, reason);

        var previous = currentWorker;
        ReplaceWorkerInPlace(incoming);
        NotifyWorkerAttached(incoming, this);
        NotifyWorkerReleased(previous, this, "replaced");
        return true;
    }

    public override bool TryReleaseWorker(RobotBrainNew worker, string reason)
    {
        if (worker == null || !ReferenceEquals(currentWorker, worker))
            return false;

        ReleaseWorker(worker);
        NotifyWorkerReleased(worker, this, reason);
        return true;
    }

    /// <summary>
    /// Called by the work slot when the attached worker is moved out of it (grabbed, pushed...).
    /// The worker stays assigned but the machine pauses until it comes back.
    /// </summary>
    public bool NotifyWorkerLeftSlot(RobotBrainNew worker)
    {
        if (worker == null || !ReferenceEquals(worker, currentWorker) || !workerInSlot)
            return false;

        workerInSlot = false;
        HaltConveyor();
        Debug.Log($"[FactoryMachine] Paused machine={name} worker={worker.name} reason=worker_left_slot", this);
        OnWorkerSlotPresenceChanged?.Invoke(this, false);
        return true;
    }

    /// <summary>
    /// Called by the work slot when the attached worker is back inside it. Resumes the machine.
    /// </summary>
    public bool NotifyWorkerReturnedToSlot(RobotBrainNew worker)
    {
        if (worker == null || !ReferenceEquals(worker, currentWorker) || workerInSlot)
            return false;

        workerInSlot = true;
        Debug.Log($"[FactoryMachine] Resumed machine={name} worker={worker.name} reason=worker_returned_to_slot", this);
        OnWorkerSlotPresenceChanged?.Invoke(this, true);
        RefreshProduction();
        return true;
    }

    public bool CanAcceptWorker(RobotBrainNew worker)
    {
        if (worker == null || !isOn)
            return false;

        if (currentWorker != null && !ReferenceEquals(currentWorker, worker))
            return false;

        return true;
    }

    private void OnValidate()
    {
        if (meshRenderer == null)
            meshRenderer = GetComponent<MeshRenderer>();
        ResolveCubeConveyorController();
        ApplyMaterial();
    }

    private void ResolveCubeConveyorController()
    {
        if (cubeConveyorController != null)
            return;

        RoomManager room = GetComponentInParent<RoomManager>(true);
        if (room != null)
            cubeConveyorController = room.GetComponentInChildren<CubeConveyorController>(true);

        if (cubeConveyorController == null)
            cubeConveyorController = GetComponentInChildren<CubeConveyorController>(true);
    }

    private void ApplyMaterial()
    {
        if (meshRenderer == null) return;
        if (materialOn == null || materialOff == null) return;

        meshRenderer.material = isOn ? materialOn : materialOff;
    }

    private void SubscribeCoreEvents()
    {
        OnPoweredOn += HandlePoweredOn;
        OnPoweredOff += HandlePoweredOff;

        OnRobotAssigned += HandleRobotAssigned;
        OnRobotFreed += HandleRobotFreed;
    }

    private void UnsubscribeCoreEvents()
    {
        OnPoweredOn -= HandlePoweredOn;
        OnPoweredOff -= HandlePoweredOff;

        OnRobotAssigned -= HandleRobotAssigned;
        OnRobotFreed -= HandleRobotFreed;
    }

    private void SubscribeConveyorEvents()
    {
        if (cubeConveyorController != null)
            cubeConveyorController.OnCubeProcessed += HandleCubeProcessed;
    }

    private void UnsubscribeConveyorEvents()
    {
        if (cubeConveyorController != null)
            cubeConveyorController.OnCubeProcessed -= HandleCubeProcessed;
    }

    private void SubscribeAlarmEvents()
    {
        if (factoryAlarmStatus != null)
            factoryAlarmStatus.OnAlarmStateChanged += HandleAlarmChanged;
    }

    private void UnsubscribeAlarmEvents()
    {
        if (factoryAlarmStatus != null)
            factoryAlarmStatus.OnAlarmStateChanged -= HandleAlarmChanged;
    }

    private void HandlePoweredOn(BaseMachine _)
    {
        ApplyMaterial();
        RefreshProduction();
    }

    private void HandlePoweredOff(BaseMachine _)
    {
        HaltConveyor();
        ResetWorkerTracking();
    }

    private void HandleAlarmChanged(AlarmState state)
    {
        if (!isOn)
        {
            HaltConveyor();
            return;
        }

        if (state == AlarmState.Wanted)
            RefreshProduction();
        else
            HaltConveyor();
    }

    private void HandleRobotAssigned(BaseMachine m)
    {
        if (!ReferenceEquals(m, this)) return;
        RefreshProduction();
    }

    private void HandleRobotFreed(BaseMachine m)
    {
        if (!ReferenceEquals(m, this)) return;
        HaltConveyor();
    }

    private void HandleCubeProcessed()
    {
        cubeActive = false;
        RefreshProduction();
    }

    private void TryScheduleSpawn()
    {
        if (!CanSpawnNow())
            return;

        var timeSinceLast = Time.time - lastSpawnTime;
        var delay = Mathf.Max(0f, spawnCooldown - timeSinceLast);
        CancelSpawn();
        Invoke(SpawnMethodName, delay);
    }

    private void SpawnCubeIfPossible()
    {
        if (!CanSpawnNow())
            return;

        cubeActive = true;
        lastSpawnTime = Time.time;
        cubeConveyorController.BeginConveyor();
    }

    private bool CanSpawnNow()
    {
        return CanRun() && !cubeActive;
    }

    /// <summary>True while the machine is allowed to produce: on, with its living worker in the slot.</summary>
    private bool CanRun()
    {
        if (!isOn) return false;
        if (!isOccupied) return false;
        if (!workerInSlot) return false;
        if (cubeConveyorController == null) return false;
        if (!HasAliveWorker()) return false;
        return true;
    }

    /// <summary>
    /// Starts or resumes production when the machine may run, otherwise stops the belt.
    /// A cube parked on the belt resumes its course instead of a new one being spawned.
    /// </summary>
    private void RefreshProduction()
    {
        if (!CanRun())
        {
            HaltConveyor();
            return;
        }

        cubeConveyorController.SetPaused(false);
        cubeActive = cubeConveyorController.HasCube;
        TryScheduleSpawn();
    }

    private void CancelSpawn() => CancelInvoke(SpawnMethodName);

    /// <summary>
    /// Stops production: cancels any pending spawn and parks the cube on the belt.
    /// The cube is never released as a loose physics cube (it used to fall off the belt at
    /// every stop, so a switched-off or paused machine left cubes on the floor).
    /// </summary>
    private void HaltConveyor()
    {
        CancelSpawn();
        if (cubeConveyorController != null)
            cubeConveyorController.SetPaused(true);
    }

    private bool HasAliveWorker()
    {
        return currentWorker != null
            && currentWorkerState != null
            && currentWorkerState.CurrentState == RobotState.Alive;
    }

    private void TrackWorker(RobotBrainNew worker)
    {
        currentWorker = worker;
        // Workers are attached by their slot trigger, so they start inside it.
        workerInSlot = worker != null;
        SubscribeToWorkerState(worker);
    }

    private void ReplaceWorkerInPlace(RobotBrainNew incoming)
    {
        if (incoming == null)
            return;

        TrackWorker(incoming);
        base.AttachRobot(incoming.gameObject);
        RefreshProduction();
    }

    private void ResetWorkerTracking()
    {
        UnsubscribeFromWorkerState();
        currentWorker = null;
        currentWorkerState = null;
        workerInSlot = false;
    }

    private void SubscribeToWorkerState(RobotBrainNew worker)
    {
        UnsubscribeFromWorkerState();
        if (worker == null) return;

        currentWorkerState = worker.GetComponent<RobotStateController>();
        if (currentWorkerState != null)
            currentWorkerState.OnStateChanged += HandleWorkerStateChanged;
    }

    private void UnsubscribeFromWorkerState()
    {
        if (currentWorkerState != null)
            currentWorkerState.OnStateChanged -= HandleWorkerStateChanged;

        currentWorkerState = null;
    }

    private void HandleWorkerStateChanged(RobotState newState)
    {
        if (newState != RobotState.Dead)
            return;

        HaltConveyor();
        ResetWorkerTracking();

        // Frees the slot and notifies listeners.
        base.ReleaseRobot();
    }
}



