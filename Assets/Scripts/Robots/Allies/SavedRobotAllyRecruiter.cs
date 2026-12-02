using UnityEngine;

/// <summary>
/// Turns a robot into an ally of the player as soon as it is saved (it reached the start room on its way home).
/// Only Workers and Security Guards are recruited, up to <see cref="RobotAllySettings.MaxActiveAllies"/>.
/// </summary>
public static class SavedRobotAllyRecruiter {
    private static bool listening;

    /// <summary>Whether saved robots are currently recruited.</summary>
    public static bool IsListening => listening;

    /// <summary>Starts recruiting saved robots. Called when the game starts.</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    public static void StartListening() {
        RobotStateController.OnAnyRobotSaved -= HandleRobotSaved;
        RobotStateController.OnAnyRobotSaved += HandleRobotSaved;
        listening = true;
    }

    /// <summary>Stops recruiting saved robots. Used by tests.</summary>
    public static void StopListening() {
        RobotStateController.OnAnyRobotSaved -= HandleRobotSaved;
        listening = false;
    }

    /// <summary>
    /// Makes the saved robot an ally when its role is recruitable and the ally cap allows it.
    /// </summary>
    /// <returns>The ally, or null when the robot stays a plain saved robot.</returns>
    public static RobotAllyController TryRecruit(RobotStateController robot, RobotAllySettings settings = null) {
        if (robot == null || robot.CurrentState != RobotState.Alive || RobotAllegiance.IsPlayer(robot))
            return null;

        settings = RobotAllySettings.Resolve(settings);
        RobotHeartNew heart = robot.GetComponent<RobotHeartNew>();
        if (heart == null || !settings.CanRecruit(heart.Role))
            return null;

        if (RobotAllegiance.IsAlly(robot))
            return robot.GetComponent<RobotAllyController>();

        if (!RobotAllyRegistry.HasRoom(settings.MaxActiveAllies)) {
            Debug.Log($"[{nameof(SavedRobotAllyRecruiter)}] '{robot.name}' saved but not recruited: {settings.MaxActiveAllies} allies already follow the player.", robot);
            return null;
        }

        RobotAllyController ally = robot.GetComponent<RobotAllyController>();
        if (ally == null)
            ally = robot.gameObject.AddComponent<RobotAllyController>();

        return ally.BecomeAlly(settings) ? ally : null;
    }

    private static void HandleRobotSaved(RobotStateController robot) {
        TryRecruit(robot);
    }
}
