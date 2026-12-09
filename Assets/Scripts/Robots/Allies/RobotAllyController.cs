using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Drives a saved Worker or Security Guard as an ally of the player.
/// While active it pauses the enemy Heart/Brain (no more work cycle, no more attacks on the player) and steers the
/// existing body itself: the Worker brings white and colour cubes to the start room's cube collector (then gears),
/// the Guard hits hostile robots near the player, else goes and attacks the level's boss, and both follow the player
/// otherwise. Workers have no badge: they wait behind the doors they cannot open. At the laboratory they stay where they are.
/// Added by <see cref="SavedRobotAllyRecruiter"/>.
/// </summary>
[DisallowMultipleComponent]
public class RobotAllyController : MonoBehaviour, IPooledObject {
    private const float PlayerSearchInterval = 0.5f;
    private const float MarkerDepthOffset = 0.01f;

    [SerializeField, Tooltip("Empty: the Resources asset, else built-in defaults.")]
    private RobotAllySettings settings;

    private RobotStateController stateController;
    private RobotHeartNew heart;
    private RobotBrainNew brain;
    private RobotBodyController body;
    private RobotMemoryNew memory;
    private RobotAttackController attackController;

    private readonly List<Behaviour> pausedBehaviours = new List<Behaviour>();
    private readonly List<FollowPlayerTriggerHandler> armAimHandlers = new List<FollowPlayerTriggerHandler>();
    private readonly Dictionary<SpriteRenderer, Color> tintedSprites = new Dictionary<SpriteRenderer, Color>();
    private readonly List<Vector2> primaryPositions = new List<Vector2>();
    private readonly List<Vector2> secondaryPositions = new List<Vector2>();
    private readonly List<GearPickup> gearCandidates = new List<GearPickup>();
    private readonly List<RobotStateController> hostileCandidates = new List<RobotStateController>();
    private readonly List<RobotStateController> bossCandidates = new List<RobotStateController>();
    private readonly List<Vector2> bossPositions = new List<Vector2>();
    private readonly List<BaseMachine> machineCandidates = new List<BaseMachine>();
    private readonly List<MachineType> machineTypes = new List<MachineType>();
    private readonly List<Vector2> cubePositions = new List<Vector2>();
    private readonly List<CubePickup> cubeCandidates = new List<CubePickup>();
    private readonly Dictionary<BaseMachine, float> skippedMachines = new Dictionary<BaseMachine, float>();
    private readonly Dictionary<Component, float> unreachableTargets = new Dictionary<Component, float>();
    private readonly Dictionary<Collider2D, LayerMask> hitboxIncludeLayers = new Dictionary<Collider2D, LayerMask>();
    private bool isBlockedByDoor;
    private Collider2D[] cargoIgnoredRobotColliders;
    private Collider2D[] cargoIgnoredCubeColliders;
    private CubePickup carriedCube;
    private Transform carryAnchor;
    private CubeCollector deliveryCollector;
    private BaseMachine pursuedMachine;
    private float pursuedMachineSince;

    private readonly RobotAllyPlayerCollision playerCollision = new RobotAllyPlayerCollision();

    private bool isAlly;
    private bool isDown;
    private int runRosterId = -1;
    private Transform playerOverride;
    private Transform cachedPlayer;
    private GameObject cachedPlayerRoot;
    private float nextPlayerSearchTime;
    private float nextPlayerRootSearchTime;
    private AllyIntent currentIntent;
    private Component currentTarget;
    private float nextScanTime;
    private float nextRepathTime;
    private Vector2 lastPathDestination;
    private bool hasPathDestination;
    private Transform attackTarget;
    private GameObject marker;
    private Mesh markerMesh;
    private Material runtimeMarkerMaterial;

    /// <summary>Whether this robot currently fights and works for the player.</summary>
    public bool IsAlly => isAlly;
    /// <summary>Role of the underlying robot (Worker or SecurityGuard).</summary>
    public RobotRole Role => heart != null ? heart.Role : RobotRole.Worker;
    /// <summary>Last decision taken.</summary>
    public AllyIntent CurrentIntent => currentIntent;
    /// <summary>Gear, cube, hostile robot, machine or cube collector targeted by the last decision, or null.</summary>
    public Component CurrentTarget => currentTarget;
    /// <summary>Cube this Worker ally holds, or null.</summary>
    public CubePickup CarriedCube => IsStillCarrying() ? carriedCube : null;
    /// <summary>When set, overrides the laboratory detection (true: behave as in the laboratory). Used by tests.</summary>
    public bool? LaboratoryOverride { get; set; }
    /// <summary>Settings in use.</summary>
    public RobotAllySettings Settings => RobotAllySettings.Resolve(settings);
    /// <summary>Id of this ally in <see cref="RobotAllyRunRoster"/>, or -1.</summary>
    public int RunRosterId => runRosterId;
    /// <summary>The player this ally currently passes through (collisions ignored), or null.</summary>
    public GameObject PlayerWithIgnoredCollisions => playerCollision.IgnoredPlayer;

