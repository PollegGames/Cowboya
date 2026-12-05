using UnityEngine;

/// <summary>
/// Single rule deciding whether a robot may switch a powered-off machine back on.
/// Only a living, free Security Guard can: a robot resting at a Rest machine (or dead, or held
/// by the player) never reactivates anything, neither when the manager picks a guard nor when
/// a guard reaches the machine.
/// </summary>
public static class MachineReactivationRules
{
    /// <summary>True when <paramref name="robot"/> is allowed to reactivate a machine right now.</summary>
    public static bool CanReactivate(RobotBrainNew robot)
    {
        if (robot == null || !robot.IsSecurityGuard)
            return false;

        RobotStateController state = robot.GetComponent<RobotStateController>();
        if (state != null && state.CurrentState != RobotState.Alive)
            return false;

        EnemyGrabbable grabbable = robot.GetComponent<EnemyGrabbable>();
        if (grabbable != null && grabbable.IsGrabbed)
            return false;

        return !IsResting(robot);
    }

    /// <summary>
    /// True while the robot rests: its task is Rest, or Memory says it is connected to the Rest
    /// waypoint it last reached (attached to a Rest machine).
    /// </summary>
    public static bool IsResting(RobotBrainNew robot)
    {
        if (robot == null)
            return false;

        RobotTask task = robot.Heart != null ? robot.Heart.CurrentTask : null;
        if (task != null && task.Type == RobotTaskType.Rest)
            return true;

        RobotMemoryNew memory = robot.Memory;
        if (memory == null)
            return false;

        RoomWaypoint lastVisited = memory.LastVisitedPoint;
        return memory.IsConnectedToMachine
            && lastVisited != null
            && lastVisited.type == WaypointType.Rest;
    }

    /// <summary>
    /// Drops a reactivation the robot is not allowed to perform: clears it from Memory (the Brain
    /// plans again, Rest for a resting guard) and hands the machine back to the security manager
    /// so another guard can be sent.
    /// </summary>
    public static void Abort(RobotBrainNew robot, BaseMachine machine, string reason)
    {
        if (robot == null)
            return;

        Debug.Log(
            $"[MachineReactivationRules] Reactivation refused robot={robot.name} machine={(machine != null ? machine.name : "none")} reason={reason}",
            robot);

        MachineSecurityManager manager = Object.FindFirstObjectByType<MachineSecurityManager>();
        manager?.CancelReactivation(robot, machine, reason);
        robot.Memory?.AssignReactivationMachine(null);
    }
}
