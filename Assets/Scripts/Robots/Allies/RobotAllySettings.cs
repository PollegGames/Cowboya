using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Tunables for saved robots that become the player's allies (Worker and Security Guard).
/// The default asset lives in Resources at <see cref="ResourcePath"/>; built-in defaults are used when it is missing.
/// </summary>
[CreateAssetMenu(fileName = "RobotAllySettings", menuName = "Gameplay/Robot Ally Settings")]
public class RobotAllySettings : ScriptableObject {
    public const string ResourcePath = "Gameplay/RobotAllySettings";

    [Header("Recruitment")]
    [SerializeField, Tooltip("A saved Worker becomes an ally that brings cubes to the start room's collector and picks up gears.")]
    private bool workerAlliesEnabled = true;
    [SerializeField, Tooltip("A saved Security Guard becomes an ally that defends the player and attacks the boss.")]
    private bool guardAlliesEnabled = true;
    [SerializeField, Min(0), Tooltip("Most allies active at once. Robots saved beyond this stay in the start room.")]
    private int maxActiveAllies = 4;

    [Header("Following")]
    [SerializeField, Min(0.1f), Tooltip("The ally stops walking when it is this close to the player.")]
    private float followDistance = 4f;
    [SerializeField, Min(0.1f), Tooltip("Beyond this distance from the player, the ally drops its task and comes back.")]
    private float leashDistance = 12f;
    [SerializeField, Min(0.02f), Tooltip("Seconds between two looks around (targets, gears, machines).")]
    private float scanInterval = 0.25f;
    [SerializeField, Min(0.05f), Tooltip("Seconds between two path requests toward a moving destination.")]
    private float repathInterval = 0.5f;
    [SerializeField, Min(0f), Tooltip("A new path is requested only when the destination moved at least this far.")]
    private float repathMoveThreshold = 1f;

    [Header("Worker ally: cubes")]
    [SerializeField, Tooltip("The Worker fetches white and colour cubes and brings them to the start room's cube collector.")]
    private bool fetchCubes = true;
    [SerializeField, Min(0f), Tooltip("The Worker only fetches cubes lying within this distance of the player or of itself.")]
    private float cubeSearchRadius = 6f;
    [SerializeField, Min(0.05f), Tooltip("Distance at which the Worker takes a cube in hand.")]
    private float cubeReachDistance = 1.1f;
    [SerializeField, Min(0.05f), Tooltip("Distance to the cube collector at which the Worker hands its cube in.")]
    private float cubeDeliverDistance = 1.5f;

    [Header("Worker ally: gears")]
    [SerializeField, Min(0f), Tooltip("The Worker only fetches gears lying within this distance of the player.")]
    private float gearSearchRadius = 7f;
    [SerializeField, Min(0.05f), Tooltip("Distance at which the Worker picks a gear up (credited to the player).")]
    private float gearReachDistance = 0.9f;

    [Header("Guard ally: defense")]
    [SerializeField, Min(0f), Tooltip("The Guard attacks hostile robots within this distance of the player.")]
    private float defendRadius = 6f;
    [SerializeField, Min(0.1f), Tooltip("Distance at which the Guard stops and swings at its target.")]
    private float attackRange = 1.8f;
    [SerializeField, Tooltip("Roles the Guard treats as hostile. Workers are never attacked unless listed here.")]
    private List<RobotRole> hostileRoles = new List<RobotRole> { RobotRole.SecurityGuard, RobotRole.Follower };

    [Header("Guard ally: boss")]
    [SerializeField, Tooltip("When nobody near the player needs defending, the Guard goes to the level's boss, wherever it "
        + "is (it has a badge), and attacks it.")]
    private bool huntBoss = true;
    [SerializeField, Min(0.1f), Tooltip("Distance at which the Guard swings at the boss (the boss is big: it cannot get as close).")]
    private float bossAttackRange = 3f;

    [Header("Guard ally: machines")]
    [SerializeField, Tooltip("The Guard turns off powered machines near the player when nobody needs defending.")]
    private bool turnOffMachines = true;
    [SerializeField, Tooltip("On: the Guard goes through the powered machines of the whole level, Spawn machines first, then "
        + "Security, then Worker, then Rest. Off: only machines within Machine Search Radius of the player, same order.")]
    private bool turnOffMachinesAnywhere = true;
    [SerializeField, Min(0f), Tooltip("When Turn Off Machines Anywhere is off, the Guard only turns off machines within this distance of the player.")]
    private float machineSearchRadius = 6f;
    [SerializeField, Min(1f), Tooltip("Seconds after which the Guard gives up a machine it cannot reach and tries the next one.")]
    private float machineGiveUpSeconds = 25f;
    [SerializeField, Min(0f), Tooltip("Seconds before the Guard tries again a machine it gave up.")]
    private float machineRetryDelay = 30f;
    [SerializeField, Min(0.1f), Tooltip("Distance at which the Guard reaches a machine and switches it off.")]
    private float machineReachDistance = 2f;
    [SerializeField, Tooltip("Machine types the Guard is allowed to switch off.")]
    private List<MachineType> machineTypesToTurnOff = new List<MachineType> {
        MachineType.WorkStation,
        MachineType.SpawningMachine,
        MachineType.SecurityMachine,
        MachineType.RestStation
    };

