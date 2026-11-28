using System;
using UnityEngine;

/// <summary>Value shown by one screen of the laboratory stats wall.</summary>
public enum LaboratoryScreenStat {
    Morality = 0,
    RobotsSaved = 1,
    BossesKilled = 2,
    RobotsKilled = 3,
    AttackDamage = 4,
    MaxHealth = 5,
    MaxEnergy = 6,
    EnergyRecharge = 7
}

/// <summary>
/// Shows the run statistics on the screens of the laboratory stats wall (StatsScreens prefab).
/// Values come from <see cref="RunProgressManager.RunStats"/>; player stats include the upgrade bonuses.
/// </summary>
[DisallowMultipleComponent]
public sealed class LaboratoryStatsScreens : MonoBehaviour {
    [Serializable]
    public struct StatScreen {
        public LaboratoryScreenStat Stat;
        public ScreenNumberDisplay Display;
    }

    [SerializeField] private StatScreen[] screens = Array.Empty<StatScreen>();
    [Tooltip("Optional: used instead of RunProgressManager.RunStats (tests, scenes opened without a run).")]
    [SerializeField] private PlayerRunStats runStatsOverride;
    [SerializeField, Min(0.05f)] private float refreshInterval = 0.25f;

    private float nextRefreshTime;

    public StatScreen[] Screens => screens;

    private void OnEnable() {
        Refresh();
    }

    private void Update() {
        if (Time.unscaledTime < nextRefreshTime) {
            return;
        }

        Refresh();
    }

    /// <summary>Writes the current values on every screen.</summary>
    public void Refresh() {
        nextRefreshTime = Time.unscaledTime + refreshInterval;
        PlayerRunStats stats = ResolveStats();
        foreach (StatScreen screen in screens) {
            if (screen.Display != null) {
                screen.Display.SetValue(GetValue(stats, screen.Stat));
            }
        }
    }

    /// <summary>Sets the run stats used by this wall instead of the run manager's.</summary>
    public void SetRunStatsOverride(PlayerRunStats stats) {
        runStatsOverride = stats;
    }

    /// <summary>Value of one stat as displayed (rounded), or 0 without run stats.</summary>
    public static int GetValue(PlayerRunStats stats, LaboratoryScreenStat stat) {
        if (stats == null) {
            return 0;
        }

        switch (stat) {
            case LaboratoryScreenStat.Morality:
                return Mathf.RoundToInt(stats.Morality);
            case LaboratoryScreenStat.RobotsSaved:
                return stats.RobotsSaved;
            case LaboratoryScreenStat.BossesKilled:
                return stats.BossesKilled;
            case LaboratoryScreenStat.RobotsKilled:
                return stats.RobotsKilled;
            case LaboratoryScreenStat.AttackDamage:
                return stats.AttackDamage + stats.AttackDamageBonus;
            case LaboratoryScreenStat.MaxHealth:
                return Mathf.RoundToInt(stats.MaxHealth + stats.MaxHealthBonus);
            case LaboratoryScreenStat.MaxEnergy:
                return Mathf.RoundToInt(stats.MaxEnergy + stats.MaxEnergyBonus);
            case LaboratoryScreenStat.EnergyRecharge:
                return Mathf.RoundToInt(stats.EnergyRechargeRate + stats.EnergyRechargeBonus);
            default:
                return 0;
        }
    }

    private PlayerRunStats ResolveStats() {
        if (runStatsOverride != null) {
            return runStatsOverride;
        }

        return RunProgressManager.Instance != null ? RunProgressManager.Instance.RunStats : null;
    }
}
