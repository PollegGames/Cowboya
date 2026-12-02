using System.Collections.Generic;
using UnityEngine;

/// <summary>What an ally robot wants to do this moment.</summary>
public enum AllyIntentKind {
    /// <summary>Close enough to the player: stand still.</summary>
    Idle,
    /// <summary>Walk back to the player.</summary>
    Follow,
    /// <summary>Worker: walk to a gear and pick it up for the player.</summary>
    CollectGear,
    /// <summary>Guard: walk to a powered machine and switch it off.</summary>
    TurnOffMachine,
    /// <summary>Guard: walk to a hostile robot near the player and hit it.</summary>
    AttackHostile
}

/// <summary>
/// One decision of an ally: the kind, the index of the chosen candidate in the list it came from, and where to go.
/// </summary>
public readonly struct AllyIntent {
    public AllyIntent(AllyIntentKind kind, int targetIndex, Vector2 destination) {
        Kind = kind;
        TargetIndex = targetIndex;
        Destination = destination;
    }

    public AllyIntentKind Kind { get; }
    /// <summary>Index in the candidate list of <see cref="Kind"/>, or -1 for Idle and Follow.</summary>
    public int TargetIndex { get; }
    public Vector2 Destination { get; }

    public static AllyIntent Idle(Vector2 at) => new AllyIntent(AllyIntentKind.Idle, -1, at);
}

/// <summary>
/// Pure decision rules of the ally robots, kept free of scene queries so they can be tested.
/// Priorities: Guard = defend the player, then turn machines off, then follow. Worker = fetch gears, then follow.
/// An ally that strayed beyond the leash distance always comes back first.
/// </summary>
public static class RobotAllyDecision {
    /// <summary>
    /// Index of the position closest to <paramref name="from"/> among those within <paramref name="radius"/>
    /// of <paramref name="center"/>, or -1.
    /// </summary>
    public static int FindClosestWithin(Vector2 center, float radius, Vector2 from, IReadOnlyList<Vector2> positions) {
        if (positions == null)
            return -1;

        int best = -1;
        float bestDistance = float.MaxValue;
        float radiusSqr = radius * radius;
        for (int i = 0; i < positions.Count; i++) {
            Vector2 position = positions[i];
            if ((position - center).sqrMagnitude > radiusSqr)
                continue;

            float distance = (position - from).sqrMagnitude;
            if (distance < bestDistance) {
                bestDistance = distance;
                best = i;
            }
        }

        return best;
    }

    /// <summary>
    /// Worker ally: picks up the gear closest to itself among those near the player, else follows the player.
    /// </summary>
    public static AllyIntent ChooseWorkerIntent(
        Vector2 self,
        Vector2 player,
        IReadOnlyList<Vector2> gears,
        RobotAllySettings settings) {
        settings = RobotAllySettings.Resolve(settings);
        if (IsBeyondLeash(self, player, settings))
            return new AllyIntent(AllyIntentKind.Follow, -1, player);

        int gear = FindClosestWithin(player, settings.GearSearchRadius, self, gears);
        if (gear >= 0)
            return new AllyIntent(AllyIntentKind.CollectGear, gear, gears[gear]);

        return FollowOrIdle(self, player, settings);
    }

    /// <summary>
    /// Guard ally: hits the hostile robot closest to the player within the defend radius, else turns off the
    /// closest powered machine near the player, else follows the player.
    /// </summary>
    public static AllyIntent ChooseGuardIntent(
        Vector2 self,
        Vector2 player,
        IReadOnlyList<Vector2> hostiles,
        IReadOnlyList<Vector2> machines,
        RobotAllySettings settings) {
        settings = RobotAllySettings.Resolve(settings);
        if (IsBeyondLeash(self, player, settings))
            return new AllyIntent(AllyIntentKind.Follow, -1, player);

        int hostile = FindClosestWithin(player, settings.DefendRadius, player, hostiles);
        if (hostile >= 0)
            return new AllyIntent(AllyIntentKind.AttackHostile, hostile, hostiles[hostile]);

        if (settings.TurnOffMachines) {
            int machine = FindClosestWithin(player, settings.MachineSearchRadius, self, machines);
            if (machine >= 0)
                return new AllyIntent(AllyIntentKind.TurnOffMachine, machine, machines[machine]);
        }

        return FollowOrIdle(self, player, settings);
    }

    /// <summary>Follow when farther than the follow distance, else stay put.</summary>
    public static AllyIntent FollowOrIdle(Vector2 self, Vector2 player, RobotAllySettings settings) {
        settings = RobotAllySettings.Resolve(settings);
        return Vector2.Distance(self, player) > settings.FollowDistance
            ? new AllyIntent(AllyIntentKind.Follow, -1, player)
            : AllyIntent.Idle(self);
    }

    private static bool IsBeyondLeash(Vector2 self, Vector2 player, RobotAllySettings settings) {
        return Vector2.Distance(self, player) > settings.LeashDistance;
    }
}