    /// <summary>Uses this transform as the player instead of searching the scene. Used by tests.</summary>
    public void SetPlayerOverride(Transform player) {
        playerOverride = player;
    }

    /// <summary>
    /// Turns the robot into an ally: pauses its enemy behaviour and applies the visual cue.
    /// </summary>
    /// <returns>True when the robot is an ally afterwards.</returns>
    public bool BecomeAlly(RobotAllySettings allySettings = null) {
        return BecomeAllyInternal(allySettings, -1);
    }

    /// <summary>
    /// Turns a robot respawned in a new level back into the run's ally <paramref name="rosterId"/>.
    /// Used by <see cref="RobotAllyRunRestorer"/>.
    /// </summary>
    /// <returns>True when the robot is an ally afterwards.</returns>
    public bool RestoreAlly(int rosterId, RobotAllySettings allySettings = null) {
        return BecomeAllyInternal(allySettings, rosterId);
    }

    private bool BecomeAllyInternal(RobotAllySettings allySettings, int rosterId) {
        if (isAlly)
            return true;

        ResolveReferences();
        settings = RobotAllySettings.Resolve(allySettings != null ? allySettings : settings);
        if (stateController == null || heart == null)
            return false;
        if (stateController.CurrentState != RobotState.Alive || RobotAllegiance.IsPlayer(stateController))
            return false;
        if (!settings.CanRecruit(heart.Role))
            return false;

        isAlly = true;
        isDown = false;
        runRosterId = rosterId >= 0 && RobotAllyRunRoster.Contains(rosterId) ? rosterId : RobotAllyRunRoster.Add(heart.Role);
        RobotAllyRegistry.Register(this);
        RobotPopulation.Current?.ChangeSide(gameObject, RobotSide.Ally);
        PauseEnemyBehaviour();
        LetHitboxesReachRobots();
        RefreshPlayerCollision();
        ApplyVisualCue();
        currentIntent = AllyIntent.Idle(SelfPosition);
        currentTarget = null;
        nextScanTime = 0f;
        Debug.Log($"[{nameof(RobotAllyController)}] '{name}' ({heart.Role}) is now an ally of the player.", this);
        return true;
    }

    /// <summary>
    /// Gives the robot back to its enemy behaviour and removes the visual cue.
    /// </summary>
    public void ReleaseAlly() {
        if (!isAlly)
            return;

        StopActing();
        DropCarriedCube();
        RemoveVisualCue();
        RestoreHitboxLayers();
        ResumeEnemyBehaviour();
        playerCollision.Restore();
        LeaveRunRoster();
        isAlly = false;
        isDown = false;
        currentTarget = null;
        RobotAllyRegistry.Unregister(this);
        RobotPopulation.Current?.ChangeSide(gameObject, RobotSide.Enemy);
    }

    /// <summary>
    /// Looks around and picks what to do now. Called every <see cref="RobotAllySettings.ScanInterval"/>.
    /// </summary>
    public AllyIntent Think() {
        RobotAllySettings activeSettings = Settings;
        Transform player = ResolvePlayer();
        Vector2 self = SelfPosition;
        AllyIntent previous = currentIntent;

        if (!isAlly || isDown || player == null || IsInLaboratory()) {
            // At the laboratory allies have nothing to do: they stay where they are (A_Corriger #33).
            currentIntent = AllyIntent.Idle(self);
            currentTarget = null;
        } else if (Role == RobotRole.SecurityGuard) {
            Vector2 playerPosition = player.position;
            CollectHostiles();
            CollectBosses();
            CollectMachines();
            currentIntent = RobotAllyDecision.ChooseGuardIntent(
                self, playerPosition, primaryPositions, bossPositions, secondaryPositions, machineTypes, activeSettings);
            currentTarget = ResolveTarget(currentIntent);
        } else {
            Vector2 playerPosition = player.position;
            bool carrying = IsStillCarrying();
            if (!carrying)
                carriedCube = null;
            deliveryCollector = ResolveDeliveryCollector();
            Vector2? collectorPosition = deliveryCollector != null ? (Vector2)deliveryCollector.transform.position : (Vector2?)null;
            CollectCubes();
            CollectGears();
            currentIntent = RobotAllyDecision.ChooseWorkerIntent(
                self, playerPosition, cubePositions, carrying, collectorPosition, primaryPositions, activeSettings);
            currentTarget = ResolveTarget(currentIntent);
        }

        bool wasAttacking = previous.Kind == AllyIntentKind.AttackHostile || previous.Kind == AllyIntentKind.AttackBoss;
        if (wasAttacking && currentIntent.Kind != previous.Kind)
            StopAttack();

        return currentIntent;
    }

