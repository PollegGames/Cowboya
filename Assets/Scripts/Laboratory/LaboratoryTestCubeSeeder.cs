using UnityEngine;

/// <summary>
/// Test tool for the laboratory scene. When this component is enabled, before the rooms and the
/// visit start, it unlocks the colored-cube room (optionally up to the stats or upgrades room), marks the laboratory
/// as already visited so the white-cube machine works, and adds colored and white cubes to the
/// laboratory, so they drop from the chutes like cubes brought back from a level. With the upgrades room, it also
/// puts the test cartridges (Wheels, Boxing) next to the Sample cartridge. Disable the component (or its
/// GameObject) to play the laboratory normally. Does nothing in release builds.
/// </summary>
[DefaultExecutionOrder(-1100)] // Before LaboratoryRoom (-1000) decides which rooms are visible.
[DisallowMultipleComponent]
public sealed class LaboratoryTestCubeSeeder : MonoBehaviour {
    private const string RunProgressManagerResourcePath = "Prefabs/Setup/RunProgressManager";

    [SerializeField] private bool unlockColorRoom = true;
    [Tooltip("Also unlocks the colored-cube room. The white-cube machine then targets the upgrades room.")]
    [SerializeField] private bool unlockStatsRoom;
    [Tooltip("Unlocks every room up to the upgrades room (ROOM_Laboratory_4, modification machine and its test cartridge).")]
    [SerializeField] private bool unlockUpgradesRoom;
    [Tooltip("The white-cube machine only works from the second laboratory visit: skip that wait.")]
    [SerializeField] private bool markLaboratoryVisited = true;
    [SerializeField, Min(0)] private int coloredCubesPerColor = 2;
    [SerializeField, Min(0)] private int whiteCubes = 3;
    [Tooltip("With the upgrades room unlocked: puts the test cartridges (Wheels, Boxing) on the floor next to the "
        + "Sample cartridge of ROOM_Laboratory_4. The room itself only holds the Sample (Normal) cartridge.")]
    [SerializeField] private bool spawnTestCartridges = true;

    /// <summary>Test cartridges added next to the Sample cartridge: Resources path and room-local X offset from it.</summary>
    private static readonly (string ResourcePath, float RoomOffsetX)[] TestCartridges = {
        ("Prefabs/IntereableObjects/WheelsModification", -2.45f),
        ("Prefabs/IntereableObjects/BoxingModification", -4.9f)
    };

    /// <summary>Sets the test setup. For tests and tools.</summary>
    public void Configure(bool colorRoom, bool statsRoom, bool visited, int cubesPerColor, int white, bool upgradesRoom = false) {
        unlockColorRoom = colorRoom;
        unlockStatsRoom = statsRoom;
        unlockUpgradesRoom = upgradesRoom;
        markLaboratoryVisited = visited;
        coloredCubesPerColor = Mathf.Max(0, cubesPerColor);
        whiteCubes = Mathf.Max(0, white);
    }

    private void Awake() {
        // Awake also runs on a disabled component: the checkbox is the on/off switch.
        if (!enabled || !Debug.isDebugBuild) {
            return;
        }

        // The sandbox laboratory applies its own full test setup (RunProgressManager.LoadSandboxLaboratory).
        if (RunProgressManager.Instance != null && RunProgressManager.Instance.IsSandboxLaboratory) {
            return;
        }

        LaboratoryProgress progress = ResolveRunProgress();
        if (progress == null) {
            Debug.LogWarning("[LabTest] No RunProgressManager: test cubes not added.", this);
            return;
        }

        Seed(progress);
        if (unlockUpgradesRoom && spawnTestCartridges) {
            SpawnTestCartridges();
        }
    }

    /// <summary>
    /// Puts the Wheels and Boxing cartridges next to the Sample (Normal) cartridge of the scene, in the same room,
    /// unless they are already there. Returns how many were added.
    /// </summary>
    public int SpawnTestCartridges() {
        return SpawnTestCartridgesInScene();
    }

    /// <summary>
    /// Puts the Wheels and Boxing cartridges next to the Sample (Normal) cartridge of the loaded scene, unless
    /// they are already there. Used by the sandbox laboratory. Returns how many were added.
    /// </summary>
    public static int SpawnTestCartridgesInScene() {
        ModificationCartridge[] cartridges = FindObjectsByType<ModificationCartridge>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        ModificationCartridge sample = System.Array.Find(cartridges, c => c.Modification == ModificationId.Normal);
        if (sample == null) {
            Debug.LogWarning("[LabTest] No Sample cartridge in the scene: test cartridges not added.");
            return 0;
        }

        return AddTestCartridgesNextTo(sample);
    }

    /// <summary>
    /// Puts the Wheels and Boxing cartridges next to <paramref name="sample"/>, in its room, unless that room
    /// already has them. Returns how many were added.
    /// </summary>
    public int SpawnTestCartridgesNextTo(ModificationCartridge sample) {
        return AddTestCartridgesNextTo(sample);
    }

