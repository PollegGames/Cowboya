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
    AttackHostile,
    /// <summary>Worker: walk to a loose cube (white or colour) and take it in hand.</summary>
    FetchCube,
    /// <summary>Worker: carry the cube in hand to the start room's cube collector.</summary>
    DeliverCube,
    /// <summary>Guard: walk to the level's boss, wherever it is, and hit it.</summary>
    AttackBoss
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
    /// <summary>Index in the candidate list of <see cref="Kind"/>, or -1 for Idle, Follow and DeliverCube.</summary>
    public int TargetIndex { get; }
    public Vector2 Destination { get; }

    public static AllyIntent Idle(Vector2 at) => new AllyIntent(AllyIntentKind.Idle, -1, at);
}

/// <summary>
/// Pure decision rules of the ally robots, kept free of scene queries so they can be tested.
/// Guard: defend the player, then go and attack the level's boss, then (when enabled) switch the level's machines
/// off in order (Spawn, Security, Worker, Rest), then follow. Worker: bring cubes (lying near the player or near itself) to the start room's collector, then
/// fetch gears, then follow.
/// An ally that strayed beyond the leash distance comes back first, unless it is on an errand that takes it
/// away from the player on purpose (a cube in hand to deliver, a machine to switch off anywhere in the level).
/// </summary>
public static class RobotAllyDecision {
    /// <summary>Rank of a machine type in the Guard's shutdown order: lower is switched off first.</summary>
    public static int MachineShutdownRank(MachineType type) {
        switch (type) {
            case MachineType.SpawningMachine:
                return 0;
            case MachineType.SecurityMachine:
                return 1;
            case MachineType.WorkStation:
                return 2;
            default:
                return 3;
        }
    }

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
    /// Index of the position closest to <paramref name="from"/> among those within <paramref name="radius"/>
    /// of <paramref name="firstCenter"/> or of <paramref name="secondCenter"/>, or -1.
    /// </summary>
    public static int FindClosestWithinEither(
        Vector2 firstCenter,
        Vector2 secondCenter,
        float radius,
        Vector2 from,
        IReadOnlyList<Vector2> positions) {
        if (positions == null)
            return -1;

        int best = -1;
        float bestDistance = float.MaxValue;
        float radiusSqr = radius * radius;
        for (int i = 0; i < positions.Count; i++) {
            Vector2 position = positions[i];
            if ((position - firstCenter).sqrMagnitude > radiusSqr && (position - secondCenter).sqrMagnitude > radiusSqr)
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
    /// Index of the machine to switch off next: the lowest <see cref="MachineShutdownRank"/> first, then the
    /// closest to <paramref name="from"/>. Only machines within <paramref name="radius"/> of
    /// <paramref name="center"/> count (pass <see cref="float.PositiveInfinity"/> for the whole level). -1 if none.
    /// </summary>
    public static int FindMachineToTurnOff(
        Vector2 center,
        float radius,
        Vector2 from,
        IReadOnlyList<Vector2> positions,
        IReadOnlyList<MachineType> types) {
        if (positions == null)
            return -1;

        int best = -1;
        int bestRank = int.MaxValue;
        float bestDistance = float.MaxValue;
        bool unlimited = float.IsPositiveInfinity(radius);
        float radiusSqr = radius * radius;
        for (int i = 0; i < positions.Count; i++) {
            Vector2 position = positions[i];
            if (!unlimited && (position - center).sqrMagnitude > radiusSqr)
                continue;

            int rank = types != null && i < types.Count ? MachineShutdownRank(types[i]) : 0;
            float distance = (position - from).sqrMagnitude;
            if (rank < bestRank || (rank == bestRank && distance < bestDistance)) {
                bestRank = rank;
                bestDistance = distance;
                best = i;
            }
        }

        return best;
    }

    /// <summary>
    /// Worker ally with gears only (no cube errand). Kept for callers that know nothing of cubes.
    /// </summary>
    public static AllyIntent ChooseWorkerIntent(
        Vector2 self,
        Vector2 player,
        IReadOnlyList<Vector2> gears,
        RobotAllySettings settings) {
        return ChooseWorkerIntent(self, player, null, false, null, gears, settings);
    }

    /// <summary>
    /// Worker ally: a cube in hand goes to the collector (even far from the player); else comes back when beyond
    /// the leash; else takes the loose cube closest to itself among those near the player or near itself (only
    /// when there is a collector to bring it to); else picks up a gear near the player; else follows the player.
    /// </summary>
    /// <param name="cubes">Loose cubes it may take.</param>
    /// <param name="isCarryingCube">Whether it already holds a cube.</param>
    /// <param name="collector">Position of the start room's cube collector, or null when there is none.</param>
    public static AllyIntent ChooseWorkerIntent(
        Vector2 self,
        Vector2 player,
        IReadOnlyList<Vector2> cubes,
        bool isCarryingCube,
        Vector2? collector,
        IReadOnlyList<Vector2> gears,
        RobotAllySettings settings) {
        settings = RobotAllySettings.Resolve(settings);
        if (isCarryingCube && collector.HasValue)
            return new AllyIntent(AllyIntentKind.DeliverCube, -1, collector.Value);

        if (IsBeyondLeash(self, player, settings))
            return new AllyIntent(AllyIntentKind.Follow, -1, player);

        if (!isCarryingCube && collector.HasValue && settings.FetchCubes) {
            int cube = FindClosestWithinEither(player, self, settings.CubeSearchRadius, self, cubes);
            if (cube >= 0)
                return new AllyIntent(AllyIntentKind.FetchCube, cube, cubes[cube]);
        }

        int gear = FindClosestWithin(player, settings.GearSearchRadius, self, gears);
        if (gear >= 0)
            return new AllyIntent(AllyIntentKind.CollectGear, gear, gears[gear]);

        return FollowOrIdle(self, player, settings);
    }

    /// <summary>
    /// Guard ally without machine types: every machine has the same rank. Kept for callers that know no types.
    /// </summary>
    public static AllyIntent ChooseGuardIntent(
        Vector2 self,
        Vector2 player,
        IReadOnlyList<Vector2> hostiles,
        IReadOnlyList<Vector2> machines,
        RobotAllySettings settings) {
        return ChooseGuardIntent(self, player, hostiles, machines, null, settings);
    }

    /// <summary>
    /// Guard ally without a boss to hunt. Kept for callers that know no boss.
    /// </summary>
    public static AllyIntent ChooseGuardIntent(
        Vector2 self,
        Vector2 player,
        IReadOnlyList<Vector2> hostiles,
        IReadOnlyList<Vector2> machines,
        IReadOnlyList<MachineType> machineTypes,
        RobotAllySettings settings) {
        return ChooseGuardIntent(self, player, hostiles, null, machines, machineTypes, settings);
    }

    /// <summary>
    /// Guard ally: when near the player, hits the hostile robot closest to the player within the defend radius;
    /// else (when Hunt Boss is on) walks to the closest living boss anywhere in the level and hits it, even far from
    /// the player; else (when Turn Off Machines is on) switches off the next powered machine in the shutdown order;
    /// else follows the player.
    /// </summary>
    /// <param name="bosses">Positions of the living bosses of the level.</param>
    public static AllyIntent ChooseGuardIntent(
        Vector2 self,
        Vector2 player,
        IReadOnlyList<Vector2> hostiles,
        IReadOnlyList<Vector2> bosses,
        IReadOnlyList<Vector2> machines,
        IReadOnlyList<MachineType> machineTypes,
        RobotAllySettings settings) {
        settings = RobotAllySettings.Resolve(settings);
        bool beyondLeash = IsBeyondLeash(self, player, settings);

        if (!beyondLeash) {
            int hostile = FindClosestWithin(player, settings.DefendRadius, player, hostiles);
            if (hostile >= 0)
                return new AllyIntent(AllyIntentKind.AttackHostile, hostile, hostiles[hostile]);
        }

        if (settings.HuntBoss) {
            int boss = FindClosestWithin(self, float.PositiveInfinity, self, bosses);
            if (boss >= 0)
                return new AllyIntent(AllyIntentKind.AttackBoss, boss, bosses[boss]);
        }

        if (settings.TurnOffMachines && (settings.TurnOffMachinesAnywhere || !beyondLeash)) {
            float radius = settings.TurnOffMachinesAnywhere ? float.PositiveInfinity : settings.MachineSearchRadius;
            int machine = FindMachineToTurnOff(player, radius, self, machines, machineTypes);
            if (machine >= 0)
                return new AllyIntent(AllyIntentKind.TurnOffMachine, machine, machines[machine]);
        }

        return beyondLeash
            ? new AllyIntent(AllyIntentKind.Follow, -1, player)
            : FollowOrIdle(self, player, settings);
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
