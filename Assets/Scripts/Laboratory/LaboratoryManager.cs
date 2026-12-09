using UnityEngine;

/// <summary>
/// Creates the laboratory-only DocBot instance and owns the atomic lifetime of
/// one recurring laboratory visit.
/// </summary>
[DisallowMultipleComponent]
public sealed class LaboratoryManager : MonoBehaviour {
    [SerializeField] private DocBotController docBotPrefab;
    [SerializeField] private Transform docBotSpawnPoint;
    [SerializeField] private CubePickup whiteCubePrefab;
    [SerializeField] private LaboratoryCollectedCubeSpawner collectedCubeSpawner;

    private static LaboratoryManager activeInstance;

    private LaboratoryProgress progress;
    private DocBotController docBotInstance;
    private int visitId = -1;
    private bool visitInitialized;
    private bool visitFinalized;

    public static LaboratoryManager ActiveInstance => activeInstance;
    public LaboratoryProgress Progress => progress;
    public DocBotController DocBotInstance => docBotInstance;
    public bool VisitInitialized => visitInitialized;
    public bool VisitFinalized => visitFinalized;

    /// <summary>
    /// Assigns the laboratory assets and the room-authored centre spawn point.
    /// </summary>
    public void Configure(
        DocBotController scientistPrefab,
        Transform spawnPoint,
        CubePickup rewardPrefab) {
        docBotPrefab = scientistPrefab;
        docBotSpawnPoint = spawnPoint;
        whiteCubePrefab = rewardPrefab;
    }

    private void Awake() {
        if (activeInstance != null && activeInstance != this) {
            Debug.LogError("Only one LaboratoryManager may be active in a laboratory visit.", this);
            enabled = false;
            return;
        }

        activeInstance = this;
    }

    private void Start() {
        // The sandbox laboratory (test mode) also offers the Wheels and Boxing cartridges.
        if (RunProgressManager.Instance != null && RunProgressManager.Instance.IsSandboxLaboratory) {
            LaboratoryTestCubeSeeder.SpawnTestCartridgesInScene();
        }

        InitializeVisit();
    }

    private void OnDestroy() {
        if (activeInstance == this) {
            activeInstance = null;
        }
    }

    /// <summary>
    /// Initializes the visit once. This is public for deterministic setup tests and
    /// for a future SceneInitiator-owned orchestration path.
    /// </summary>
    public bool InitializeVisit() {
        if (visitInitialized) {
            return true;
        }

        if (docBotPrefab == null || docBotSpawnPoint == null) {
            Debug.LogError("LaboratoryManager requires a DocBot prefab and spawn point.", this);
            return false;
        }

        ResolveProgress();
        if (progress == null) {
            Debug.LogError("LaboratoryManager could not resolve LaboratoryProgress.", this);
            return false;
        }

        visitId = ResolveVisitId();
        if (progress.HasActiveVisit && progress.ActiveVisitId != visitId) {
            Debug.LogError(
                $"LaboratoryManager found active visit {progress.ActiveVisitId} "
                + $"while initializing visit {visitId}.",
                this);
            return false;
        }

        if (!progress.HasActiveVisit && !progress.TryBeginVisit(visitId)) {
            Debug.LogError($"LaboratoryManager could not begin visit {visitId}.", this);
            return false;
        }

        docBotInstance = Instantiate(
            docBotPrefab,
            docBotSpawnPoint.position,
            docBotSpawnPoint.rotation,
            transform);
        docBotInstance.name = "DocBot";
        docBotInstance.InitializeForVisit(progress);

        if (progress.AvailableWhiteCubeCount > 0) {
            PresentOneWhiteCube();
        }

        if (progress.AvailableBonusRewardKind != ScientistRewardKind.None) {
            PresentBonusReward();
        }

        PresentCollectedCubes();
        StartCoroutine(DropCollectedItems());

        visitInitialized = true;
        LogVisitStatus();
        return true;
    }

    private void LogVisitStatus() {
        string machine = !progress.HasVisitedLaboratory
            ? "white-cube machine off until the next visit"
            : progress.TryGetNextRoomToUnlock(out LaboratoryRoomId nextRoom, out int cost)
                ? $"white-cube machine {progress.WhiteCubeMachineBank}/{cost} for room {nextRoom}"
                : "every room unlocked";
        Debug.Log($"[Laboratory] Visit {visitId} started: {machine}.", this);
    }

