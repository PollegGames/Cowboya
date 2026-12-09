using System;
using System.Collections;
using UnityEngine;

/// <summary>Which free cubes a laboratory chute drops.</summary>
public enum LaboratoryCubeSpawnerRole {
    /// <summary>Spawn-room chute: white cubes, plus colored cubes while no colored-cube room chute is active.</summary>
    SpawnRoom = 0,
    /// <summary>Colored-cube room chute: colored cubes only. Active only once that room is unlocked.</summary>
    ColorRoom = 1
}

/// <summary>
/// Presents the free cubes owned by one laboratory visit as loose physics objects.
/// </summary>
[DisallowMultipleComponent]
public sealed class LaboratoryCollectedCubeSpawner : MonoBehaviour {
    private static readonly LaboratoryCubeType[] SpawnOrder = {
        LaboratoryCubeType.White,
        LaboratoryCubeType.MaxHealth,
        LaboratoryCubeType.MaxEnergy,
        LaboratoryCubeType.EnergyRecharge,
        LaboratoryCubeType.AttackDamage
    };

    [Tooltip("Spawn Room: white cubes, and colored cubes until the colored-cube room has its own chute. "
        + "Color Room: colored cubes only.")]
    [SerializeField] private LaboratoryCubeSpawnerRole role = LaboratoryCubeSpawnerRole.SpawnRoom;

    [Header("Cube Prefabs")]
    [SerializeField] private CubePickup whiteCubePrefab;
    [SerializeField] private CubePickup maxHealthCubePrefab;
    [SerializeField] private CubePickup maxEnergyCubePrefab;
    [SerializeField] private CubePickup energyRechargeCubePrefab;
    [SerializeField] private CubePickup attackDamageCubePrefab;

    [Header("Drop")]
    [SerializeField] private Transform spawnOrigin;
    [SerializeField] private Transform spawnedCubeParent;
    [SerializeField, Min(0f)] private float fallHeight = 2f;
    [SerializeField, Min(0f)] private float horizontalScatter = 0.25f;
    [Tooltip("Spawn cubes on the player's depth (Z) so they are drawn in front of the room. "
        + "When off, or when no player is found, Spawn Depth is used.")]
    [SerializeField] private bool matchPlayerDepth = true;
    [SerializeField] private float spawnDepth = 0.01f;
    [SerializeField, Min(0f)] private float spawnIntervalSeconds = 0.08f;

    private readonly int[] remainingSnapshotCounts = new int[SpawnOrder.Length];
    private Coroutine spawnRoutine;
    private int initializedVisitId = -1;
    private int nextTypeIndex;
    private long snapshotCubeCount;
    private long spawnedCubeCount;
    private bool isSpawning;

    public int InitializedVisitId => initializedVisitId;
    public long SnapshotCubeCount => snapshotCubeCount;
    public long SpawnedCubeCount => spawnedCubeCount;
    public long RemainingCubeCount => Math.Max(0L, snapshotCubeCount - spawnedCubeCount);
    public bool IsSpawning => isSpawning;

    /// <summary>
    /// Assigns the exact cube prefabs and presentation settings used by this chute.
    /// </summary>
    public void Configure(
        Transform origin,
        Transform cubeParent,
        CubePickup whitePrefab,
        CubePickup maxHealthPrefab,
        CubePickup maxEnergyPrefab,
        CubePickup energyRechargePrefab,
        CubePickup attackDamagePrefab,
        float intervalSeconds = 0.08f,
        float height = 2f,
        float scatter = 0.25f,
        float depth = 0.01f) {
        spawnOrigin = origin;
        spawnedCubeParent = cubeParent;
        whiteCubePrefab = whitePrefab;
        maxHealthCubePrefab = maxHealthPrefab;
        maxEnergyCubePrefab = maxEnergyPrefab;
        energyRechargeCubePrefab = energyRechargePrefab;
        attackDamageCubePrefab = attackDamagePrefab;
        spawnIntervalSeconds = Mathf.Max(0f, intervalSeconds);
        fallHeight = Mathf.Max(0f, height);
        horizontalScatter = Mathf.Max(0f, scatter);
        spawnDepth = depth;
    }

