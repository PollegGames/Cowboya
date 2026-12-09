using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>Describes the worker roles that should be created for a generated map.</summary>
public readonly struct WorkerPopulation
{
    public WorkerPopulation(int workers, int workerCollectors, bool workerCollectorsRestAfterBatch)
    {
        Workers = workers;
        WorkerCollectors = workerCollectors;
        WorkerCollectorsRestAfterBatch = workerCollectorsRestAfterBatch;
    }

    public int Workers { get; }
    public int WorkerCollectors { get; }
    public bool WorkerCollectorsRestAfterBatch { get; }
}

/// <summary>Calculates level-seven-and-later worker counts from generated room roles.</summary>
public static class GeneratedWorkerPopulation
{
    /// <summary>
    /// Adds one Worker per Work room, one Worker and one Worker Collector per Resting room,
    /// and one Worker Collector per complete Garage/Conveyor pair.
    /// </summary>
    public static WorkerPopulation Calculate(IEnumerable<RoomManager> rooms)
    {
        int workRooms = 0;
        int restingRooms = 0;
        int garages = 0;
        int conveyors = 0;

        if (rooms != null)
        {
            foreach (RoomManager room in rooms)
            {
                RoomProperties properties = room != null ? room.roomProperties : null;
                if (properties == null)
                    continue;

                if (properties.usageType == UsageType.Work)
                {
                    workRooms++;
                    continue;
                }

                if (properties.usageType != UsageType.POI)
                    continue;

                switch (properties.poiType)
                {
                    case POIType.Resting:
                        restingRooms++;
                        break;
                    case POIType.Garage:
                        garages++;
                        break;
                    case POIType.Conveyor:
                        conveyors++;
                        break;
                }
            }
        }

        return Calculate(workRooms, restingRooms, garages, conveyors);
    }

    /// <summary>Calculates the population from already-counted generated room roles.</summary>
    public static WorkerPopulation Calculate(
        int workRooms, int restingRooms, int garages, int conveyors)
    {
        int safeWorkRooms = System.Math.Max(0, workRooms);
        int safeRestingRooms = System.Math.Max(0, restingRooms);
        int pairedGarages = System.Math.Min(
            System.Math.Max(0, garages), System.Math.Max(0, conveyors));
        return new WorkerPopulation(
            safeWorkRooms + safeRestingRooms,
            safeRestingRooms + pairedGarages,
            workerCollectorsRestAfterBatch: true);
    }
}

/// <summary>
/// Sets the level's robots up and builds robots for its <see cref="RobotPopulation"/>: every robot that enters the
/// level after setup goes through <see cref="RobotPopulation.Spawn"/>, which calls back <see cref="BuildRobot"/>.
/// </summary>
public class EnemiesSpawner : MonoBehaviour, IEnemiesSpawner, IDropHost, IAllySpawner, IRobotSpawnHost
{
    [Header("Prefabs")]
    [SerializeField] private GameObject workerPrefab;
    [SerializeField] private GameObject workerSpawnerPrefab;
    [SerializeField] private GameObject followerGuardPrefab;
    [SerializeField] private GameObject securityGuardPrefab;
    [SerializeField] private GameObject securityReceptionPrefab;
    [SerializeField] private GameObject bossPrefab;
    [SerializeField, Tooltip("Replaces the Boss when the player's morality is at or below the threshold. "
        + "Empty = Resources/" + EvilBossRules.ResourcePath + ".")]
    private GameObject evilBossPrefab;
    [SerializeField, Tooltip("At or below this morality the Evil Boss appears instead of the Boss.")]
    private float evilBossMoralityThreshold = EvilBossRules.DefaultMoralityThreshold;

    [Header("Hierarchy")]
    [SerializeField] private Transform enemiesParent;
    private Transform dropContainer;

    private MapManager mapManager;
    private IWaypointService waypointService;
    private IRobotRespawnService respawnService;
    private IFactoryManager factoryManager;
    private MachineSecurityManager securityManager;
    private SecurityBadgeSpawner securityBadgeSpawner;
    private BatterySpawner batterySpawner;
    private GameUIViewModel gameUIViewModel;
    private FactoryAlarmStatus followerAlarmStatus;

    private readonly List<GameObject> spawnedWorkers = new();
    private readonly List<GameObject> spawnedWorkerSpawners = new();
    private readonly List<GameObject> spawnedSecurityGuards = new();
    private readonly List<GameObject> spawnedSecurityReceptionGuards = new();
    private readonly Dictionary<RoomWaypoint, GameObject> receptionGuardByPost = new();
    private readonly List<GameObject> spawnedFollowers = new();
    private GameObject bossInstance;
    private bool bossIsEvil;
    private RobotPopulation population;

    /// <summary>The level's robot population, created by <see cref="Initialize"/> (null before).</summary>
    public RobotPopulation Population => population;

    /// <summary>True when the current boss is the Evil Boss.</summary>
    public bool BossIsEvil => bossIsEvil && bossInstance != null;

    /// <summary>Morality at or below which the Evil Boss replaces the Boss.</summary>
    public float EvilBossMoralityThreshold => evilBossMoralityThreshold;

    public Transform DropContainer => dropContainer;

    public void SetDropContainer(Transform container) => dropContainer = container;

