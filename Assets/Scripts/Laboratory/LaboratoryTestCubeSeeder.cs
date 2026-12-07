using UnityEngine;

/// <summary>
/// Test tool for the laboratory scene. When this component is enabled, before the rooms and the
/// visit start, it unlocks the colored-cube room (optionally up to the stats or upgrades room), marks the laboratory
/// as already visited so the white-cube machine works, and adds colored and white cubes to the
/// laboratory, so they drop from the chutes like cubes brought back from a level. Disable the component (or its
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

        LaboratoryProgress progress = ResolveRunProgress();
        if (progress == null) {
            Debug.LogWarning("[LabTest] No RunProgressManager: test cubes not added.", this);
            return;
        }

        Seed(progress);
    }

    /// <summary>Applies the test setup to the given laboratory state. The visit must not have started.</summary>
    public bool Seed(LaboratoryProgress progress) {
        if (progress == null) {
            return false;
        }

        if (progress.HasActiveVisit) {
            Debug.LogWarning("[LabTest] The laboratory visit already started: test cubes not added.", this);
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
            this);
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