    private void Update() {
        if (!isAlly || isDown)
            return;

        if (stateController == null || stateController.CurrentState == RobotState.Dead) {
            HandleAllyDown();
            return;
        }

        RefreshPlayerCollision();

        float now = Time.time;
        if (now >= nextScanTime) {
            nextScanTime = now + Settings.ScanInterval;
            Think();
        }

        Act(now);
    }

    private void OnEnable() {
        // Ignored collisions may be lost while a collider is inactive: apply them again.
        if (isAlly && !isDown) {
            playerCollision.Restore();
            RefreshPlayerCollision();
        }
    }

    private void LateUpdate() {
        UpdateMarkerPosition();
    }

    private void OnDestroy() {
        // The run roster keeps this ally: its scene is unloading and the next level brings it back.
        if (isAlly)
            RobotAllyRegistry.Unregister(this);

        playerCollision.Restore();

        DestroyMarker();
    }

    /// <inheritdoc />
    public void OnReleaseToPool() {
        ReleaseAlly();
        if (Application.isPlaying)
            Destroy(this);
    }

    /// <inheritdoc />
    public void OnAcquireFromPool() {
    }

    private void Act(float now) {
        switch (currentIntent.Kind) {
            case AllyIntentKind.Follow:
                Transform player = ResolvePlayer();
                if (player != null)
                    MoveTo(player.position, now);
                break;

            case AllyIntentKind.CollectGear:
                ActCollectGear(now);
                break;

            case AllyIntentKind.TurnOffMachine:
                ActTurnOffMachine(now);
                break;

            case AllyIntentKind.AttackHostile:
                ActAttackHostile(now);
                break;

            case AllyIntentKind.AttackBoss:
                ActAttackBoss(now);
                break;

            case AllyIntentKind.FetchCube:
                ActFetchCube(now);
                break;

            case AllyIntentKind.DeliverCube:
                ActDeliverCube(now);
                break;

            default:
                StopMoving();
                StopAttack();
                break;
        }
    }

    private void ActCollectGear(float now) {
        GearPickup gear = currentTarget as GearPickup;
        if (gear == null || gear.IsCollected || gear.IsAttracted) {
            RequestRescan();
            return;
        }

        Vector2 gearPosition = gear.transform.position;
        if (Vector2.Distance(SelfPosition, gearPosition) <= Settings.GearReachDistance) {
            StopMoving();
            gear.Collect();
            RequestRescan();
            return;
        }

        if (!MoveTo(gearPosition, now))
            SkipUnreachableTarget(gear, now);
    }

    private void ActTurnOffMachine(float now) {
        BaseMachine machine = currentTarget as BaseMachine;
        if (machine == null || !machine.IsOn) {
            pursuedMachine = null;
            RequestRescan();
            return;
        }

        if (machine != pursuedMachine) {
            pursuedMachine = machine;
            pursuedMachineSince = now;
        }

        Vector2 machinePosition = machine.transform.position;
        if (Vector2.Distance(SelfPosition, machinePosition) <= Settings.MachineReachDistance) {
            StopMoving();
            machine.PowerOffOnly();
            pursuedMachine = null;
            RequestRescan();
            return;
        }

        // A machine out of reach must not block the whole shutdown order: skip it for a while.
        if (now - pursuedMachineSince > Settings.MachineGiveUpSeconds) {
            skippedMachines[machine] = now + Settings.MachineRetryDelay;
            pursuedMachine = null;
            StopMoving();
            RequestRescan();
            return;
        }

        MoveTo(machinePosition, now);
    }

    private void ActFetchCube(float now) {
        CubePickup cube = currentTarget as CubePickup;
        if (cube == null || !IsFetchableCube(cube) || IsCubeTakenByOtherAlly(cube)) {
            RequestRescan();
            return;
        }

        Vector2 cubePosition = cube.transform.position;
        if (Vector2.Distance(SelfPosition, cubePosition) <= Settings.CubeReachDistance) {
            StopMoving();
            TakeCube(cube);
            RequestRescan();
            return;
        }

        if (!MoveTo(cubePosition, now))
            SkipUnreachableTarget(cube, now);
    }

    private void ActDeliverCube(float now) {
        if (!IsStillCarrying()) {
            carriedCube = null;
            RequestRescan();
            return;
        }

        CubeCollector collector = currentTarget as CubeCollector;
        if (collector == null) {
            RequestRescan();
            return;
        }

        Vector2 collectorPosition = collector.transform.position;
        if (Vector2.Distance(SelfPosition, collectorPosition) <= Settings.CubeDeliverDistance) {
            StopMoving();
            DeliverCube(collector);
            RequestRescan();
            return;
        }

        MoveTo(collectorPosition, now);
    }