    public void Initialize(
        MapManager mapManager,
        IWaypointService waypointService,
        GameUIViewModel viewModel,
        IRobotRespawnService respawnService,
        IFactoryManager factoryManager,
        MachineSecurityManager securityManager,
        SecurityBadgeSpawner securityBadgeSpawner,
        BatterySpawner batterySpawner)
    {
        this.mapManager = mapManager;
        if (this.waypointService != null)
            this.waypointService.OnClosestWaypointToPlayerChanged -= HandleClosestWaypointToPlayerChanged;

        this.waypointService = waypointService;
        this.gameUIViewModel = viewModel;
        this.respawnService = respawnService;
        if (this.factoryManager != null)
            this.factoryManager.OnFactoryAllMachinesOff -= HandleAllMachinesOff;

        this.factoryManager = factoryManager;
        this.securityManager = securityManager;
        this.securityBadgeSpawner = securityBadgeSpawner;
        this.batterySpawner = batterySpawner;

        if (this.factoryManager != null)
            this.factoryManager.OnFactoryAllMachinesOff += HandleAllMachinesOff;
        if (this.waypointService != null)
            this.waypointService.OnClosestWaypointToPlayerChanged += HandleClosestWaypointToPlayerChanged;

        if (respawnService is RobotRespawnService service)
            service.Initialize(this);

        if (population == null)
            population = new RobotPopulation(this);
        else
            population.SetHost(this);
        RobotPopulation.SetCurrent(population);
    }

    public void CreateWorkers(int count)
    {
        var factory = new WorkerRobotFactory();
        spawnedWorkers.Clear();

        for (int i = 0; i < count; i++)
        {
            var go = PoolGet(workerPrefab);
            if (go == null)
                continue;

            var state = go.GetComponent<RobotStateController>();
            if (state == null)
            {
                ObjectPool.Instance.Release(go);
                continue;
            }

            state.Stats = factory.CreateRobot();
            state.Stats.RobotName = $"Worker {i + 1}";
            go.name = $"Worker {i + 1}";
            go.SetActive(false);
            spawnedWorkers.Add(go);
        }

        Debug.Log($"[WorkerPopulation] Created normal workers={spawnedWorkers.Count}/{Mathf.Max(0, count)}.", this);
    }

    public void CreateWorkerSpawners(int count)
    {
        var factory = new WorkerRobotFactory();
        spawnedWorkerSpawners.Clear();

        for (int i = 0; i < count; i++)
        {
            var go = PoolGet(workerSpawnerPrefab);
            if (go == null)
                continue;

            var state = go.GetComponent<RobotStateController>();
            if (state == null)
            {
                ObjectPool.Instance.Release(go);
                continue;
            }

            state.Stats = factory.CreateRobot();
            state.Stats.RobotName = $"WorkerSpawner {i + 1}";
            go.SetActive(false);
            spawnedWorkerSpawners.Add(go);
        }
    }

    public void CreateSecurityGuards(int count)
    {
        var factory = new EnemyRobotFactory(2);
        spawnedSecurityGuards.Clear();

        for (int i = 0; i < count; i++)
        {
            var go = PoolGet(securityGuardPrefab);
            var state = go.GetComponent<RobotStateController>();
            if (state != null)
            {
                state.Stats = factory.CreateRobot();
                state.Stats.RobotName = $"Security Guard {i + 1}";
            }
            go.SetActive(false);
            spawnedSecurityGuards.Add(go);
        }
    }

    public void CreateBoss()
    {
        float morality = EvilBossRules.ResolveCurrentMorality();
        GameObject selectedPrefab = SelectBossPrefab(morality);
        bool useEvilBoss = selectedPrefab != null && selectedPrefab != bossPrefab;
        if (EvilBossRules.ShouldReplaceBoss(morality, evilBossMoralityThreshold) && !useEvilBoss)
            Debug.LogError("[EnemiesSpawner] Morality calls for the Evil Boss but no Evil Boss prefab was found.", this);

        bossInstance = useEvilBoss ? CreateEvilBossInstance(selectedPrefab) : PoolGet(bossPrefab);
        bossIsEvil = useEvilBoss && bossInstance != null;

        if (bossInstance == null)
        {
            Debug.LogError("[EnemiesSpawner] No boss prefab assigned.", this);
            return;
        }

        var locomotion = bossInstance.GetComponent<RobotLocomotionController>();
        if (locomotion != null) locomotion.isPlayerControlled = false;

        var state = bossInstance.GetComponent<RobotStateController>();
        if (state != null)
        {
            if (bossIsEvil)
            {
                state.Stats = new EvilBossRobotFactory().CreateRobot();
            }
            else
            {
                var factory = new EnemyRobotFactory(3);
                state.Stats = factory.CreateRobot();
                state.Stats.RobotName = "BOSS 1";
            }
        }

        if (bossIsEvil)
        {
            bossInstance.name = EvilBossRules.RobotName;
            Debug.Log($"[EnemiesSpawner] Morality {morality:0.##} <= {evilBossMoralityThreshold:0.##}: the Evil Boss replaces the Boss.", bossInstance);
        }

        RoomWaypoint end = FindEndRoomWaypoint();
        bossInstance.transform.position = (end != null) ? end.WorldPos : Vector3.zero;
        bossInstance.SetActive(false);
    }

    /// <summary>
    /// Creates the boss at the authored end-room waypoint and activates it in place.
    /// </summary>
    public void SpawnBossAtEnd()
    {
        CreateBoss();
        if (bossInstance == null)
            return;

        RoomWaypoint end = FindEndRoomWaypoint();
        if (end == null)
        {
            Debug.LogError("[EnemiesSpawner] Cannot spawn boss: no end-room center waypoint was found.", this);
            return;
        }

        PositionForSpawn(bossInstance, end.WorldPos);
        InitializeRobot(bossInstance, RobotRole.Boss, end);
        Wake(bossInstance);
        AdmitLevelRobot(bossInstance, RobotRole.Boss, end);
        Debug.Log($"[EnemiesSpawner] Spawned boss at '{end.name}' in room '{end.parentRoom.name}'.", bossInstance);
    }

