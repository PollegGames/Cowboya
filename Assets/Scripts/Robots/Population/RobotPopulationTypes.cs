using UnityEngine;

/// <summary>Which side of the fight a live robot is on.</summary>
public enum RobotSide {
    /// <summary>A factory robot (Worker, guard, Boss...).</summary>
    Enemy = 0,
    /// <summary>A robot the player saved, fighting on the player's side.</summary>
    Ally = 1
}

/// <summary>Why a robot entered the level population.</summary>
public enum RobotSpawnReason {
    /// <summary>Placed when the level is built.</summary>
    LevelSetup = 0,
    /// <summary>Called by the alarm (Followers).</summary>
    Alarm = 1,
    /// <summary>Called by a security machine.</summary>
    SecurityMachine = 2,
    /// <summary>Replaces a robot that left the population.</summary>
    Replacement = 3,
    /// <summary>An ally of the run brought back at the start of the level.</summary>
    AllyRestored = 4,
    /// <summary>An enemy saved by the player during the level: it changes side.</summary>
    Recruited = 5,
    /// <summary>An ally given back to its enemy behaviour: it changes side.</summary>
    AllyReleased = 6
}

/// <summary>Why a robot left the level population.</summary>
public enum RobotDespawnReason {
    /// <summary>Stuck on its path: its body goes back to the pool.</summary>
    Stuck = 0,
    /// <summary>Killed: its body stays as a corpse until a Collector carries it away.</summary>
    Dead = 1,
    /// <summary>Its corpse was carried away by a Collector: the body goes back to the pool.</summary>
    Collected = 2,
    /// <summary>An ally gave up its ally side (it stays in the level, as an enemy).</summary>
    ReleasedAlly = 3,
    /// <summary>The level is unloaded: the scene destroys the bodies.</summary>
    LevelUnloaded = 4
}

/// <summary>Where a robot is spawned: a waypoint (its home), a position, or anywhere the spawner picks.</summary>
public readonly struct RobotSpawnPlace {
    private RobotSpawnPlace(RoomWaypoint waypoint, Vector3 position, bool hasPosition) {
        Waypoint = waypoint;
        Position = position;
        HasPosition = hasPosition;
    }

    /// <summary>The waypoint the robot spawns at and calls home, or null.</summary>
    public RoomWaypoint Waypoint { get; }

    /// <summary>The exact position, when <see cref="HasPosition"/> is true.</summary>
    public Vector3 Position { get; }

    /// <summary>True when <see cref="Position"/> is set.</summary>
    public bool HasPosition { get; }

    /// <summary>True when neither a waypoint nor a position is given: the spawner picks a point.</summary>
    public bool IsAnywhere => Waypoint == null && !HasPosition;

    /// <summary>Anywhere the spawner picks (a random work point for a Worker).</summary>
    public static RobotSpawnPlace Anywhere => default;

    /// <summary>At <paramref name="waypoint"/>, which becomes the robot's home.</summary>
    public static RobotSpawnPlace At(RoomWaypoint waypoint) {
        return new RobotSpawnPlace(waypoint, waypoint != null ? waypoint.WorldPos : Vector3.zero, false);
    }

    /// <summary>At the exact <paramref name="position"/>, without a home waypoint.</summary>
    public static RobotSpawnPlace At(Vector3 position) {
        return new RobotSpawnPlace(null, position, true);
    }
}

/// <summary>Builds a robot for the population (the level's <see cref="EnemiesSpawner"/>).</summary>
public interface IRobotSpawnHost {
    /// <summary>
    /// Builds, places and wakes a robot of <paramref name="role"/> on <paramref name="side"/>, or returns null.
    /// It must not register the robot: <see cref="RobotPopulation.Spawn"/> does.
    /// </summary>
    GameObject BuildRobot(RobotRole role, RobotSide side, RobotSpawnPlace place, RobotSpawnReason reason);
}
