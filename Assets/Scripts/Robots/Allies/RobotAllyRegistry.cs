using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Active ally robots of the current scene, used to cap how many allies follow the player.
/// </summary>
public static class RobotAllyRegistry {
    private static readonly List<RobotAllyController> allies = new List<RobotAllyController>();

    /// <summary>Number of living registered allies.</summary>
    public static int Count {
        get {
            allies.RemoveAll(ally => ally == null);
            return allies.Count;
        }
    }

    /// <summary>The registered allies (destroyed entries removed).</summary>
    public static IReadOnlyList<RobotAllyController> Allies {
        get {
            allies.RemoveAll(ally => ally == null);
            return allies;
        }
    }

    /// <summary>Whether one more ally fits under <paramref name="maxActiveAllies"/>.</summary>
    public static bool HasRoom(int maxActiveAllies) {
        return Count < maxActiveAllies;
    }

    /// <summary>Adds an ally once.</summary>
    public static void Register(RobotAllyController ally) {
        if (ally != null && !allies.Contains(ally))
            allies.Add(ally);
    }

    /// <summary>Removes an ally.</summary>
    public static void Unregister(RobotAllyController ally) {
        allies.Remove(ally);
    }

    /// <summary>Forgets every ally. Called when the game starts and by tests.</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    public static void Clear() {
        allies.Clear();
    }
}