    private RoomWaypoint FindEndRoomWaypoint()
    {
        RoomWaypoint end = waypointService != null ? waypointService.GetEndPoint() : null;
        if (end != null)
            return end;

        return FindObjectsByType<RoomManager>(FindObjectsSortMode.None)
            .Where(room => room != null
                && room.roomProperties != null
                && room.roomProperties.usageType == UsageType.End)
            .SelectMany(room => room.GetWaypoints())
            .FirstOrDefault(waypoint => waypoint != null && waypoint.type == WaypointType.Center);
    }

    /// <summary>
    /// Spawns one stationary defender at the authored Work waypoint in every reception room.
    /// </summary>
    public void SpawnSecurityReceptionGuards()
    {
        spawnedSecurityReceptionGuards.RemoveAll(guard => guard == null);

        if (securityReceptionPrefab == null)
        {
            Debug.LogError("[EnemiesSpawner] No security reception prefab assigned.", this);
            return;
        }

        IEnumerable<RoomWaypoint> availableWaypoints = waypointService != null
            ? waypointService.GetAllWaypoints()
            : FindObjectsByType<RoomManager>(FindObjectsSortMode.None)
                .Where(room => room != null)
                .SelectMany(room => room.GetWaypoints());
        List<RoomWaypoint> receptionPosts = FindReceptionWorkWaypoints(availableWaypoints);
        if (receptionPosts.Count == 0)
        {
            Debug.LogWarning(
                "[EnemiesSpawner] No Reception room with exactly one Work waypoint was found.",
                this);
            return;
        }
        foreach (RoomWaypoint post in receptionPosts)
        {
            if (receptionGuardByPost.TryGetValue(post, out GameObject existing) && existing != null)
                continue;

            GameObject guard = PoolGet(securityReceptionPrefab);
            if (guard == null)
                continue;

            PositionForSpawn(guard, post.WorldPos);
            InitializeRobot(guard, RobotRole.SecurityReception, post);
            // The reception guard sleeps at the entrance (falls asleep when the player comes), unless the
            // player's morality is low enough to keep him on guard (RobotMoralityRules).
            SecurityReceptionFaintLock faintLock = guard.GetComponent<SecurityReceptionFaintLock>();
            if (faintLock == null)
                faintLock = guard.AddComponent<SecurityReceptionFaintLock>();
            faintLock.Configure();
            Wake(guard);
            AdmitLevelRobot(guard, RobotRole.SecurityReception, post);
            spawnedSecurityReceptionGuards.Add(guard);
            receptionGuardByPost[post] = guard;
            Debug.Log(
                $"[EnemiesSpawner] Spawned SecurityReception at '{post.name}' in room '{post.parentRoom.name}'.",
                guard);
        }
    }

    /// <summary>Populates robots whose existence is derived from generated room identities.</summary>
    public void SpawnDedicatedRoomRobots(int workerCollectorCount = 1, bool restAfterBatch = true)
    {
        SpawnSecurityReceptionGuards();

        RoomManager[] rooms = FindObjectsByType<RoomManager>(FindObjectsSortMode.None);
        RoomManager primaryGarage = rooms.FirstOrDefault(room => room != null
            && room.roomProperties != null
            && room.roomProperties.usageType == UsageType.POI
            && room.roomProperties.poiType == POIType.Garage
            && room.roomProperties.POISlot == 5);
        bool hasPairedConveyor = rooms.Any(room => room != null
            && room.roomProperties != null
            && room.roomProperties.usageType == UsageType.POI
            && room.roomProperties.poiType == POIType.Conveyor
            && room.roomProperties.POISlot == 6);

        if (primaryGarage == null || !hasPairedConveyor)
            return;

        WorkerCollectorGarageSpawnProvider provider =
            primaryGarage.GetComponentInChildren<WorkerCollectorGarageSpawnProvider>(true);
        if (provider == null)
        {
            Debug.LogError($"DedicatedRoomRobotSkipped room={primaryGarage.name} reason=MissingGarageSpawnProvider",
                primaryGarage);
            return;
        }

        int requestedCollectors = Mathf.Max(0, workerCollectorCount);
        int spawnedCollectors = provider.TrySpawnCollectors(requestedCollectors, restAfterBatch);
        Debug.Log($"DedicatedRoomPopulation receptions={receptionGuardByPost.Count} garages=1 "
            + $"collectors={spawnedCollectors}/{requestedCollectors}", this);
    }

    /// <summary>
    /// Returns the unique Work waypoint authored in each reception room.
    /// </summary>
    public static List<RoomWaypoint> FindReceptionWorkWaypoints(IEnumerable<RoomWaypoint> waypoints)
    {
        if (waypoints == null)
            return new List<RoomWaypoint>();

        var receptionGroups = waypoints
            .Where(waypoint => waypoint != null
                && waypoint.parentRoom != null
                && waypoint.parentRoom.roomProperties != null
                && waypoint.parentRoom.roomProperties.usageType == UsageType.POI
                && waypoint.parentRoom.roomProperties.poiType == POIType.Reception)
            .GroupBy(waypoint => waypoint.parentRoom);

        var posts = new List<RoomWaypoint>();
        foreach (var group in receptionGroups)
        {
            List<RoomWaypoint> workPoints = group
                .Where(waypoint => waypoint.type == WaypointType.Work)
                .ToList();
            if (workPoints.Count != 1)
            {
                Debug.LogError(
                    $"[EnemiesSpawner] Reception room '{group.Key.name}' requires exactly one Work waypoint, found {workPoints.Count}.",
                    group.Key);
                continue;
            }

            posts.Add(workPoints[0]);
        }

        return posts;
    }

