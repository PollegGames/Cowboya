using UnityEngine;

/// <summary>
/// Tunable loot left by killed robots: gears (always) and a battery (rare).
/// The default asset lives in Resources at <see cref="ResourcePath"/>.
/// </summary>
[CreateAssetMenu(fileName = "RobotLootSettings", menuName = "Gameplay/Robot Loot Settings")]
public class RobotLootSettings : ScriptableObject {
    public const string ResourcePath = "Gameplay/RobotLootSettings";

    public const int DefaultMinGears = 1;
    public const int DefaultMaxGears = 3;
    public const int DefaultBossGearMultiplier = 5;
    public const float DefaultBatteryDropChance = 0.07f;

    [Header("Gears")]
    [SerializeField, Tooltip("Gear pickup spawned for each gear dropped.")]
    private GearPickup gearPrefab;
    [SerializeField, Min(0), Tooltip("Minimum gears dropped by a killed robot.")]
    private int minGears = DefaultMinGears;
    [SerializeField, Min(0), Tooltip("Maximum gears dropped by a killed robot (inclusive).")]
    private int maxGears = DefaultMaxGears;
    [SerializeField, Min(1), Tooltip("Gear count multiplier for bosses.")]
    private int bossGearMultiplier = DefaultBossGearMultiplier;

    [Header("Battery")]
    [SerializeField, Tooltip("Battery pickup dropped on a lucky kill.")]
    private BatteryPickup batteryPrefab;
    [SerializeField, Range(0f, 1f), Tooltip("Chance (0..1) that a killed robot drops a battery.")]
    private float batteryDropChance = DefaultBatteryDropChance;

    [Header("Scatter")]
    [SerializeField, Tooltip("Random upward impulse given to each drop (min, max).")]
    private Vector2 upwardImpulse = new Vector2(1.5f, 3f);
    [SerializeField, Tooltip("Random horizontal impulse given to each drop (absolute max).")]
    private float horizontalImpulse = 1.5f;

    private static RobotLootSettings cachedDefault;
    private static bool defaultLoaded;

    public GearPickup GearPrefab => gearPrefab;
    public BatteryPickup BatteryPrefab => batteryPrefab;
    public int MinGears => Mathf.Max(0, minGears);
    public int MaxGears => Mathf.Max(MinGears, maxGears);
    public int BossGearMultiplier => Mathf.Max(1, bossGearMultiplier);
    public float BatteryDropChance => Mathf.Clamp01(batteryDropChance);
    public Vector2 UpwardImpulse => upwardImpulse;
    public float HorizontalImpulse => horizontalImpulse;

    /// <summary>Sets every tunable value. Used by tests and the prefab baker.</summary>
    public void Configure(GearPickup gear, BatteryPickup battery, int minGearCount, int maxGearCount, int bossMultiplier, float batteryChance) {
        gearPrefab = gear;
        batteryPrefab = battery;
        minGears = minGearCount;
        maxGears = maxGearCount;
        bossGearMultiplier = bossMultiplier;
        batteryDropChance = batteryChance;
    }

    /// <summary>The shared settings asset from Resources, or null when it is missing.</summary>
    public static RobotLootSettings LoadDefault() {
        if (!defaultLoaded || cachedDefault == null) {
            cachedDefault = Resources.Load<RobotLootSettings>(ResourcePath);
            defaultLoaded = true;
        }

        return cachedDefault;
    }
}