    /// <summary>
    /// Snapshots and presents all laboratory-free cubes for the active visit.
    /// Repeating the same visit does not create another snapshot or duplicate cubes.
    /// </summary>
    public bool InitializeForVisit(LaboratoryProgress progress, int visitId) {
        if (progress == null) {
            Debug.LogError(
                $"{nameof(LaboratoryCollectedCubeSpawner)} requires laboratory progress.",
                this);
            return false;
        }

        if (visitId < 0
            || !progress.HasActiveVisit
            || progress.ActiveVisitId != visitId) {
            Debug.LogError(
                $"{nameof(LaboratoryCollectedCubeSpawner)} can only initialize for "
                + "the active laboratory visit.",
                this);
            return false;
        }

        if (initializedVisitId == visitId) {
            ResumeSnapshotIfNeeded();
            return true;
        }

        int[] snapshot = new int[SpawnOrder.Length];
        long snapshotTotal = 0L;
        bool hasMissingPrefab = false;
        bool colorRoomChuteActive = role == LaboratoryCubeSpawnerRole.SpawnRoom && IsColorRoomChuteActive();
        for (int i = 0; i < SpawnOrder.Length; i++) {
            int count = Presents(SpawnOrder[i], colorRoomChuteActive)
                ? Math.Max(0, progress.GetLaboratoryFreeCubeCount(SpawnOrder[i]))
                : 0;
            snapshot[i] = count;
            snapshotTotal += count;

            if (count > 0 && GetPrefab(SpawnOrder[i]) == null) {
                hasMissingPrefab = true;
                Debug.LogError(
                    $"{nameof(LaboratoryCollectedCubeSpawner)} is missing the "
                    + $"{SpawnOrder[i]} cube prefab required by visit {visitId}.",
                    this);
            }
        }

        if (hasMissingPrefab) {
            return false;
        }

        StopSpawnRoutine();
        Array.Copy(snapshot, remainingSnapshotCounts, snapshot.Length);
        initializedVisitId = visitId;
        nextTypeIndex = 0;
        snapshotCubeCount = snapshotTotal;
        spawnedCubeCount = 0L;

        Transform origin = spawnOrigin != null ? spawnOrigin : transform;
        Debug.Log(
            $"[Laboratory] Collected cubes for visit {visitId}: white {snapshot[0]}, health {snapshot[1]}, "
            + $"energy {snapshot[2]}, recharge {snapshot[3]}, force {snapshot[4]}. "
            + $"Drop point {origin.position + Vector3.up * fallHeight}, depth {ResolveSpawnDepth()} "
            + $"(active={isActiveAndEnabled}).",
            this);

        ResumeSnapshotIfNeeded();
        return true;
    }

    public LaboratoryCubeSpawnerRole Role => role;

    /// <summary>Sets which cubes this chute drops. Takes effect at the next visit snapshot.</summary>
    public void SetRole(LaboratoryCubeSpawnerRole spawnerRole) {
        role = spawnerRole;
    }

    /// <summary>Whether this chute drops cubes of the given type.</summary>
    public bool Presents(LaboratoryCubeType type, bool colorRoomChuteActive) {
        if (role == LaboratoryCubeSpawnerRole.ColorRoom) {
            return type != LaboratoryCubeType.White;
        }

        return type == LaboratoryCubeType.White || !colorRoomChuteActive;
    }

    /// <summary>
    /// Puts a cube that fell out of the level back on this chute's drop point. The same cube
    /// object is moved, so nothing is created or destroyed and the laboratory counts stay unchanged.
    /// </summary>
    public bool RespawnFallenCube(CubePickup cube) {
        if (cube == null) {
            return false;
        }

        cube.transform.SetPositionAndRotation(ComputeDropPosition(), GetPrefabRotation(cube));
        Rigidbody2D body = cube.GetComponent<Rigidbody2D>();
        if (body != null) {
            body.position = cube.transform.position;
            body.rotation = cube.transform.eulerAngles.z;
        }

        PrepareAsFreeCube(cube);
        return true;
    }