    public void CreateAndSpawnSecurityGuard(RoomWaypoint spawnPos, SecurityMachine machine)
    {
        _ = machine;
        SpawnThroughPopulation(RobotRole.SecurityGuard, RobotSide.Enemy, RobotSpawnPlace.At(spawnPos),
            RobotSpawnReason.SecurityMachine);
    }

    private GameObject BuildSecurityGuard(RoomWaypoint spawnPos)
    {
        var prefab = securityGuardPrefab != null ? securityGuardPrefab : bossPrefab;
        if (prefab == null)
        {
            Debug.LogError("[EnemiesSpawner] No security guard prefab assigned.");
            return null;
        }

        var guard = PoolGet(prefab);
        guard.transform.position = spawnPos != null ? spawnPos.WorldPos : guard.transform.position;
        PrepareSkeleton(guard);
        InitializeRobot(guard, RobotRole.SecurityGuard, spawnPos);
        guard.SetActive(true);
        spawnedSecurityGuards.Add(guard);
        return guard;
    }

    /// <summary>
    /// Spawns a Worker or Security Guard that comes back as an ally of the run (see <see cref="RobotAllyRunRestorer"/>).
    /// It goes through the level's <see cref="RobotPopulation"/> as an ally.
    /// </summary>
    public GameObject SpawnAlly(RobotRole role, Vector3 position)
    {
        return SpawnThroughPopulation(role, RobotSide.Ally, RobotSpawnPlace.At(position), RobotSpawnReason.AllyRestored);
    }

    private GameObject BuildAlly(RobotRole role, Vector3 position)
    {
        bool isGuard = role == RobotRole.SecurityGuard;
        GameObject prefab = isGuard ? securityGuardPrefab : workerPrefab;
        GameObject robot = PoolGet(prefab);
        if (robot == null)
            return null;

        var state = robot.GetComponent<RobotStateController>();
        if (state != null)
        {
            state.Stats = isGuard ? new EnemyRobotFactory(2).CreateRobot() : new WorkerRobotFactory().CreateRobot();
            state.Stats.RobotName = isGuard ? "Ally Security Guard" : "Ally Worker";
        }

        robot.name = isGuard ? "Ally Security Guard" : "Ally Worker";
        PositionForSpawn(robot, position);
        InitializeRobot(robot, isGuard ? RobotRole.SecurityGuard : RobotRole.Worker);
        Wake(robot);
        return robot;
    }

    public void CreateAndSpawnFollowerGuard(RoomWaypoint spawnPos, FactoryAlarmStatus alarmStatus)
    {
        if (spawnPos == null)
        {
            Debug.LogWarning("[EnemiesSpawner] Cannot spawn follower: spawn position is null.");
            return;
        }

        followerAlarmStatus = alarmStatus;
        SpawnThroughPopulation(RobotRole.Follower, RobotSide.Enemy, RobotSpawnPlace.At(spawnPos), RobotSpawnReason.Alarm);
    }

    private GameObject BuildFollower(RoomWaypoint spawnPos)
    {
        if (spawnPos == null)
            return null;

        var factory = new EnemyRobotFactory(1);
        FactoryAlarmStatus alarmStatus = followerAlarmStatus;

        var go = PoolGet(followerGuardPrefab);
        if (go == null)
            return null;

        var state = go.GetComponent<RobotStateController>();
        if (state != null)
        {
            state.Stats = factory.CreateRobot();
            state.Stats.RobotName = $"Follower {spawnedFollowers.Count + 1}";
        }

        PositionForSpawn(go, spawnPos.WorldPos);
        InitializeRobot(go, RobotRole.Follower, spawnPos);
        Wake(go);

        var brain = go.GetComponent<RobotBrainNew>();
        if (brain != null)
        {
            Vector3 targetPosition = alarmStatus != null ? alarmStatus.LastPlayerPosition : Vector3.zero;
            if (targetPosition != Vector3.zero)
                waypointService?.UpdateClosestWaypointToPlayer(targetPosition);

            RoomWaypoint playerWaypoint = waypointService != null ? waypointService.ClosestWaypointToPlayer : null;
            if (playerWaypoint != null)
            {
                Vector3 dispatchPosition = targetPosition != Vector3.zero ? targetPosition : playerWaypoint.WorldPos;
                DispatchFollowerPerception(brain, playerWaypoint, dispatchPosition, "spawn_initial");
            }
        }

        spawnedFollowers.Add(go);
        return go;
    }