    private static int AddTestCartridgesNextTo(ModificationCartridge sample) {
        if (sample == null) {
            return 0;
        }

        int added = 0;
        Transform room = sample.transform.parent;
        ModificationCartridge[] cartridges = room != null
            ? room.GetComponentsInChildren<ModificationCartridge>(true)
            : new[] { sample };
        foreach ((string resourcePath, float offsetX) in TestCartridges) {
            ModificationCartridge prefab = Resources.Load<ModificationCartridge>(resourcePath);
            if (prefab == null) {
                Debug.LogWarning($"[LabTest] Cartridge prefab '{resourcePath}' not found.");
                continue;
            }

            if (System.Array.Exists(cartridges, c => c.Modification == prefab.Modification)) {
                continue;
            }

            // A cartridge the run owns already drops from the chute.
            RunProgressManager run = RunProgressManager.Instance;
            if (run != null && run.LaboratoryProgress.OwnsCartridge(prefab.Modification)) {
                continue;
            }

            ModificationCartridge cartridge = Instantiate(prefab, room);
            cartridge.name = prefab.name;
            cartridge.transform.localPosition = sample.transform.localPosition + new Vector3(offsetX, 0f, 0f);
            cartridge.transform.localRotation = sample.transform.localRotation;
            added++;
        }

        Debug.Log($"[LabTest] {added} test cartridge(s) added next to the Sample cartridge.", sample);
        return added;
    }

    /// <summary>
    /// Full test setup of the sandbox laboratory: the four rooms unlocked, the laboratory counted as visited,
    /// <see cref="SandboxColoredCubesPerColor"/> cubes per color and <see cref="SandboxWhiteCubes"/> white cubes in the
    /// chutes. The visit must not have started.
    /// </summary>
    public static bool SeedFullTestSetup(LaboratoryProgress progress) {
        return Seed(progress, false, false, true, true, SandboxColoredCubesPerColor, SandboxWhiteCubes, null);
    }

    /// <summary>Colored cubes per color given by the sandbox laboratory.</summary>
    public const int SandboxColoredCubesPerColor = 2;

    /// <summary>White cubes given by the sandbox laboratory.</summary>
    public const int SandboxWhiteCubes = 3;

    /// <summary>Applies the test setup to the given laboratory state. The visit must not have started.</summary>
    public bool Seed(LaboratoryProgress progress) {
        return Seed(progress, unlockColorRoom, unlockStatsRoom, unlockUpgradesRoom, markLaboratoryVisited,
            coloredCubesPerColor, whiteCubes, this);
    }

    private static bool Seed(LaboratoryProgress progress, bool unlockColorRoom, bool unlockStatsRoom,
        bool unlockUpgradesRoom, bool markLaboratoryVisited, int coloredCubesPerColor, int whiteCubes, Object context) {
        if (progress == null) {
            return false;
        }

        if (progress.HasActiveVisit) {
            Debug.LogWarning("[LabTest] The laboratory visit already started: test cubes not added.", context);
            return false;
        }

        if (unlockUpgradesRoom) {
            progress.ForceUnlockRoomForTesting(LaboratoryRoomId.Upgrades);
        }
        else if (unlockStatsRoom) {
            progress.ForceUnlockRoomForTesting(LaboratoryRoomId.Stats);
        }
        else if (unlockColorRoom) {
            progress.ForceUnlockRoomForTesting(LaboratoryRoomId.ColorCubes);
        }

        if (markLaboratoryVisited) {
            progress.ForceVisitedForTesting();
        }

        foreach (LaboratoryCubeType type in ColorCubeMachine.SlotOrder) {
            if (coloredCubesPerColor > 0) {
                progress.TryStoreIncomingCube(type, coloredCubesPerColor);
            }
        }

        if (whiteCubes > 0) {
            progress.TryStoreIncomingCube(LaboratoryCubeType.White, whiteCubes);
        }

        Debug.Log(
            $"[LabTest] Test setup applied: colored-cube room {(unlockColorRoom || unlockStatsRoom || unlockUpgradesRoom ? "unlocked" : "unchanged")}, "
            + $"stats room {(unlockStatsRoom || unlockUpgradesRoom ? "unlocked" : "unchanged")}, "
            + $"upgrades room {(unlockUpgradesRoom ? "unlocked" : "unchanged")}, visited {markLaboratoryVisited}, "
            + $"{coloredCubesPerColor} cube(s) per color, {whiteCubes} white cube(s).",
            context);
        return true;
    }

    private static LaboratoryProgress ResolveRunProgress() {
        if (RunProgressManager.Instance == null) {
            // Direct scene play: create the run manager now, as SceneBootstrapper would a bit later,
            // so the rooms and the visit read the seeded state.
            RunProgressManager prefab = Resources.Load<RunProgressManager>(RunProgressManagerResourcePath);
            if (prefab != null) {
                Instantiate(prefab);
            }
        }

        return RunProgressManager.Instance != null ? RunProgressManager.Instance.LaboratoryProgress : null;
    }
}
