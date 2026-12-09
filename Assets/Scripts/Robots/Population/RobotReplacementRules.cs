/// <summary>What the population spawns when a robot leaves it.</summary>
public enum RobotReplacement {
    /// <summary>Not replaced.</summary>
    None = 0,
    /// <summary>A robot of the same role at the home waypoint of the one that left (a random point without one).</summary>
    SameRoleAtHome = 1,
    /// <summary>A Worker at a random work point (today's rule for the other stuck enemies, kept as is).</summary>
    WorkerAnywhere = 2
}

/// <summary>
/// The one table of replacement rules of the <see cref="RobotPopulation"/> (Docs/Spawn_Despawn_Review.md):
/// <list type="bullet">
/// <item>stuck enemy Worker: replaced at its home;</item>
/// <item>other stuck enemy: replaced by a Worker at a random point (unchanged);</item>
/// <item>killed, collected, released ally, level unloaded: not replaced;</item>
/// <item>Boss and allies: never replaced, and never sent back to the pool when stuck (they stay and re-plan).</item>
/// </list>
/// </summary>
public static class RobotReplacementRules {
    /// <summary>
    /// Whether a robot stuck on its path leaves the population (its body goes back to the pool). The Boss and the
    /// allies stay where they are and pick a new path.
    /// </summary>
    public static bool LeavesWhenStuck(RobotRole role, RobotSide side) {
        return side == RobotSide.Enemy && role != RobotRole.Boss;
    }

    /// <summary>What replaces a robot of <paramref name="role"/> on <paramref name="side"/> leaving for <paramref name="reason"/>.</summary>
    public static RobotReplacement Decide(RobotRole role, RobotSide side, RobotDespawnReason reason) {
        if (side == RobotSide.Ally || role == RobotRole.Boss)
            return RobotReplacement.None;
        if (reason != RobotDespawnReason.Stuck)
            return RobotReplacement.None;

        return role == RobotRole.Worker ? RobotReplacement.SameRoleAtHome : RobotReplacement.WorkerAnywhere;
    }
}