    public void SpreadEnemies()
    {
        var workerSpawnUses = new Dictionary<RoomWaypoint, int>();
        int activeWorkerCount = 0;
        foreach (var w in spawnedWorkers)
        {
            if (w == null)
                continue;

            var p = waypointService.GetWorkOrRestPoint();
            if (p == null)
            {
                Debug.LogWarning("[EnemiesSpawner] Cannot spawn worker: no work/rest waypoint available.", this);
                continue;
            }

            workerSpawnUses.TryGetValue(p, out int spawnUseIndex);
            workerSpawnUses[p] = spawnUseIndex + 1;
            PositionForSpawn(w, GetWorkerSpawnPosition(p, spawnUseIndex));
            InitializeRobot(w, RobotRole.Worker, p);
            Wake(w);
            AdmitLevelRobot(w, RobotRole.Worker, p);
            activeWorkerCount++;
        }

        Debug.Log($"[WorkerPopulation] Activated normal workers={activeWorkerCount}/{spawnedWorkers.Count}.", this);

        foreach (var ws in spawnedWorkerSpawners)
        {
            if (ws == null)
                continue;

            var p = waypointService.GetSpawningRoomWaypoint();
            if (p == null)
            {
                Debug.LogWarning("[EnemiesSpawner] Cannot spawn worker spawner: no Spawning POI waypoint available.", this);
                continue;
            }

            PositionForSpawn(ws, p.WorldPos);
            InitializeRobot(ws, RobotRole.WorkerSpawner, p);
            Wake(ws);
            AdmitLevelRobot(ws, RobotRole.WorkerSpawner, p);
        }

        foreach (var eg in spawnedSecurityGuards)
        {
            var p = waypointService.GetSecurityOrRestPoint();
            RobotEcosystemProbe.RecordSpawnReservationDecision(
                this,
                RobotRole.SecurityGuard,
                p,
                p != null ? "reserved_for_initial_guard_spawn" : "no_security_or_rest_spawn_point");
            if (p == null)
            {
                Debug.LogWarning("[EnemiesSpawner] Cannot spawn security guard: no security/rest waypoint available.", this);
                continue;
            }

            PositionForSpawn(eg, p.WorldPos);
            InitializeRobot(eg, RobotRole.SecurityGuard, p);
            Wake(eg);
            AdmitLevelRobot(eg, RobotRole.SecurityGuard, p);
        }

        if (bossInstance != null)
        {
            var p = waypointService.GetEndPoint();
            PositionForSpawn(bossInstance, (p != null) ? p.WorldPos : bossInstance.transform.position);
            InitializeRobot(bossInstance, RobotRole.Boss, p);
            Wake(bossInstance);
            AdmitLevelRobot(bossInstance, RobotRole.Boss, p);
        }
    }

    /// <summary>
    /// Registers a robot built and woken by the level setup (which prepares its robots before waking them).
    /// </summary>
    private void AdmitLevelRobot(GameObject go, RobotRole role, RoomWaypoint home)
    {
        population?.Track(go, role, RobotSide.Enemy, home, RobotSpawnReason.LevelSetup);
    }

    /// <summary>
    /// Every robot spawned after the level setup goes through the population; without one (no
    /// <see cref="Initialize"/>, e.g. in a test) the robot is built directly.
    /// </summary>
    private GameObject SpawnThroughPopulation(RobotRole role, RobotSide side, RobotSpawnPlace place, RobotSpawnReason reason)
    {
        return population != null
            ? population.Spawn(role, side, place, reason)
            : BuildRobot(role, side, place, reason);
    }

    /// <inheritdoc />
    public GameObject BuildRobot(RobotRole role, RobotSide side, RobotSpawnPlace place, RobotSpawnReason reason)
    {
        if (side == RobotSide.Ally)
        {
            Vector3 position = place.HasPosition ? place.Position : place.Waypoint != null ? place.Waypoint.WorldPos : Vector3.zero;
            return BuildAlly(role, position);
        }

        switch (role)
        {
            case RobotRole.Worker:
                return BuildWorker(place);
            case RobotRole.SecurityGuard:
                return BuildSecurityGuard(place.Waypoint);
            case RobotRole.Follower:
                return BuildFollower(place.Waypoint);
            case RobotRole.Boss:
                return BuildReplacementBoss();
            default:
                Debug.LogWarning($"[EnemiesSpawner] No builder for a {side} {role} ({reason}).", this);
                return null;
        }
    }

    private static Vector3 GetWorkerSpawnPosition(RoomWaypoint waypoint, int useIndex)
    {
        if (waypoint == null || useIndex <= 0)
            return waypoint != null ? waypoint.WorldPos : Vector3.zero;

        const float spacing = 1.25f;
        int ringIndex = (useIndex + 1) / 2;
        float direction = useIndex % 2 == 1 ? 1f : -1f;
        return waypoint.WorldPos + Vector3.right * spacing * ringIndex * direction;
    }

    /// <summary>Spawns a replacement Worker at a random work point, through the population.</summary>
    public void SpawnEnemyAtRandom()
    {
        SpawnThroughPopulation(RobotRole.Worker, RobotSide.Enemy, RobotSpawnPlace.Anywhere, RobotSpawnReason.Replacement);
    }

    /// <summary>
    /// A Worker at <paramref name="place"/>'s waypoint (its home, where it starts working), or at a random work
    /// point when no waypoint is given.
    /// </summary>
    private GameObject BuildWorker(RobotSpawnPlace place)
    {
        var go = PoolGet(workerPrefab);
        if (go == null)
            return null;

        RoomWaypoint home = place.Waypoint;
        Vector3 pos = home != null
            ? home.WorldPos
            : place.HasPosition ? place.Position : mapManager.GetRandomWorkPosition();
        PositionForSpawn(go, pos);
        InitializeRobot(go, RobotRole.Worker, home);
        Wake(go);

        spawnedWorkers.Add(go);
        return go;
    }

    /// <summary>
    /// Creates a replacement Boss (the caller releases the old one). Despite the historical name it never
    /// uses a random Work point (that put the Boss in the Worker room): it always stands in the end room.
    /// </summary>
    public void SpawnBossAtRandom()
    {
        SpawnThroughPopulation(RobotRole.Boss, RobotSide.Enemy, RobotSpawnPlace.Anywhere, RobotSpawnReason.Replacement);
    }

    private GameObject BuildReplacementBoss()
    {
        RoomWaypoint end = waypointService != null ? waypointService.GetEndPoint() : null;
        if (end == null)
        {
            Debug.LogError("[EnemiesSpawner] Cannot respawn the boss: no end-room waypoint was found.", this);
            return null;
        }

        GameObject go = PoolGet(bossPrefab);
        if (go == null)
            return null;

        PositionForSpawn(go, ResolveBossSpawnPosition(end, go.transform.position));
        InitializeRobot(go, RobotRole.Boss, end);
        Wake(go);

        bossInstance = go;
        bossIsEvil = false;
        return go;
    }

