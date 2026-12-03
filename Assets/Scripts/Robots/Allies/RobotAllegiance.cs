using UnityEngine;

/// <summary>
/// Who is on the player's side: the player and its active ally robots. Friendly robots never hurt each other,
/// and an ally never picks the player or another ally as a target.
/// </summary>
public static class RobotAllegiance {
    /// <summary>Whether this robot is the player.</summary>
    public static bool IsPlayer(RobotStateController robot) {
        return robot != null && robot.GetComponent<PlayerBrain>() != null;
    }

    /// <summary>Whether this robot is an active ally of the player.</summary>
    public static bool IsAlly(Component robot) {
        return robot != null
            && robot.TryGetComponent(out RobotAllyController ally)
            && ally.IsAlly;
    }

    /// <summary>Whether this robot is on the player's side (the player or an ally).</summary>
    public static bool IsFriendlyToPlayer(RobotStateController robot) {
        return IsPlayer(robot) || IsAlly(robot);
    }

    /// <summary>Whether both robots are on the player's side, so neither may damage the other.</summary>
    public static bool AreFriendly(RobotStateController a, RobotStateController b) {
        return a != null
            && b != null
            && IsFriendlyToPlayer(a)
            && IsFriendlyToPlayer(b);
    }

    /// <summary>
    /// Whether a Guard ally may attack this robot: alive, not on the player's side, and of a hostile role.
    /// </summary>
    public static bool IsHostileTarget(RobotStateController robot, RobotAllySettings settings) {
        if (robot == null || robot.CurrentState != RobotState.Alive)
            return false;

        if (IsFriendlyToPlayer(robot))
            return false;

        RobotHeartNew heart = robot.GetComponent<RobotHeartNew>();
        if (heart == null && EvilBossRules.IsEvilBoss(robot))
            return RobotAllySettings.Resolve(settings).IsHostileRole(RobotRole.Boss);

        return heart != null && RobotAllySettings.Resolve(settings).IsHostileRole(heart.Role);
    }
}