    /// <summary>
    /// Takes <paramref name="cube"/> in hand, like the player's grab: a conveyor or a garage slot lets it go.
    /// </summary>
    /// <returns>True when the cube is held afterwards.</returns>
    public bool TakeCube(CubePickup cube) {
        if (cube == null || IsStillCarrying() || !IsFetchableCube(cube))
            return false;

        Transform anchor = ResolveCarryAnchor();
        Collider2D[] robotColliders = GetComponentsInChildren<Collider2D>(true);
        cube.AttachToCarrier(anchor);
        if (cube == null || cube.transform.parent != anchor)
            return false;

        carriedCube = cube;
        IgnoreCargoCollisions(robotColliders, cube.GetComponentsInChildren<Collider2D>(true));
        return true;
    }

    /// <summary>
    /// Hands the cube in to <paramref name="collector"/>; if it refuses it, the cube is dropped on it.
    /// </summary>
    /// <returns>True when the collector stored the cube.</returns>
    public bool DeliverCube(CubeCollector collector) {
        CubePickup cube = CarriedCube;
        if (cube == null || collector == null)
            return false;

        DropCarriedCube();
        cube.transform.position = new Vector3(collector.transform.position.x, collector.transform.position.y, cube.transform.position.z);
        return collector.TryCollect(cube);
    }

    private void DropCarriedCube() {
        CubePickup cube = carriedCube;
        carriedCube = null;
        RestoreCargoCollisions();
        if (cube == null || carryAnchor == null || cube.transform.parent != carryAnchor)
            return;

        if (isActiveAndEnabled && gameObject.activeInHierarchy)
            cube.OnRelease(Vector2.zero);
        else
            cube.ReleaseFromDeactivatingCarrier();
    }

    private bool IsStillCarrying() {
        return carriedCube != null && carryAnchor != null && carriedCube.IsHeld && carriedCube.transform.parent == carryAnchor;
    }

    private void IgnoreCargoCollisions(Collider2D[] robotColliders, Collider2D[] cubeColliders) {
        RestoreCargoCollisions();
        cargoIgnoredRobotColliders = robotColliders;
        cargoIgnoredCubeColliders = cubeColliders;
        SetCargoCollisionIgnore(true);
    }

    private void RestoreCargoCollisions() {
        SetCargoCollisionIgnore(false);
        cargoIgnoredRobotColliders = null;
        cargoIgnoredCubeColliders = null;
    }

    private void SetCargoCollisionIgnore(bool ignore) {
        if (cargoIgnoredRobotColliders == null || cargoIgnoredCubeColliders == null)
            return;

        foreach (Collider2D robotCollider in cargoIgnoredRobotColliders) {
            if (robotCollider == null)
                continue;
            foreach (Collider2D cubeCollider in cargoIgnoredCubeColliders) {
                if (cubeCollider != null && cubeCollider != robotCollider)
                    Physics2D.IgnoreCollision(robotCollider, cubeCollider, ignore);
            }
        }
    }

    /// <summary>The hand that carries cubes: a CubeCarryAnchor child, else the right hand bone, else the hips.</summary>
    private Transform ResolveCarryAnchor() {
        if (carryAnchor != null)
            return carryAnchor;

        Transform fallback = null;
        foreach (Transform child in GetComponentsInChildren<Transform>(true)) {
            if (child.name == "CubeCarryAnchor") {
                carryAnchor = child;
                return carryAnchor;
            }

            if (fallback == null && child.name == "RHand_Bone" && child.GetComponent<Rigidbody2D>() != null)
                fallback = child;
        }

        carryAnchor = fallback != null ? fallback : SelfTransform;
        return carryAnchor;
    }

    private void ActAttackHostile(float now) {
        RobotStateController hostile = currentTarget as RobotStateController;
        if (hostile == null || !RobotAllegiance.IsHostileTarget(hostile, Settings)) {
            StopAttack();
            RequestRescan();
            return;
        }

        ChaseAndHit(hostile, now, Settings.AttackRange);
    }

    private void ActAttackBoss(float now) {
        RobotStateController boss = currentTarget as RobotStateController;
        if (!IsLivingBoss(boss)) {
            StopAttack();
            RequestRescan();
            return;
        }

        ChaseAndHit(boss, now, Settings.BossAttackRange);
    }

    /// <summary>Walks to <paramref name="target"/> and swings at it once within <paramref name="range"/>.</summary>
    private void ChaseAndHit(RobotStateController target, float now, float range) {
        Transform targetBody = ResolveBodyTransform(target);
        Vector2 targetPosition = targetBody.position;
        AimArmsAt(targetPosition);
        if (Vector2.Distance(SelfPosition, targetPosition) <= range) {
            StopMoving();
            StartAttack(targetBody);
            return;
        }

        StopAttack();
        MoveTo(targetPosition, now);
    }

    private void CollectBosses() {
        bossPositions.Clear();
        bossCandidates.Clear();
        if (!Settings.HuntBoss)
            return;

        foreach (RobotStateController robot in FindObjectsByType<RobotStateController>(FindObjectsSortMode.None)) {
            if (robot == null || robot == stateController || !IsLive(robot) || !IsLivingBoss(robot))
                continue;

            bossCandidates.Add(robot);
            bossPositions.Add(ResolveBodyTransform(robot).position);
        }
    }