    /// <summary>
    /// Where the Boss (re)spawns: always its end-room waypoint; the fallback is used only without one.
    /// </summary>
    public static Vector3 ResolveBossSpawnPosition(RoomWaypoint endPoint, Vector3 fallback)
    {
        return endPoint != null ? endPoint.WorldPos : fallback;
    }

    private GameObject PoolGet(GameObject prefab)
    {
        if (prefab == null)
            return null;
        var go = ObjectPool.Instance.Get(prefab, enemiesParent);
        EnsureNewPipelineComponents(go);
        return go;
    }

    private void PositionForSpawn(GameObject go, Vector3 worldPos)
    {
        if (go == null) return;
        go.SetActive(false);
        go.transform.position = worldPos;
        PrepareSkeleton(go);
    }

    private static void Wake(GameObject go)
    {
        if (go == null)
            return;
        go.SetActive(true);
    }

    private void PrepareSkeleton(GameObject go)
    {
        // The JointBreaker lives on the puppet child: a root-only lookup left a recycled dead Boss in pieces.
        JointBreaker.RestoreOn(go);

        var bodyLimiter = go.GetComponent<BodyJointLimiter>();
        if (bodyLimiter != null)
        {
            bodyLimiter.RefreshJoints();
            bodyLimiter.enabled = true;
        }

        var legLimiter = go.GetComponent<LegJointLimiter>();
        if (legLimiter != null)
        {
            legLimiter.RefreshJoints();
            legLimiter.enabled = true;
        }
    }

    private void HandleAllMachinesOff()
    {
        // The Evil Boss ignores the factory going dark: it only falls once every factory robot is saved
        // (BossRagdollRule.DownEvilBoss).
        var hearts = FindObjectsByType<RobotHeartNew>(FindObjectsSortMode.None);
        foreach (var heart in hearts)
        {
            if (heart != null && heart.Role == RobotRole.Boss)
            {
                var state = heart.GetComponent<RobotStateController>();
                if (state != null)
                {
                    state.UpdateState(RobotState.Faint);
                    state.ApplyEnemyFaintPose();
                }
                break;
            }
        }
    }

    private void OnDestroy()
    {
        if (population != null)
        {
            population.Clear();
            RobotPopulation.ClearCurrent(population);
        }

        if (factoryManager != null)
            factoryManager.OnFactoryAllMachinesOff -= HandleAllMachinesOff;
        if (waypointService != null)
            waypointService.OnClosestWaypointToPlayerChanged -= HandleClosestWaypointToPlayerChanged;
    }

    private void HandleClosestWaypointToPlayerChanged(RoomWaypoint playerWaypoint, Vector2 playerPosition)
    {
        if (playerWaypoint == null || spawnedFollowers.Count == 0)
            return;
        if (followerAlarmStatus != null && followerAlarmStatus.CurrentAlarmState == AlarmState.Normal)
            return;

        for (int i = spawnedFollowers.Count - 1; i >= 0; i--)
        {
            var follower = spawnedFollowers[i];
            if (follower == null)
            {
                spawnedFollowers.RemoveAt(i);
                continue;
            }

            if (!follower.activeInHierarchy)
                continue;

            var brain = follower.GetComponent<RobotBrainNew>();
            if (brain == null || brain.Heart == null || brain.Heart.Role != RobotRole.Follower)
                continue;
            if (brain.Memory != null && brain.Memory.IsDead)
                continue;

            DispatchFollowerPerception(brain, playerWaypoint, playerPosition, "player_waypoint_changed");
        }
    }

    private void DispatchFollowerPerception(
        RobotBrainNew brain,
        RoomWaypoint playerWaypoint,
        Vector3 playerPosition,
        string source)
    {
        if (brain == null || playerWaypoint == null)
            return;

        RobotEcosystemProbe.RecordWaypointDecision(
            this,
            "FollowerPerception.PlayerWaypointDispatch",
            null,
            playerWaypoint,
            "source=" + source
                + " follower=" + brain.name
                + " playerPosition=" + playerPosition.ToString("F2"));

        RobotDomainEventBus.PublishPerceptionDispatch(
            brain,
            playerInDetectZone: true,
            playerInAttackZone: false,
            playerPosition: playerPosition,
            hasKnownPosition: true,
            playerWaypoint: playerWaypoint);
    }

