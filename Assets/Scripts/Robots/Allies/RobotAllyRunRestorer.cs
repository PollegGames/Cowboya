using System.Collections.Generic;
using UnityEngine;

/// <summary>Creates a fresh robot of a recruitable role, ready to be turned back into an ally.</summary>
public interface IAllySpawner {
    /// <summary>Spawns an active robot of <paramref name="role"/> at <paramref name="position"/>, or returns null.</summary>
    GameObject SpawnAlly(RobotRole role, Vector3 position);
}

/// <summary>
/// Brings the run's allies (<see cref="RobotAllyRunRoster"/>) back at the start of a level: one robot of the same
/// role per ally, lined up beside the player, turned into an ally again.
/// </summary>
public static class RobotAllyRunRestorer {
    /// <summary>Horizontal gap between the player and each restored ally.</summary>
    public const float Spacing = 1.5f;

    /// <summary>
    /// Respawns every ally of the run near <paramref name="playerPosition"/>. Allies that cannot be spawned stay in
    /// the roster for the next level; allies beyond <see cref="RobotAllySettings.MaxActiveAllies"/> are dropped.
    /// </summary>
    /// <returns>The restored allies.</returns>
    public static List<RobotAllyController> Restore(IAllySpawner spawner, Vector3 playerPosition, RobotAllySettings settings = null) {
        RobotAllyRunRoster.BeginLevel();
        var restored = new List<RobotAllyController>();
        if (RobotAllyRunRoster.Count == 0)
            return restored;

        if (spawner == null) {
            Debug.LogWarning($"[{nameof(RobotAllyRunRestorer)}] No ally spawner in this scene: {RobotAllyRunRoster.Count} ally(ies) wait for the next level.");
            return restored;
        }

        settings = RobotAllySettings.Resolve(settings);
        List<int> ids = RobotAllyRunRoster.GetIds();
        for (int i = 0; i < ids.Count; i++) {
            int id = ids[i];
            RobotAllyRunRoster.TryGetRole(id, out RobotRole role);
            if (!RobotAllyRegistry.HasRoom(settings.MaxActiveAllies)) {
                RobotAllyRunRoster.Remove(id);
                continue;
            }

            Vector3 slot = GetSlotPosition(playerPosition, restored.Count);
            // Like every robot, at the actor depth of the room (not the player's root depth, which can be the
            // wall plane): drawn in front of the machines, behind the player (Docs/Rendering_Depth_Convention.md).
            if (SceneDepth.TryGetActorZNear(slot, out float actorZ))
                slot.z = actorZ;

            GameObject robot = spawner.SpawnAlly(role, slot);
            if (robot == null) {
                Debug.LogWarning($"[{nameof(RobotAllyRunRestorer)}] Could not spawn the {role} ally; it waits for the next level.");
                continue;
            }

            RobotAllyController ally = robot.GetComponent<RobotAllyController>();
            if (ally == null)
                ally = robot.AddComponent<RobotAllyController>();

            if (ally.RestoreAlly(id, settings))
                restored.Add(ally);
        }

        if (restored.Count > 0)
            Debug.Log($"[{nameof(RobotAllyRunRestorer)}] {restored.Count} ally(ies) of the run rejoined the player.");

        RobotAllyRunRoster.BeginLevel();
        return restored;
    }

    /// <summary>Position of the <paramref name="index"/>-th ally: alternately behind and ahead of the player.</summary>
    public static Vector3 GetSlotPosition(Vector3 playerPosition, int index) {
        int ring = index / 2 + 1;
        float side = index % 2 == 0 ? -1f : 1f;
        return playerPosition + Vector3.right * (side * ring * Spacing);
    }
}