    /// <summary>A Boss or Evil Boss still standing and still the player's enemy.</summary>
    public static bool IsLivingBoss(RobotStateController robot) {
        if (robot == null || robot.CurrentState != RobotState.Alive || RobotAllegiance.IsFriendlyToPlayer(robot))
            return false;

        RobotHeartNew robotHeart = robot.GetComponent<RobotHeartNew>();
        return (robotHeart != null && robotHeart.Role == RobotRole.Boss) || EvilBossRules.IsEvilBoss(robot);
    }

    private void CollectGears() {
        primaryPositions.Clear();
        gearCandidates.Clear();
        foreach (GearPickup gear in FindObjectsByType<GearPickup>(FindObjectsSortMode.None)) {
            if (gear == null || !IsLive(gear) || gear.IsCollected || gear.IsAttracted || IsUnreachableForNow(gear))
                continue;

            gearCandidates.Add(gear);
            primaryPositions.Add(gear.transform.position);
        }
    }

    private void CollectHostiles() {
        primaryPositions.Clear();
        hostileCandidates.Clear();
        foreach (RobotStateController robot in FindObjectsByType<RobotStateController>(FindObjectsSortMode.None)) {
            if (robot == null || robot == stateController || !IsLive(robot))
                continue;
            if (!RobotAllegiance.IsHostileTarget(robot, Settings))
                continue;

            hostileCandidates.Add(robot);
            primaryPositions.Add(ResolveBodyTransform(robot).position);
        }
    }

    private void CollectMachines() {
        secondaryPositions.Clear();
        machineCandidates.Clear();
        machineTypes.Clear();
        if (!Settings.TurnOffMachines)
            return;

        float now = Time.time;
        foreach (BaseMachine machine in FindObjectsByType<BaseMachine>(FindObjectsSortMode.None)) {
            if (machine == null || !IsLive(machine) || !machine.IsOn || !Settings.CanTurnOff(machine.Type))
                continue;
            if (skippedMachines.TryGetValue(machine, out float retryTime) && now < retryTime)
                continue;

            machineCandidates.Add(machine);
            machineTypes.Add(machine.Type);
            secondaryPositions.Add(machine.transform.position);
        }
    }

    private void CollectCubes() {
        cubePositions.Clear();
        cubeCandidates.Clear();
        if (!Settings.FetchCubes)
            return;

        foreach (CubePickup cube in FindObjectsByType<CubePickup>(FindObjectsSortMode.None)) {
            if (cube == null || !IsLive(cube) || !IsFetchableCube(cube) || IsCubeTakenByOtherAlly(cube)
                || IsUnreachableForNow(cube))
                continue;

            cubeCandidates.Add(cube);
            cubePositions.Add(cube.transform.position);
        }
    }

    /// <summary>
    /// A cube the Worker ally may take: not held by anyone, not claimed or carried by a Worker Collector, and
    /// not already being collected. Belt and garage cubes count: their conveyor or slot lets them go on a grab.
    /// </summary>
    public static bool IsFetchableCube(CubePickup cube) {
        if (cube == null || cube.IsHeld)
            return false;

        WhiteCubeCargo cargo = cube.GetComponent<WhiteCubeCargo>();
        if (cargo != null && cargo.State != WhiteCubeCargoState.Available && cargo.State != WhiteCubeCargoState.Stored)
            return false;

        // The collector switches the colliders off when it stores a cube.
        Collider2D cubeCollider = cube.GetComponent<Collider2D>();
        return cubeCollider == null || cubeCollider.enabled;
    }

    private bool IsCubeTakenByOtherAlly(CubePickup cube) {
        foreach (RobotAllyController other in RobotAllyRegistry.Allies) {
            if (other == null || other == this)
                continue;
            if (other.CarriedCube == cube
                || (other.CurrentIntent.Kind == AllyIntentKind.FetchCube && other.CurrentTarget == cube))
                return true;
        }

        return false;
    }

    /// <summary>
    /// The cube collector of the start room; when no room says it is the start, the collector closest to the ally.
    /// </summary>
    private CubeCollector ResolveDeliveryCollector() {
        CubeCollector closest = null;
        float closestDistance = float.MaxValue;
        Vector2 self = SelfPosition;
        foreach (CubeCollector collector in FindObjectsByType<CubeCollector>(FindObjectsSortMode.None)) {
            if (collector == null || !IsLive(collector))
                continue;

            RoomManager room = collector.GetComponentInParent<RoomManager>();
            if (room != null && room.roomProperties != null && room.roomProperties.usageType == UsageType.Start)
                return collector;

            float distance = ((Vector2)collector.transform.position - self).sqrMagnitude;
            if (distance < closestDistance) {
                closestDistance = distance;
                closest = collector;
            }
        }

        return closest;
    }