    private void InitializeRobot(GameObject go, RobotRole role, RoomWaypoint lastVisited = null)
    {
        if (go == null)
            return;

        if (role == RobotRole.Worker
            && go.GetComponent<WorkerWorkAnimationController>() == null)
        {
            go.AddComponent<WorkerWorkAnimationController>();
        }

        MonoBehaviour owner = go.GetComponent<RobotBrainNew>();
        if (owner == null)
            owner = go.GetComponent<RobotHeartNew>();
        if (owner == null)
            owner = go.GetComponent<MonoBehaviour>();
        RobotEcosystemProbe.RecordSpawn(owner, role, lastVisited);

        var heart = go.GetComponent<RobotHeartNew>();
        if (heart != null)
        {
            heart.ConfigureRole(role, resetStack: true);
            if (heart.Role != role)
                Debug.LogWarning($"[EnemiesSpawner] RobotHeartNew on {go.name} failed role configuration. Expected={role} Actual={heart.Role}");
        }

        var brain = go.GetComponent<RobotBrainNew>();
        if (brain != null)
        {
            if (role == RobotRole.SecurityGuard && securityManager != null)
                securityManager.RegisterGuard(brain);
        }

        var bodyController = go.GetComponent<RobotBodyController>();
        if (bodyController != null)
        {
            if (waypointService != null)
            {
                bodyController.Initialize(
                    waypointService,
                    waypointService,
                    respawnService);
            }
            bodyController.SetIsBoss(role == RobotRole.Boss);
        }

        var maintenance = go.GetComponent<RobotBodyMaintenance>();
        if (maintenance != null && respawnService != null)
            maintenance.SetRespawnService(respawnService);

        var memory = go.GetComponent<RobotMemoryNew>();
        if (memory != null && lastVisited != null)
            memory.SetLastVisitedPoint(lastVisited);

        var memoryNew = go.GetComponent<RobotMemoryNew>();
        if (memoryNew != null)
        {
            var seedWaypoints = waypointService != null ? waypointService.GetAllWaypoints() : null;
            memoryNew.InitializeWaypointAvailability(seedWaypoints);
            // Spawn-time bootstrap: force an initial navigable map so BrainNew can start
            // the first work/rest cycle even if RoomWaypoint.IsAvailable defaults to false.
            if (seedWaypoints != null)
            {
                foreach (var waypoint in seedWaypoints)
                {
                    if (waypoint == null)
                        continue;
                    memoryNew.SetRoomWaypointAvailability(waypoint, true);
                }
            }
            if (lastVisited != null)
                memoryNew.SetLastVisitedPoint(lastVisited);

            if (role == RobotRole.Worker
                && lastVisited != null
                && (lastVisited.type == WaypointType.Work || lastVisited.type == WaypointType.Rest))
            {
                // Spawned directly in a machine room: start as connected, then Heart task completion
                // will release connection and trigger next cycle target.
                memoryNew.ChangeConnectionToMachine(true);
            }
        }

        // Attach a security badge to security robots and the boss so it can be stolen later.
        if ((role == RobotRole.SecurityGuard
                || role == RobotRole.SecurityReception
                || role == RobotRole.Boss)
            && securityBadgeSpawner != null)
        {
            Transform anchor = go.transform;
            var body = go.GetComponent<RobotBodyController>();
            if (body != null && body.BodyReference != null)
                anchor = body.BodyReference;
            var evilMovement = go.GetComponent<EvilBossMovementController>();
            if (evilMovement != null && evilMovement.BodyReference != null)
                anchor = evilMovement.BodyReference.transform;

            Vector3 badgeOffset = role == RobotRole.SecurityReception
                ? new Vector3(0.55f, 0.3f, 0f)
                : Vector3.zero;
            var badge = securityBadgeSpawner.SpawnBadge(anchor, badgeOffset);
            var inventory = go.GetComponent<Inventory>();
            if (badge != null && inventory != null)
            {
                inventory.SetItem(PickupType.SecurityBadge, badge);
                if (role == RobotRole.Boss)
                    Debug.Log($"[Boss] Security badge attached to '{go.name}' anchor='{anchor.name}'.", go);
            }
            else if (role == RobotRole.Boss)
            {
                Debug.LogWarning(
                    $"[Boss] Failed to attach security badge to '{go.name}' badge={(badge != null ? badge.name : "null")} inventory={(inventory != null ? inventory.name : "null")}.",
                    go);
            }
        }
    }

    /// <summary>
    /// The boss prefab for this morality: the Evil Boss at or below the threshold (when one exists), else the Boss.
    /// </summary>
    public GameObject SelectBossPrefab(float morality)
    {
        if (EvilBossRules.ShouldReplaceBoss(morality, evilBossMoralityThreshold))
        {
            GameObject evil = ResolveEvilBossPrefab();
            if (evil != null)
                return evil;
        }

        return bossPrefab;
    }

    private GameObject ResolveEvilBossPrefab()
    {
        if (evilBossPrefab == null)
            evilBossPrefab = Resources.Load<GameObject>(EvilBossRules.ResourcePath);
        return evilBossPrefab;
    }

    /// <summary>
    /// The Evil Boss runs on the player's rig with its own AI: it must not get the worker
    /// Heart/Brain/Memory pipeline that <see cref="PoolGet"/> adds to the other robots.
    /// </summary>
    private GameObject CreateEvilBossInstance(GameObject prefab)
    {
        if (prefab == null)
            return null;
        return ObjectPool.Instance.Get(prefab, enemiesParent);
    }

    private static void EnsureNewPipelineComponents(GameObject go)
    {
        if (go == null)
            return;

        if (go.GetComponent<RobotMemoryNew>() == null)
            go.AddComponent<RobotMemoryNew>();
        if (go.GetComponent<RobotHeartNew>() == null)
            go.AddComponent<RobotHeartNew>();
        if (go.GetComponent<RobotBrainNew>() == null)
            go.AddComponent<RobotBrainNew>();
    }

}

/// <summary>
/// Plays the normal worker's arm-only animation while it is attached to a work machine.
/// </summary>
[DisallowMultipleComponent]
public sealed class WorkerWorkAnimationController : MonoBehaviour
{
    [SerializeField] private Animator animator;
    [SerializeField] private RobotHeartNew heart;
    [SerializeField] private RobotMemoryNew memory;
    [SerializeField] private RobotStateController stateController;
    [SerializeField, Min(0f)] private float transitionDuration = 0.15f;

    private static readonly int WorkStateHash = Animator.StringToHash("Base Layer.WorkerArmsWork");
    private static readonly int IdleStateHash = Animator.StringToHash("Base Layer.Idle_Master");

    private bool isPlayingWorkAnimation;
    private bool missingStateReported;
    private WorkerSlotReturn slotReturn;

