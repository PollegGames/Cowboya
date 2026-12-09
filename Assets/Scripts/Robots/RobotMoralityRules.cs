using UnityEngine;

/// <summary>
/// How robots react to the player's morality (moved only by killing and saving robots). Each robot remembers
/// the morality it saw (<see cref="RobotMemorySnapshotNew.PlayerMorality"/>); every robot of a role reacts the
/// same way to it.
/// </summary>
public static class RobotMoralityRules {
    /// <summary>At or below: a Worker flees when the player comes close.</summary>
    public const float WorkerFleeThreshold = -10f;
    /// <summary>At or below: the reception guard does not fall asleep, it defends its post.</summary>
    public const float ReceptionDefendThreshold = -5f;
    /// <summary>At or below: the reception guard who sees the player raises the alarm.</summary>
    public const float ReceptionAlarmThreshold = -10f;
    /// <summary>Distance at which a Worker notices the player coming.</summary>
    public const float WorkerNoticeDistance = 5f;

    public static bool WorkerFlees(float morality) => morality <= WorkerFleeThreshold;
    public static bool ReceptionStaysAwake(float morality) => morality <= ReceptionDefendThreshold;
    public static bool ReceptionRaisesAlarm(float morality) => morality <= ReceptionAlarmThreshold;

    /// <summary>Whether this memory makes a Worker run from the player right now.</summary>
    public static bool WorkerFearsPlayer(RobotMemorySnapshotNew snapshot) {
        return snapshot.PlayerInDetectZone && snapshot.HasPlayerMorality && WorkerFlees(snapshot.PlayerMorality);
    }

    /// <summary>
    /// Morality of the player whose body includes <paramref name="playerPart"/>; falls back to the run's
    /// current morality.
    /// </summary>
    public static float ReadPlayerMorality(Transform playerPart) {
        RobotStateController controller = playerPart != null
            ? playerPart.GetComponentInParent<RobotStateController>()
            : null;
        if (controller != null && controller.Stats != null && controller.GetComponent<PlayerBrain>() != null) {
            return controller.Stats.Morality;
        }

        return EvilBossRules.ResolveCurrentMorality();
    }
}