    private bool IsInLaboratory() {
        if (LaboratoryOverride.HasValue)
            return LaboratoryOverride.Value;

        return FindFirstObjectByType<LaboratoryManager>() != null;
    }

    private Component ResolveTarget(AllyIntent intent) {
        int index = intent.TargetIndex;
        switch (intent.Kind) {
            case AllyIntentKind.CollectGear:
                return index >= 0 && index < gearCandidates.Count ? gearCandidates[index] : null;
            case AllyIntentKind.FetchCube:
                return index >= 0 && index < cubeCandidates.Count ? cubeCandidates[index] : null;
            case AllyIntentKind.DeliverCube:
                return deliveryCollector;
            case AllyIntentKind.AttackHostile:
                return index >= 0 && index < hostileCandidates.Count ? hostileCandidates[index] : null;
            case AllyIntentKind.AttackBoss:
                return index >= 0 && index < bossCandidates.Count ? bossCandidates[index] : null;
            case AllyIntentKind.TurnOffMachine:
                return index >= 0 && index < machineCandidates.Count ? machineCandidates[index] : null;
            default:
                return null;
        }
    }

    /// <summary>
    /// Walks towards <paramref name="destination"/>. A robot without a badge (Worker) stops in front of the first
    /// door it cannot open (badge door, door locked by the alarm...) and waits there.
    /// </summary>
    /// <returns>False while a closed door stands between the ally and the destination.</returns>
    private bool MoveTo(Vector2 destination, float now) {
        if (body == null || !body.IsNavigationInitialized)
            return true;

        bool destinationMoved = !hasPathDestination
            || Vector2.Distance(destination, lastPathDestination) >= Settings.RepathMoveThreshold;
        // Something else may clear the path (enemy trigger zones still call StopMovement): ask again.
        bool pathLost = !body.HasActivePath && !body.HasArrivedAtDestination();
        // Behind a closed door the ally looks again regularly: the door may have opened meanwhile.
        if ((!destinationMoved && !pathLost && !isBlockedByDoor) || now < nextRepathTime)
            return !isBlockedByDoor;

        Vector3 world = new Vector3(destination.x, destination.y, SelfTransform.position.z);

        // A target moving inside the room the current path already leads to (the boss on patrol, the player
        // walking about): keep walking that path. Restarting a path every half second strands the ally in lifts;
        // a fresh one is asked once it arrives.
        if (!pathLost && !isBlockedByDoor && body.HasActivePath && body.IsInCurrentTargetRoom(world, includeUnavailable: true)) {
            nextRepathTime = now + Settings.RepathInterval;
            return true;
        }

        isBlockedByDoor = false;
        if (!HasBadge) {
            List<RoomWaypoint> path = body.FindWaypointPathTo(world, includeUnavailable: true);
            int lastReachable = BadgeDoorPassage.FindLastReachableIndex(path, BadgeDoorPassage.IsCrossingBlockedWithoutBadge);
            if (lastReachable >= 0 && lastReachable < path.Count - 1) {
                isBlockedByDoor = true;
                body.SetDestination(path[lastReachable], includeUnavailable: true);
            }
        }

        if (!isBlockedByDoor)
            body.SetDestination(world, includeUnavailable: true);

        lastPathDestination = destination;
        hasPathDestination = true;
        nextRepathTime = now + Settings.RepathInterval;
        return !isBlockedByDoor;
    }

    /// <summary>Only Security Guards carry a badge: they open badge doors, Workers do not.</summary>
    private bool HasBadge => Role == RobotRole.SecurityGuard;

    /// <summary>True while a door this ally cannot open stands between it and where it wants to go.</summary>
    public bool IsBlockedByDoor => isBlockedByDoor;

    /// <summary>A cube or gear behind a closed door: leave it aside for a while.</summary>
    private void SkipUnreachableTarget(Component target, float now) {
        if (target == null)
            return;

        unreachableTargets[target] = now + Settings.MachineRetryDelay;
        StopMoving();
        RequestRescan();
    }

    private bool IsUnreachableForNow(Component target) {
        return target != null
            && unreachableTargets.TryGetValue(target, out float retryTime)
            && Time.time < retryTime;
    }

    private void StopMoving() {
        isBlockedByDoor = false;
        if (!hasPathDestination)
            return;

        body?.StopMovement();
        hasPathDestination = false;
    }

    private void StartAttack(Transform target) {
        if (attackController == null || target == null || attackTarget == target)
            return;

        if (attackController.TryStartAttack(target))
            attackTarget = target;
    }

    private void StopAttack() {
        if (attackTarget == null)
            return;

        attackController?.StopAttacking();
        attackTarget = null;
    }

    private void StopActing() {
        StopAttack();
        StopMoving();
        currentIntent = AllyIntent.Idle(SelfPosition);
    }

    private void RequestRescan() {
        nextScanTime = 0f;
    }

    private void HandleAllyDown() {
        StopActing();
        DropCarriedCube();
        DestroyMarker();
        isDown = true;
        LeaveRunRoster();
        RobotAllyRegistry.Unregister(this);
    }

