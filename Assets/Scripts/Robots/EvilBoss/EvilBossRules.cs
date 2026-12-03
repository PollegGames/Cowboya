using UnityEngine;

/// <summary>
/// When the Evil Boss replaces the normal Boss, and how it is recognised.
/// The Evil Boss is built on the player's rig (ragdoll, aiming arms, forearm attack, hand grab)
/// but is driven by <see cref="EvilBossBrain"/> instead of the player's inputs.
/// </summary>
public static class EvilBossRules {
    /// <summary>At or below this morality the Evil Boss appears instead of the Boss.</summary>
    public const float DefaultMoralityThreshold = -10f;

    /// <summary>Resources path of the Evil Boss prefab (used when the spawner has no prefab assigned).</summary>
    public const string ResourcePath = "Prefabs/Robots/EvilBoss/EvilBoss";

    /// <summary>Display name given to the spawned Evil Boss.</summary>
    public const string RobotName = "EVIL BOSS";

    /// <summary>
    /// Whether the Evil Boss replaces the Boss for this morality (morality &lt;= threshold).
    /// </summary>
    public static bool ShouldReplaceBoss(float morality, float threshold = DefaultMoralityThreshold) {
        return morality <= threshold;
    }

    /// <summary>
    /// The player's current morality: the live player stats when a player exists, else the run stats, else 0.
    /// </summary>
    public static float ResolveCurrentMorality() {
        PlayerBrain player = Object.FindFirstObjectByType<PlayerBrain>();
        if (player != null && player.TryGetComponent(out RobotStateController state) && state.Stats != null) {
            return state.Stats.Morality;
        }

        RunProgressManager runProgress = RunProgressManager.Instance;
        if (runProgress != null && runProgress.RunStats != null) {
            return runProgress.RunStats.Morality;
        }

        return 0f;
    }

    /// <summary>Whether this robot (its root component) is an Evil Boss.</summary>
    public static bool IsEvilBoss(Component robot) {
        return robot != null && robot.TryGetComponent(out EvilBossBrain _);
    }
}

/// <summary>
/// Stats of the Evil Boss: far more health than the Boss (<see cref="EnemyRobotFactory"/> x3).
/// </summary>
public class EvilBossRobotFactory : RobotFactory {
    /// <summary>Default maximum health (the Boss has 60).</summary>
    public const int DefaultHealth = 250;

    /// <summary>Default maximum energy. The Evil Boss does not spend energy, this is only for the HUD.</summary>
    public const int DefaultEnergy = 200;

    /// <summary>
    /// Creates the factory. <paramref name="healthOverride"/> &gt; 0 replaces <see cref="DefaultHealth"/>.
    /// </summary>
    public EvilBossRobotFactory(int healthOverride = 0) {
        health = healthOverride > 0 ? healthOverride : DefaultHealth;
        energy = DefaultEnergy;
        morality = -10;
        energyAttackCost = 0;
    }

    /// <inheritdoc />
    public override RobotStats CreateRobot() {
        var stats = new RobotStats(health, health, energy, energy, energyAttackCost, morality,
            new System.Collections.Generic.List<Module>(modules), new System.Collections.Generic.List<Attack>(attacks));
        stats.RobotName = EvilBossRules.RobotName;
        return stats;
    }
}