    private void Awake()
    {
        ResolveReferences();
    }

    private void OnEnable()
    {
        ResolveReferences();
        isPlayingWorkAnimation = false;
    }

    private void Update()
    {
        bool shouldPlay = ShouldPlayWorkAnimation();
        if (shouldPlay == isPlayingWorkAnimation || animator == null)
            return;

        int targetState = shouldPlay ? WorkStateHash : IdleStateHash;
        if (!animator.HasState(0, targetState))
        {
            if (!missingStateReported)
            {
                Debug.LogWarning(
                    $"[WorkerWorkAnimation] Animator on '{name}' is missing the requested work or idle state.",
                    this);
                missingStateReported = true;
            }
            return;
        }

        animator.CrossFade(targetState, transitionDuration, 0);
        isPlayingWorkAnimation = shouldPlay;
    }

    private bool ShouldPlayWorkAnimation()
    {
        if (heart == null || heart.Role != RobotRole.Worker)
            return false;
        if (memory == null || !memory.IsConnectedToMachine)
            return false;
        if (stateController == null || stateController.CurrentState != RobotState.Alive)
            return false;
        // Moved out of its work slot (grabbed, pushed...): no work animation until it is back.
        if (slotReturn != null && slotReturn.IsAwayFromSlot)
            return false;

        RobotTask currentTask = heart.CurrentTask;
        return currentTask != null && currentTask.Type == RobotTaskType.WorkAtMachine;
    }

    /// <summary>
    /// Links the component that tracks whether the worker is out of its work slot.
    /// </summary>
    public void BindSlotReturn(WorkerSlotReturn source)
    {
        slotReturn = source;
    }

    private void ResolveReferences()
    {
        if (slotReturn == null)
            slotReturn = GetComponent<WorkerSlotReturn>();
        if (animator == null)
            animator = GetComponentInChildren<Animator>(true);
        if (heart == null)
            heart = GetComponent<RobotHeartNew>();
        if (memory == null)
            memory = GetComponent<RobotMemoryNew>();
        if (stateController == null)
            stateController = GetComponent<RobotStateController>();
    }
}

/// <summary>
/// Keeps the Level 3 reception defender faint without blocking damage or death.
/// </summary>
[DisallowMultipleComponent]
public class SecurityReceptionFaintLock : MonoBehaviour
{
    private RobotStateController stateController;
    private EnergyBot energyBot;
    private RobotBodyController bodyController;
    private RobotAttackController attackController;
    private RobotBrainNew brain;
    private FollowPlayerTriggerHandler[] perceptionHandlers;
    private bool configured;
    private bool triggered;
    private bool dead;

    public bool IsLocked => configured && triggered && !dead;

    private void Awake()
    {
        ResolveReferences();
    }

    private void OnEnable()
    {
        ResolveReferences();
        Subscribe();
        if (configured && triggered && !dead)
            ApplyFaintLock();
    }

    private void OnDisable()
    {
        Unsubscribe();
    }

    /// <summary>
    /// Arms this robot to faint permanently when the player is first detected.
    /// </summary>
    public void Configure()
    {
        configured = true;
        triggered = false;
        dead = false;
        ResolveReferences();
        Subscribe();
        energyBot?.SetStats(stateController != null ? stateController.Stats : null);
        energyBot?.SetAutoRecharge(false);
        bodyController?.StopMovement();
        attackController?.StopAttacking();
    }

    /// <summary>
    /// Depletes the robot's energy and locks it in the faint state until death.
    /// </summary>
    public void TriggerFaint()
    {
        if (!configured || triggered || dead)
            return;

        triggered = true;
        ApplyFaintLock();
    }

    private void HandleStateChanged(RobotState state)
    {
        if (state == RobotState.Dead)
        {
            dead = true;
            attackController?.StopAttacking();
            return;
        }

        if (configured && triggered && !dead && state != RobotState.Faint)
            ApplyFaintLock();
    }

    private void ApplyFaintLock()
    {
        if (stateController == null || stateController.CurrentState == RobotState.Dead)
        {
            dead = stateController != null && stateController.CurrentState == RobotState.Dead;
            return;
        }

        if (energyBot != null)
        {
            energyBot.SetStats(stateController.Stats);
            energyBot.SetAutoRecharge(false);
            energyBot.SetCurrentEnergy(0f);
        }
        else if (stateController.Stats != null)
        {
            stateController.Stats.CurrentEnergy = 0f;
        }
        bodyController?.StopMovement();
        attackController?.StopAttacking();

        if (brain != null)
            brain.enabled = false;

        if (perceptionHandlers != null)
        {
            foreach (FollowPlayerTriggerHandler handler in perceptionHandlers)
            {
                if (handler != null)
                    handler.enabled = false;
            }
        }

        if (stateController.CurrentState != RobotState.Faint)
            stateController.UpdateState(RobotState.Faint);

        stateController.ApplyEnemyFaintPose();
    }

    private void ResolveReferences()
    {
        stateController ??= GetComponent<RobotStateController>();
        energyBot ??= GetComponent<EnergyBot>();
        bodyController ??= GetComponent<RobotBodyController>();
        attackController ??= GetComponent<RobotAttackController>();
        brain ??= GetComponent<RobotBrainNew>();
        perceptionHandlers ??= GetComponentsInChildren<FollowPlayerTriggerHandler>(true);
    }

    private void Subscribe()
    {
        if (stateController == null)
            return;

        stateController.OnStateChanged -= HandleStateChanged;
        stateController.OnStateChanged += HandleStateChanged;
    }

    private void Unsubscribe()
    {
        if (stateController != null)
            stateController.OnStateChanged -= HandleStateChanged;
    }
}