    private void LeaveRunRoster() {
        if (runRosterId >= 0)
            RobotAllyRunRoster.Remove(runRosterId);
        runRosterId = -1;
    }

    /// <summary>Makes sure this ally passes through the current player (a new player instance included).</summary>
    private void RefreshPlayerCollision() {
        GameObject player = ResolvePlayerRoot();
        if (player != null && player != playerCollision.IgnoredPlayer)
            playerCollision.Ignore(gameObject, player);
    }

    private void AimArmsAt(Vector2 position) {
        foreach (FollowPlayerTriggerHandler handler in armAimHandlers) {
            if (handler == null || handler.circleCenter == null)
                continue;

            Vector3 center = handler.circleCenter.position;
            Vector2 direction = (position - (Vector2)center).normalized;
            Vector3 aim = center + (Vector3)(direction * handler.radius);
            aim.z = handler.transform.position.z;
            handler.transform.position = aim;
            float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
            handler.transform.rotation = Quaternion.Euler(0f, 0f, angle);
        }
    }

    private void PauseEnemyBehaviour() {
        brain?.SetPlanPublicationSuspended(true);
        attackController?.StopAttacking();
        body?.StopMovement();
        heart?.ResetIntentStack(repopulateDefaultTask: false);

        Pause(heart);
        Pause(brain);

        WorkerSlotReturn slotReturn = GetComponent<WorkerSlotReturn>();
        if (slotReturn != null) {
            if (slotReturn.IsAwayFromSlot)
                slotReturn.EndReturn(stopBody: true);
            Pause(slotReturn);
        }

        armAimHandlers.Clear();
        foreach (FollowPlayerTriggerHandler handler in GetComponentsInChildren<FollowPlayerTriggerHandler>(true)) {
            armAimHandlers.Add(handler);
            Pause(handler);
        }

        if (memory != null) {
            memory.SetPlayerInAttackZone(false);
            memory.SetPlayerInDetectZone(false);
        }
    }

    /// <summary>
    /// The enemy hitboxes sit on the Enemy layer, which the collision matrix only lets touch the player. An ally
    /// fights robots: its hitboxes also reach the Enemy and BadgeSecurity layers (the boss) while it is an ally.
    /// <see cref="AttackHitbox.CanDamage"/> keeps it from hurting anything but its targets.
    /// </summary>
    private void LetHitboxesReachRobots() {
        RestoreHitboxLayers();
        int robotLayers = LayerMask.GetMask("Enemy", "BadgeSecurity");
        foreach (AttackHitbox hitbox in GetComponentsInChildren<AttackHitbox>(true)) {
            foreach (Collider2D hitboxCollider in hitbox.GetComponents<Collider2D>()) {
                if (hitboxCollider == null || hitboxIncludeLayers.ContainsKey(hitboxCollider))
                    continue;

                hitboxIncludeLayers.Add(hitboxCollider, hitboxCollider.includeLayers);
                hitboxCollider.includeLayers = hitboxCollider.includeLayers | robotLayers;
            }
        }
    }

    private void RestoreHitboxLayers() {
        foreach (KeyValuePair<Collider2D, LayerMask> pair in hitboxIncludeLayers) {
            if (pair.Key != null)
                pair.Key.includeLayers = pair.Value;
        }

        hitboxIncludeLayers.Clear();
    }

    private void ResumeEnemyBehaviour() {
        brain?.SetPlanPublicationSuspended(false);
        for (int i = pausedBehaviours.Count - 1; i >= 0; i--) {
            if (pausedBehaviours[i] != null)
                pausedBehaviours[i].enabled = true;
        }

        pausedBehaviours.Clear();
        armAimHandlers.Clear();
    }

    private void Pause(Behaviour behaviour) {
        if (behaviour == null || !behaviour.enabled)
            return;

        behaviour.enabled = false;
        pausedBehaviours.Add(behaviour);
    }

    private void ApplyVisualCue() {
        RobotAllySettings activeSettings = Settings;
        if (activeSettings.TintSprites) {
            foreach (SpriteRenderer sprite in GetComponentsInChildren<SpriteRenderer>(true)) {
                if (sprite == null || tintedSprites.ContainsKey(sprite) || sprite.GetComponentInParent<AttackHitbox>() != null)
                    continue;

                tintedSprites.Add(sprite, sprite.color);
                sprite.color = sprite.color * activeSettings.AllyTint;
            }
        }

        if (activeSettings.ShowMarker)
            CreateMarker(activeSettings);
    }

    private void RemoveVisualCue() {
        foreach (KeyValuePair<SpriteRenderer, Color> pair in tintedSprites) {
            if (pair.Key != null)
                pair.Key.color = pair.Value;
        }

        tintedSprites.Clear();
        DestroyMarker();
    }