    /// <summary>
    /// Finalizes the active manager when leaving a laboratory. Outside a laboratory
    /// run step this method intentionally succeeds without doing work.
    /// </summary>
    public static bool TryFinalizeActiveVisit(Collider2D playerCollider) {
        _ = playerCollider;
        RunProgressManager runProgress = RunProgressManager.Instance;
        if (runProgress != null
            && runProgress.CurrentStepKind != RunStepKind.Laboratory) {
            return true;
        }

        LaboratoryManager manager = activeInstance;
        if (manager == null) {
            manager = FindFirstObjectByType<LaboratoryManager>();
        }

        if (manager == null) {
            if (runProgress == null) {
                return true;
            }

            Debug.LogError("Laboratory exit was requested without an active LaboratoryManager.");
            return false;
        }

        return manager.TryFinalizeVisit();
    }

    /// <summary>
    /// Atomically commits visit-dependent scientist consequences exactly once.
    /// </summary>
    public bool TryFinalizeVisit() {
        if (visitFinalized) {
            return true;
        }

        if (!visitInitialized && !InitializeVisit()) {
            return false;
        }

        if (!progress.TryFinalizeVisit()) {
            bool alreadyFinalized = !progress.HasActiveVisit
                && progress.LastFinalizedVisitId == visitId;
            visitFinalized = alreadyFinalized;
            return alreadyFinalized;
        }

        visitFinalized = true;
        if (progress.TryGetRoomUnlockedAtLastFinalize(out LaboratoryRoomId unlockedRoom)) {
            Debug.Log(
                $"[Laboratory] Room {unlockedRoom} unlocked for the next visit. "
                + $"White cubes left in the machine: {progress.WhiteCubeMachineBank}.",
                this);
        }
        return true;
    }

    private void PresentOneWhiteCube() {
        if (whiteCubePrefab == null || docBotInstance == null || docBotInstance.ItemHolder == null) {
            Debug.LogWarning("A white cube reward is pending but its prefab or DocBot hand holder is missing.", this);
            return;
        }

        if (!docBotInstance.ItemHolder.TryPresentWhiteCube(whiteCubePrefab)) {
            Debug.LogWarning("DocBot could not present the pending white cube in either hand.", this);
            return;
        }

        CubePickup cube = docBotInstance.ItemHolder.PresentedWhiteCube;
        LaboratoryWhiteCubeReward reward = cube.GetComponent<LaboratoryWhiteCubeReward>();
        if (reward == null) {
            reward = cube.gameObject.AddComponent<LaboratoryWhiteCubeReward>();
        }
        reward.Configure(progress);
    }

    /// <summary>DocBot holds out the colored cube or cartridge earned with the Junk of the previous visit.</summary>
    private void PresentBonusReward() {
        if (docBotInstance == null || docBotInstance.ItemHolder == null) {
            return;
        }

        GameObject prefab = progress.AvailableBonusRewardKind == ScientistRewardKind.Cartridge
            ? LaboratoryItemPrefabs.LoadCartridge((ModificationId)progress.AvailableBonusRewardValue)
            : LaboratoryItemPrefabs.LoadCube((LaboratoryCubeType)progress.AvailableBonusRewardValue);
        if (!docBotInstance.ItemHolder.TryPresentBonusItem(prefab, out GameObject item)) {
            Debug.LogWarning(
                $"DocBot could not hold out its {progress.AvailableBonusRewardKind} reward: it goes to the laboratory.",
                this);
            progress.TryClaimAvailableBonusReward();
            return;
        }

        item.AddComponent<LaboratoryBonusReward>().Configure(progress, docBotInstance.ItemHolder);
        Debug.Log($"[Laboratory] DocBot holds out a {progress.AvailableBonusRewardKind} ({item.name}).", this);
    }

