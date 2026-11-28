using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>What a killed robot leaves behind.</summary>
public readonly struct RobotLoot {
    public readonly int Gears;
    public readonly bool Battery;

    public RobotLoot(int gears, bool battery) {
        Gears = gears;
        Battery = battery;
    }
}

/// <summary>
/// Drops gears (always) and sometimes a battery where a robot is killed. Listens to
/// <see cref="RobotStateController.OnAnyRobotKilled"/>, so the player and the bodies spawned already
/// dead (<see cref="DeadRobotSpawner"/>, which uses SetInitialDeadState) never drop anything.
/// Tuning lives in <see cref="RobotLootSettings"/>.
/// </summary>
public static class RobotLootDropper {
    private static bool warnedMissingSettings;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Install() {
        warnedMissingSettings = false;
        RobotStateController.OnAnyRobotKilled -= HandleRobotKilled;
        RobotStateController.OnAnyRobotKilled += HandleRobotKilled;
    }

    /// <summary>
    /// Rolls the loot of one robot.
    /// </summary>
    /// <param name="settings">Tuning; null uses the built-in defaults.</param>
    /// <param name="isBoss">Bosses multiply their gears.</param>
    /// <param name="random01">Returns a value in [0, 1); called once for the gears and once for the battery.</param>
    public static RobotLoot Roll(RobotLootSettings settings, bool isBoss, Func<float> random01) {
        if (random01 == null)
            random01 = () => UnityEngine.Random.value;

        int min = settings != null ? settings.MinGears : RobotLootSettings.DefaultMinGears;
        int max = settings != null ? settings.MaxGears : RobotLootSettings.DefaultMaxGears;
        int multiplier = settings != null ? settings.BossGearMultiplier : RobotLootSettings.DefaultBossGearMultiplier;
        float batteryChance = settings != null ? settings.BatteryDropChance : RobotLootSettings.DefaultBatteryDropChance;

        float gearRoll = Mathf.Clamp(random01(), 0f, 0.9999f);
        int gears = min + Mathf.FloorToInt(gearRoll * (max - min + 1));
        if (isBoss)
            gears *= multiplier;

        bool battery = random01() < batteryChance;
        return new RobotLoot(gears, battery);
    }

    /// <summary>
    /// Spawns the pickups of <paramref name="loot"/> at <paramref name="position"/>.
    /// </summary>
    /// <returns>The spawned objects (gears then battery).</returns>
    public static List<GameObject> Spawn(RobotLoot loot, Vector3 position, RobotLootSettings settings) {
        var spawned = new List<GameObject>();
        if (settings == null)
            return spawned;

        if (settings.GearPrefab != null) {
            for (int i = 0; i < loot.Gears; i++) {
                GearPickup gear = UnityEngine.Object.Instantiate(settings.GearPrefab, position, Quaternion.identity);
                Scatter(gear.gameObject, settings);
                spawned.Add(gear.gameObject);
            }
        }

        if (loot.Battery && settings.BatteryPrefab != null) {
            BatteryPickup battery = UnityEngine.Object.Instantiate(settings.BatteryPrefab, position, Quaternion.identity);
            Scatter(battery.gameObject, settings);
            spawned.Add(battery.gameObject);
        }

        return spawned;
    }

    /// <summary>World point where the robot's parts are, so drops appear at the body, not at a stale root.</summary>
    public static Vector3 GetDropPosition(RobotStateController robot) {
        if (robot == null)
            return Vector3.zero;

        Rigidbody2D[] bodies = robot.GetComponentsInChildren<Rigidbody2D>();
        Vector2 sum = Vector2.zero;
        int count = 0;
        foreach (Rigidbody2D body in bodies) {
            if (body == null || !body.simulated)
                continue;

            sum += body.worldCenterOfMass;
            count++;
        }

        Vector3 root = robot.transform.position;
        if (count == 0)
            return root;

        Vector2 center = sum / count;
        return new Vector3(center.x, center.y, root.z);
    }

    private static void HandleRobotKilled(RobotStateController robot) {
        if (!Application.isPlaying || robot == null || robot.GetComponent<PlayerBrain>() != null)
            return;

        RobotLootSettings settings = RobotLootSettings.LoadDefault();
        if (settings == null) {
            if (!warnedMissingSettings) {
                warnedMissingSettings = true;
                Debug.LogWarning($"[{nameof(RobotLootDropper)}] No settings at Resources/{RobotLootSettings.ResourcePath}: robots drop nothing.");
            }
            return;
        }

        RobotHeartNew heart = robot.GetComponent<RobotHeartNew>();
        bool isBoss = heart != null && heart.Role == RobotRole.Boss;
        RobotLoot loot = Roll(settings, isBoss, null);
        Spawn(loot, GetDropPosition(robot), settings);
    }

    private static void Scatter(GameObject drop, RobotLootSettings settings) {
        Rigidbody2D body = drop.GetComponent<Rigidbody2D>();
        if (body == null || body.bodyType != RigidbodyType2D.Dynamic)
            return;

        Vector2 upward = settings.UpwardImpulse;
        var impulse = new Vector2(
            UnityEngine.Random.Range(-settings.HorizontalImpulse, settings.HorizontalImpulse),
            UnityEngine.Random.Range(Mathf.Min(upward.x, upward.y), Mathf.Max(upward.x, upward.y)));
        body.AddForce(impulse * body.mass, ForceMode2D.Impulse);
    }
}