    [Header("Visual cue (placeholder until the drawing exists)")]
    [SerializeField, Tooltip("Multiplies the ally's sprites by Ally Tint.")]
    private bool tintSprites = true;
    [SerializeField, Tooltip("Colour multiplied into the ally's sprites.")]
    private Color allyTint = new Color(0.75f, 1f, 0.75f, 1f);
    [SerializeField, Tooltip("Shows a small mesh chevron above the ally.")]
    private bool showMarker = true;
    [SerializeField, Tooltip("Material of the chevron. Empty: an unlit sprite material is created at runtime.")]
    private Material markerMaterial;
    [SerializeField, Tooltip("Colour of the chevron.")]
    private Color markerColor = new Color(0.3f, 1f, 0.4f, 1f);
    [SerializeField, Min(0f), Tooltip("Height of the chevron above the ally's hips.")]
    private float markerHeight = 1.6f;
    [SerializeField, Min(0.01f), Tooltip("Width of the chevron.")]
    private float markerSize = 0.35f;

    private static RobotAllySettings cachedDefault;
    private static bool defaultLoaded;

    public bool WorkerAlliesEnabled => workerAlliesEnabled;
    public bool GuardAlliesEnabled => guardAlliesEnabled;
    public int MaxActiveAllies => maxActiveAllies;
    public float FollowDistance => followDistance;
    public float LeashDistance => Mathf.Max(leashDistance, followDistance);
    public float ScanInterval => scanInterval;
    public float RepathInterval => repathInterval;
    public float RepathMoveThreshold => repathMoveThreshold;
    public bool FetchCubes => fetchCubes;
    public float CubeSearchRadius => cubeSearchRadius;
    public float CubeReachDistance => cubeReachDistance;
    public float CubeDeliverDistance => cubeDeliverDistance;
    public float GearSearchRadius => gearSearchRadius;
    public float GearReachDistance => gearReachDistance;
    public float DefendRadius => defendRadius;
    public float AttackRange => attackRange;
    public IReadOnlyList<RobotRole> HostileRoles => hostileRoles;
    public bool HuntBoss => huntBoss;
    public float BossAttackRange => bossAttackRange;
    public bool TurnOffMachines => turnOffMachines;
    public bool TurnOffMachinesAnywhere => turnOffMachinesAnywhere;
    public float MachineSearchRadius => machineSearchRadius;
    public float MachineGiveUpSeconds => machineGiveUpSeconds;
    public float MachineRetryDelay => machineRetryDelay;
    public float MachineReachDistance => machineReachDistance;
    public IReadOnlyList<MachineType> MachineTypesToTurnOff => machineTypesToTurnOff;
    public bool TintSprites => tintSprites;
    public Color AllyTint => allyTint;
    public bool ShowMarker => showMarker;
    public Material MarkerMaterial => markerMaterial;
    public Color MarkerColor => markerColor;
    public float MarkerHeight => markerHeight;
    public float MarkerSize => markerSize;

    /// <summary>
    /// Whether a saved robot of this role can become an ally with these settings.
    /// </summary>
    public bool CanRecruit(RobotRole role) {
        switch (role) {
            case RobotRole.Worker:
                return workerAlliesEnabled;
            case RobotRole.SecurityGuard:
                return guardAlliesEnabled;
            default:
                return false;
        }
    }

    /// <summary>Whether the Guard ally treats this role as hostile.</summary>
    public bool IsHostileRole(RobotRole role) {
        return hostileRoles != null && hostileRoles.Contains(role);
    }

    /// <summary>Whether the Guard ally may switch off this machine type.</summary>
    public bool CanTurnOff(MachineType type) {
        return turnOffMachines && machineTypesToTurnOff != null && machineTypesToTurnOff.Contains(type);
    }

    /// <summary>
    /// Overrides the main tunables. Used by tests.
    /// </summary>
    public void Configure(int maxAllies, float follow, float leash, float gearRadius, float defend, float machineRadius) {
        maxActiveAllies = Mathf.Max(0, maxAllies);
        followDistance = Mathf.Max(0.1f, follow);
        leashDistance = Mathf.Max(0.1f, leash);
        gearSearchRadius = Mathf.Max(0f, gearRadius);
        defendRadius = Mathf.Max(0f, defend);
        machineSearchRadius = Mathf.Max(0f, machineRadius);
    }

    /// <summary>Overrides the Guard machine scope and the Worker cube radius. Used by tests.</summary>
    public void ConfigureRoles(bool machinesAnywhere, float cubeRadius) {
        turnOffMachinesAnywhere = machinesAnywhere;
        cubeSearchRadius = Mathf.Max(0f, cubeRadius);
    }

    /// <summary>Turns the visual cue off. Used by tests.</summary>
    public void DisableVisualCue() {
        tintSprites = false;
        showMarker = false;
    }

    /// <summary>
    /// The given settings, else the Resources asset, else a fresh instance with built-in defaults.
    /// </summary>
    public static RobotAllySettings Resolve(RobotAllySettings settings) {
        if (settings != null)
            return settings;

        if (!defaultLoaded || cachedDefault == null) {
            cachedDefault = Resources.Load<RobotAllySettings>(ResourcePath);
            defaultLoaded = true;
        }

        if (cachedDefault == null)
            cachedDefault = CreateInstance<RobotAllySettings>();

        return cachedDefault;
    }
}