    /// <summary>
    /// Laboratory resource type of a cube: colored cubes carry a <see cref="CubeUpgrade"/>, the others are white.
    /// </summary>
    public static bool TryResolveCubeType(CubePickup cube, out LaboratoryCubeType type) {
        type = LaboratoryCubeType.White;
        if (cube == null) {
            return false;
        }

        CubeUpgrade upgrade = cube.GetComponent<CubeUpgrade>();
        if (upgrade == null) {
            return true;
        }

        switch (upgrade.UpgradeType) {
            case CubeUpgradeType.MaxHealth:
                type = LaboratoryCubeType.MaxHealth;
                return true;
            case CubeUpgradeType.MaxEnergy:
                type = LaboratoryCubeType.MaxEnergy;
                return true;
            case CubeUpgradeType.EnergyRecharge:
                type = LaboratoryCubeType.EnergyRecharge;
                return true;
            case CubeUpgradeType.AttackDamage:
                type = LaboratoryCubeType.AttackDamage;
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// The active chute a fallen cube of this type goes back to: the chute that drops this type
    /// (the colored-cube room chute for colored cubes once it is active), else any active chute.
    /// </summary>
    public static LaboratoryCollectedCubeSpawner FindRespawnSpawner(LaboratoryCubeType type) {
        LaboratoryCollectedCubeSpawner[] spawners =
            FindObjectsByType<LaboratoryCollectedCubeSpawner>(FindObjectsInactive.Exclude, FindObjectsSortMode.InstanceID);
        bool colorRoomChuteActive = false;
        foreach (LaboratoryCollectedCubeSpawner spawner in spawners) {
            if (spawner.role == LaboratoryCubeSpawnerRole.ColorRoom) {
                colorRoomChuteActive = true;
                break;
            }
        }

        LaboratoryCollectedCubeSpawner fallback = null;
        foreach (LaboratoryCollectedCubeSpawner spawner in spawners) {
            if (spawner.Presents(type, colorRoomChuteActive)) {
                return spawner;
            }

            if (fallback == null) {
                fallback = spawner;
            }
        }

        return fallback;
    }

    /// <summary>
    /// Drops one non-cube item (Junk, cartridge) from this chute, as a loose physics object.
    /// </summary>
    public GameObject DropItem(GameObject prefab) {
        if (prefab == null) {
            return null;
        }

        GameObject item = Instantiate(prefab, ComputeDropPosition(), prefab.transform.rotation, spawnedCubeParent);
        item.name = prefab.name;
        TargetJoint2D targetJoint = item.GetComponent<TargetJoint2D>();
        if (targetJoint != null) {
            targetJoint.enabled = false;
        }

        Rigidbody2D body = item.GetComponent<Rigidbody2D>();
        if (body != null) {
            body.bodyType = RigidbodyType2D.Dynamic;
            body.simulated = true;
            body.linearVelocity = Vector2.zero;
            body.WakeUp();
        }

        return item;
    }

    private Vector3 ComputeDropPosition() {
        Transform origin = spawnOrigin != null ? spawnOrigin : transform;
        Vector3 position = origin.position;
        position += Vector3.up * fallHeight;
        position += Vector3.right * UnityEngine.Random.Range(-horizontalScatter, horizontalScatter);
        position.z = ResolveSpawnDepth();
        return position;
    }

    private Quaternion GetPrefabRotation(CubePickup cube) {
        if (TryResolveCubeType(cube, out LaboratoryCubeType type)) {
            CubePickup prefab = GetPrefab(type);
            if (prefab != null) {
                return prefab.transform.rotation;
            }
        }

        return Quaternion.identity;
    }

    private bool IsColorRoomChuteActive() {
        LaboratoryCollectedCubeSpawner[] spawners =
            FindObjectsByType<LaboratoryCollectedCubeSpawner>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        foreach (LaboratoryCollectedCubeSpawner spawner in spawners) {
            // A locked room is deactivated, which hides its chute.
            if (spawner != this && spawner.gameObject.activeInHierarchy && spawner.role == LaboratoryCubeSpawnerRole.ColorRoom) {
                return true;
            }
        }

        return false;
    }

    private void OnEnable() {
        ResumeSnapshotIfNeeded();
    }

    private void OnDisable() {
        StopSpawnRoutine();
    }

    private void ResumeSnapshotIfNeeded() {
        if (!isActiveAndEnabled || isSpawning || RemainingCubeCount <= 0L) {
            return;
        }

        isSpawning = true;
        spawnRoutine = StartCoroutine(SpawnSnapshotRoutine(initializedVisitId));
    }

    private IEnumerator SpawnSnapshotRoutine(int visitId) {
        while (isActiveAndEnabled && initializedVisitId == visitId) {
            if (!TrySpawnNextCube()) {
                break;
            }

            if (spawnIntervalSeconds > 0f) {
                yield return new WaitForSeconds(spawnIntervalSeconds);
            }
            else {
                yield return null;
            }
        }

        isSpawning = false;
        spawnRoutine = null;
    }

    private bool TrySpawnNextCube() {
        if (!TryFindNextTypeIndex(out int typeIndex)) {
            return false;
        }

        LaboratoryCubeType type = SpawnOrder[typeIndex];
        CubePickup prefab = GetPrefab(type);
        if (prefab == null) {
            Debug.LogError(
                $"{nameof(LaboratoryCollectedCubeSpawner)} lost its {type} cube prefab "
                + "while presenting the visit snapshot.",
                this);
            return false;
        }

        Vector3 spawnPosition = ComputeDropPosition();

        CubePickup cube = Instantiate(
            prefab,
            spawnPosition,
            prefab.transform.rotation,
            spawnedCubeParent);
        PrepareAsFreeCube(cube);

        remainingSnapshotCounts[typeIndex]--;
        nextTypeIndex = (typeIndex + 1) % SpawnOrder.Length;
        spawnedCubeCount++;
        return true;
    }

    private float ResolveSpawnDepth() {
        if (!matchPlayerDepth) {
            return spawnDepth;
        }

        GameObject player = GameObject.FindWithTag("Player");
        if (player != null) {
            return player.transform.position.z;
        }

        StaticLevelSpawnPoint playerSpawn = FindFirstObjectByType<StaticLevelSpawnPoint>();
        return playerSpawn != null ? playerSpawn.transform.position.z : spawnDepth;
    }

    private bool TryFindNextTypeIndex(out int typeIndex) {
        for (int offset = 0; offset < SpawnOrder.Length; offset++) {
            int index = (nextTypeIndex + offset) % SpawnOrder.Length;
            if (remainingSnapshotCounts[index] > 0) {
                typeIndex = index;
                return true;
            }
        }

        typeIndex = -1;
        return false;
    }

    private CubePickup GetPrefab(LaboratoryCubeType type) {
        switch (type) {
            case LaboratoryCubeType.White:
                return whiteCubePrefab;
            case LaboratoryCubeType.MaxHealth:
                return maxHealthCubePrefab;
            case LaboratoryCubeType.MaxEnergy:
                return maxEnergyCubePrefab;
            case LaboratoryCubeType.EnergyRecharge:
                return energyRechargeCubePrefab;
            case LaboratoryCubeType.AttackDamage:
                return attackDamageCubePrefab;
            default:
                return null;
        }
    }

    private static void PrepareAsFreeCube(CubePickup cube) {
        if (cube == null) {
            return;
        }

        TargetJoint2D targetJoint = cube.GetComponent<TargetJoint2D>();
        if (targetJoint != null) {
            targetJoint.enabled = false;
        }

        Rigidbody2D body = cube.GetComponent<Rigidbody2D>();
        if (body == null) {
            return;
        }

        body.bodyType = RigidbodyType2D.Dynamic;
        body.simulated = true;
        body.linearVelocity = Vector2.zero;
        body.angularVelocity = 0f;
        body.WakeUp();
    }

    private void StopSpawnRoutine() {
        if (spawnRoutine != null) {
            StopCoroutine(spawnRoutine);
            spawnRoutine = null;
        }

        isSpawning = false;
    }
}
