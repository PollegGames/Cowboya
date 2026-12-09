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
    /// <summary>
    /// Above: enemies do not punch the player, unless the room alarm is <see cref="AlarmState.Wanted"/>
    /// (legacy rule of <c>EnemyPunchAttack</c> on main).
    /// </summary>
    public const float GoodPlayerThreshold = 5f;
    /// <summary>Distance at which a Worker notices the player coming.</summary>
    public const float WorkerNoticeDistance = 5f;

    public static bool WorkerFlees(float morality) => morality <= WorkerFleeThreshold;
    public static bool ReceptionStaysAwake(float morality) => morality <= ReceptionDefendThreshold;
    public static bool ReceptionRaisesAlarm(float morality) => morality <= ReceptionAlarmThreshold;

    /// <summary>
    /// Whether enemies hold their punches: the player's morality is above <see cref="GoodPlayerThreshold"/>
    /// and the room is not hunting them (<see cref="AlarmState.Wanted"/>).
    /// </summary>
    public static bool SparesPlayer(float morality, AlarmState alarmState) {
        return morality > GoodPlayerThreshold && alarmState != AlarmState.Wanted;
    }

    /// <summary>Whether this memory makes a robot spare the player: only with a morality it actually saw.</summary>
    public static bool SparesPlayer(RobotMemorySnapshotNew snapshot, AlarmState alarmState) {
        return snapshot.HasPlayerMorality && SparesPlayer(snapshot.PlayerMorality, alarmState);
    }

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