    /// <summary>
    /// Drops the laboratory's Junk and owned cartridges from the spawn-room chute, after the cubes.
    /// </summary>
    private System.Collections.IEnumerator DropCollectedItems() {
        LaboratoryCollectedCubeSpawner chute = FindSpawnRoomChute();
        if (chute == null) {
            yield break;
        }

        var prefabs = new System.Collections.Generic.List<GameObject>();
        for (int variant = 1; variant <= LaboratoryProgress.JunkVariantCount; variant++) {
            int count = progress.GetStoredJunkCount((JunkVariant)variant);
            GameObject junk = count > 0 ? LaboratoryItemPrefabs.LoadJunk((JunkVariant)variant) : null;
            for (int i = 0; junk != null && i < count; i++) {
                prefabs.Add(junk);
            }
        }

        foreach (ModificationId cartridge in progress.GetOwnedCartridges()) {
            GameObject prefab = LaboratoryItemPrefabs.LoadCartridge(cartridge);
            if (prefab != null) {
                prefabs.Add(prefab);
            }
        }

        if (prefabs.Count == 0) {
            yield break;
        }

        // Let the cubes fall first.
        while (chute != null && chute.IsSpawning) {
            yield return null;
        }

        foreach (GameObject prefab in prefabs) {
            if (chute == null) {
                yield break;
            }

            chute.DropItem(prefab);
            yield return new WaitForSeconds(0.1f);
        }

        Debug.Log($"[Laboratory] {prefabs.Count} Junk/cartridge(s) dropped from the spawn-room chute.", this);
    }

    private LaboratoryCollectedCubeSpawner FindSpawnRoomChute() {
        if (collectedCubeSpawner != null && collectedCubeSpawner.Role == LaboratoryCubeSpawnerRole.SpawnRoom) {
            return collectedCubeSpawner;
        }

        foreach (LaboratoryCollectedCubeSpawner spawner in FindObjectsByType<LaboratoryCollectedCubeSpawner>(
            FindObjectsInactive.Exclude, FindObjectsSortMode.InstanceID)) {
            if (spawner.Role == LaboratoryCubeSpawnerRole.SpawnRoom) {
                return spawner;
            }
        }

        return collectedCubeSpawner;
    }

    private void PresentCollectedCubes() {
        if (collectedCubeSpawner == null) {
            collectedCubeSpawner = FindFirstObjectByType<LaboratoryCollectedCubeSpawner>();
        }

        if (collectedCubeSpawner != null) {
            // Every active chute presents its share: the colored-cube room has its own chute once unlocked.
            var spawners = new System.Collections.Generic.List<LaboratoryCollectedCubeSpawner> { collectedCubeSpawner };
            foreach (LaboratoryCollectedCubeSpawner other in FindObjectsByType<LaboratoryCollectedCubeSpawner>(
                FindObjectsInactive.Exclude, FindObjectsSortMode.None)) {
                if (!spawners.Contains(other)) {
                    spawners.Add(other);
                }
            }

            foreach (LaboratoryCollectedCubeSpawner spawner in spawners) {
                if (!spawner.InitializeForVisit(progress, visitId)) {
                    Debug.LogError(
                        "LaboratoryManager could not initialize the collected-cube presentation.",
                        spawner);
                }
            }
            return;
        }

        int[] freeCubeCounts = progress.GetLaboratoryFreeCubeSnapshot();
        for (int i = 0; i < freeCubeCounts.Length; i++) {
            if (freeCubeCounts[i] <= 0) {
                continue;
            }

            Debug.LogError(
                "LaboratoryManager has free cubes but no LaboratoryCollectedCubeSpawner "
                + "is active in the laboratory scene.",
                this);
            return;
        }
    }

    private void ResolveProgress() {
        if (RunProgressManager.Instance != null) {
            progress = RunProgressManager.Instance.LaboratoryProgress;
        }

        // Direct scene play remains useful for authoring the room and prefab.
        if (progress == null) {
            progress = new LaboratoryProgress();
        }
    }

    private int ResolveVisitId() {
        if (RunProgressManager.Instance != null
            && RunProgressManager.Instance.CurrentRunStepIndex >= 0) {
            return RunProgressManager.Instance.CurrentRunStepIndex;
        }

        return Mathf.Max(0, progress.LastFinalizedVisitId + 1);
    }
}