    private void CreateMarker(RobotAllySettings activeSettings) {
        if (marker != null)
            return;

        Material material = activeSettings.MarkerMaterial;
        if (material == null) {
            Shader shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
            if (shader == null)
                shader = Shader.Find("Sprites/Default");
            if (shader == null)
                return;

            runtimeMarkerMaterial = new Material(shader) { name = "AllyMarker (runtime)" };
            material = runtimeMarkerMaterial;
        }

        markerMesh = BuildChevronMesh(activeSettings.MarkerSize, activeSettings.MarkerColor);
        marker = new GameObject("AllyMarker (placeholder)");
        marker.transform.SetParent(transform, false);
        marker.AddComponent<MeshFilter>().sharedMesh = markerMesh;
        MeshRenderer renderer = marker.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.sortingOrder = 10;
        UpdateMarkerPosition();
    }

    private void UpdateMarkerPosition() {
        if (marker == null)
            return;

        Transform anchor = SelfTransform;
        Vector3 position = anchor.position + Vector3.up * Settings.MarkerHeight;
        position.z = anchor.position.z - MarkerDepthOffset;
        marker.transform.SetPositionAndRotation(position, Quaternion.identity);
    }

    private void DestroyMarker() {
        DestroyObject(marker);
        DestroyObject(markerMesh);
        DestroyObject(runtimeMarkerMaterial);
        marker = null;
        markerMesh = null;
        runtimeMarkerMaterial = null;
    }

    /// <summary>
    /// A flat downward chevron (two triangles) with vertex colours, the placeholder "ally" mark.
    /// </summary>
    private static Mesh BuildChevronMesh(float size, Color color) {
        float half = size * 0.5f;
        float thickness = size * 0.3f;
        var mesh = new Mesh { name = "AllyMarkerChevron" };
        mesh.vertices = new[] {
            new Vector3(-half, half, 0f),
            new Vector3(-half + thickness, half, 0f),
            new Vector3(0f, -half + thickness, 0f),
            new Vector3(0f, -half, 0f),
            new Vector3(half - thickness, half, 0f),
            new Vector3(half, half, 0f)
        };
        mesh.triangles = new[] { 0, 1, 2, 0, 2, 3, 3, 2, 4, 3, 4, 5 };
        mesh.colors = new[] { color, color, color, color, color, color };
        mesh.RecalculateBounds();
        return mesh;
    }

    private static void DestroyObject(Object target) {
        if (target == null)
            return;

        if (Application.isPlaying)
            Destroy(target);
        else
            DestroyImmediate(target);
    }

    private Transform ResolvePlayer() {
        if (playerOverride != null)
            return playerOverride;
        if (cachedPlayer != null)
            return cachedPlayer;
        if (Application.isPlaying && Time.time < nextPlayerSearchTime)
            return null;

        nextPlayerSearchTime = Time.time + PlayerSearchInterval;
        PlayerMovementController movement = FindFirstObjectByType<PlayerMovementController>();
        if (movement == null)
            return null;

        cachedPlayer = movement.BodyReference != null ? movement.BodyReference.transform : movement.transform;
        return cachedPlayer;
    }

    private GameObject ResolvePlayerRoot() {
        if (playerOverride != null) {
            PlayerBrain overrideBrain = playerOverride.GetComponentInParent<PlayerBrain>();
            return overrideBrain != null ? overrideBrain.gameObject : playerOverride.gameObject;
        }

        if (cachedPlayerRoot != null)
            return cachedPlayerRoot;
        if (Application.isPlaying && Time.time < nextPlayerRootSearchTime)
            return null;

        nextPlayerRootSearchTime = Time.time + PlayerSearchInterval;
        PlayerBrain brain = FindFirstObjectByType<PlayerBrain>();
        cachedPlayerRoot = brain != null ? brain.gameObject : null;
        return cachedPlayerRoot;
    }

    private static bool IsLive(Behaviour behaviour) {
        return behaviour.enabled && behaviour.gameObject.activeInHierarchy;
    }

    private static Transform ResolveBodyTransform(RobotStateController robot) {
        RobotBodyController robotBody = robot.GetComponent<RobotBodyController>();
        return robotBody != null && robotBody.BodyReference != null ? robotBody.BodyReference : robot.transform;
    }

    private Transform SelfTransform => body != null && body.BodyReference != null ? body.BodyReference : transform;

    private Vector2 SelfPosition => SelfTransform.position;

    private void ResolveReferences() {
        if (stateController == null)
            stateController = GetComponent<RobotStateController>();
        if (heart == null)
            heart = GetComponent<RobotHeartNew>();
        if (brain == null)
            brain = GetComponent<RobotBrainNew>();
        if (body == null)
            body = GetComponent<RobotBodyController>();
        if (memory == null)
            memory = GetComponent<RobotMemoryNew>();
        if (attackController == null)
            attackController = GetComponent<RobotAttackController>();
        if (attackController == null && body != null)
            attackController = body.AttackController;
    }
}
