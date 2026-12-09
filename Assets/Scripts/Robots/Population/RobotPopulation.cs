using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The live robots of one level, by role and side, and the only way in (<see cref="Spawn"/>) and out
/// (<see cref="Despawn"/>) of it. See Docs/Spawn_Despawn_Review.md.
/// </summary>
public class RobotPopulation {
    /// <summary>One live robot of the level.</summary>
    public readonly struct Entry {
        public Entry(RobotRole role, RobotSide side, RoomWaypoint home, RobotSpawnReason reason) {
            Role = role;
            Side = side;
            Home = home;
            SpawnReason = reason;
        }

        /// <summary>The robot's role.</summary>
        public RobotRole Role { get; }

        /// <summary>Enemy or ally.</summary>
        public RobotSide Side { get; }

        /// <summary>The waypoint it spawned at, or null.</summary>
        public RoomWaypoint Home { get; }

        /// <summary>Why it entered the population.</summary>
        public RobotSpawnReason SpawnReason { get; }
    }

    private readonly Dictionary<GameObject, Entry> live = new();
    private readonly Dictionary<GameObject, Action<RobotState>> deathHandlers = new();
    private readonly Dictionary<RobotDespawnReason, int> despawnCounts = new();
    private readonly Action<GameObject> releaseBody;
    private IRobotSpawnHost host;

    /// <summary>The population of the level being played, or null outside a level.</summary>
    public static RobotPopulation Current { get; private set; }

    /// <param name="host">Builds the robots (the level's <see cref="EnemiesSpawner"/>).</param>
    /// <param name="releaseBody">Sends a body back to the pool; defaults to <see cref="ReleaseToPoolOrDestroy"/>.</param>
    public RobotPopulation(IRobotSpawnHost host, Action<GameObject> releaseBody = null) {
        this.host = host;
        this.releaseBody = releaseBody ?? ReleaseToPoolOrDestroy;
    }

    /// <summary>Changes the robot builder (a level rebuilt with another spawner).</summary>
    public void SetHost(IRobotSpawnHost spawnHost) {
        host = spawnHost;
    }

    /// <summary>
    /// Builds a robot of <paramref name="role"/> on <paramref name="side"/> at <paramref name="place"/> and
    /// registers it. <paramref name="place"/>'s waypoint becomes its home.
    /// </summary>
    /// <returns>The awake robot, or null when it could not be built.</returns>
    public GameObject Spawn(RobotRole role, RobotSide side, RobotSpawnPlace place, RobotSpawnReason reason) {
        if (host == null) {
            Debug.LogError($"[{nameof(RobotPopulation)}] Cannot spawn a {side} {role}: no spawner.");
            return null;
        }

        GameObject robot = host.BuildRobot(role, side, place, reason);
        if (robot != null)
            Track(robot, role, side, place.Waypoint, reason);
        return robot;
    }

    /// <summary>Number of live robots registered (destroyed ones are pruned first).</summary>
    public int Count {
        get {
            Prune();
            return live.Count;
        }
    }

    /// <summary>Raised after a robot entered the population.</summary>
    public event Action<GameObject, Entry> Spawned;

    /// <summary>Raised after a robot left the population.</summary>
    public event Action<GameObject, Entry, RobotDespawnReason> Despawned;

    /// <summary>Makes <paramref name="population"/> the level's population (null when the level ends).</summary>
    public static void SetCurrent(RobotPopulation population) {
        Current = population;
    }

    /// <summary>Clears <see cref="Current"/> only if it is still <paramref name="population"/>.</summary>
    public static void ClearCurrent(RobotPopulation population) {
        if (Current == population)
            Current = null;
    }

    /// <summary>
    /// Registers a robot that is already built and awake. Used by <see cref="Spawn"/> and by the level setup,
    /// which builds its robots before waking them all at once.
    /// </summary>
    public void Track(GameObject robot, RobotRole role, RobotSide side, RoomWaypoint home, RobotSpawnReason reason) {
        if (robot == null)
            return;

        Unsubscribe(robot);
        var entry = new Entry(role, side, home, reason);
        live[robot] = entry;
        Subscribe(robot);
        Spawned?.Invoke(robot, entry);
    }

    /// <summary>True when <paramref name="robot"/> is a live robot of this population.</summary>
    public bool Contains(GameObject robot) {
        return robot != null && live.ContainsKey(robot);
    }

    /// <summary>The registry entry of <paramref name="robot"/>.</summary>
    public bool TryGetEntry(GameObject robot, out Entry entry) {
        if (robot != null && live.TryGetValue(robot, out entry))
            return true;

        entry = default;
        return false;
    }

    /// <summary>Number of live robots of <paramref name="role"/> on <paramref name="side"/>.</summary>
    public int CountOf(RobotRole role, RobotSide side) {
        Prune();
        int count = 0;
        foreach (Entry entry in live.Values) {
            if (entry.Role == role && entry.Side == side)
                count++;
        }

        return count;
    }

    /// <summary>Number of live robots on <paramref name="side"/>.</summary>
    public int CountOf(RobotSide side) {
        Prune();
        int count = 0;
        foreach (Entry entry in live.Values) {
            if (entry.Side == side)
                count++;
        }

        return count;
    }

    /// <summary>How many robots left the population for <paramref name="reason"/> in this level.</summary>
    public int DespawnCount(RobotDespawnReason reason) {
        return despawnCounts.TryGetValue(reason, out int count) ? count : 0;
    }

    /// <summary>
    /// Takes <paramref name="robot"/> out of the population for <paramref name="reason"/> and, when the reason
    /// says so (<see cref="ReleasesBody"/>), sends its body back to the pool. A robot that is not registered
    /// (a corpse, already out since its death) is still counted and handled.
    /// </summary>
    public void Despawn(GameObject robot, RobotDespawnReason reason) {
        if (robot == null)
            return;

        bool known = live.TryGetValue(robot, out Entry entry);
        if (!known)
            entry = DescribeUnregistered(robot);

        Remove(robot);
        RecordDespawn(reason);
        Despawned?.Invoke(robot, entry, reason);

        // The replacement comes first, as before: the pool must not hand the leaving body straight back.
        SpawnReplacement(entry, reason);

        if (ReleasesBody(reason))
            releaseBody(robot);
    }

    private void SpawnReplacement(Entry entry, RobotDespawnReason reason) {
        switch (RobotReplacementRules.Decide(entry.Role, entry.Side, reason)) {
            case RobotReplacement.SameRoleAtHome:
                RobotSpawnPlace home = entry.Home != null ? RobotSpawnPlace.At(entry.Home) : RobotSpawnPlace.Anywhere;
                Spawn(entry.Role, entry.Side, home, RobotSpawnReason.Replacement);
                break;
            case RobotReplacement.WorkerAnywhere:
                Spawn(RobotRole.Worker, RobotSide.Enemy, RobotSpawnPlace.Anywhere, RobotSpawnReason.Replacement);
                break;
        }
    }

    /// <summary>
    /// <paramref name="robot"/> changes side without leaving the level: an enemy saved by the player becomes an
    /// ally, or an ally goes back to its enemy behaviour (counted as <see cref="RobotDespawnReason.ReleasedAlly"/>).
    /// Robots that are not registered are ignored.
    /// </summary>
    public void ChangeSide(GameObject robot, RobotSide side) {
        if (robot == null || !live.TryGetValue(robot, out Entry entry) || entry.Side == side)
            return;

        if (entry.Side == RobotSide.Ally) {
            RecordDespawn(RobotDespawnReason.ReleasedAlly);
            Despawned?.Invoke(robot, entry, RobotDespawnReason.ReleasedAlly);
        }

        RobotSpawnReason reason = side == RobotSide.Ally ? RobotSpawnReason.Recruited : RobotSpawnReason.AllyReleased;
        Track(robot, entry.Role, side, entry.Home, reason);
    }

    /// <summary>The level ends: every robot leaves the population (the scene destroys the bodies).</summary>
    public void Clear() {
        var robots = new List<GameObject>(live.Keys);
        foreach (GameObject robot in robots) {
            if (robot == null) {
                Remove(robot);
                continue;
            }

            Despawn(robot, RobotDespawnReason.LevelUnloaded);
        }

        live.Clear();
        deathHandlers.Clear();
    }

    /// <summary>Whether a robot that leaves for <paramref name="reason"/> goes back to the pool.</summary>
    public static bool ReleasesBody(RobotDespawnReason reason) {
        return reason == RobotDespawnReason.Stuck || reason == RobotDespawnReason.Collected;
    }

    /// <summary>Sends <paramref name="robot"/> back to the scene's pool, or destroys it when there is none.</summary>
    public static void ReleaseToPoolOrDestroy(GameObject robot) {
        if (robot == null)
            return;

        ObjectPool pool = UnityEngine.Object.FindFirstObjectByType<ObjectPool>(FindObjectsInactive.Include);
        if (pool != null)
            pool.Release(robot);
        else if (Application.isPlaying)
            UnityEngine.Object.Destroy(robot);
        else
            UnityEngine.Object.DestroyImmediate(robot);
    }

    private void RecordDespawn(RobotDespawnReason reason) {
        despawnCounts.TryGetValue(reason, out int count);
        despawnCounts[reason] = count + 1;
    }

    private static Entry DescribeUnregistered(GameObject robot) {
        RobotHeartNew heart = robot.GetComponent<RobotHeartNew>();
        RobotRole role = heart != null ? heart.Role : RobotRole.Worker;
        RobotAllyController ally = robot.GetComponent<RobotAllyController>();
        RobotSide side = ally != null && ally.IsAlly ? RobotSide.Ally : RobotSide.Enemy;
        return new Entry(role, side, null, RobotSpawnReason.LevelSetup);
    }

    private void Remove(GameObject robot) {
        Unsubscribe(robot);
        live.Remove(robot);
    }

    private void Prune() {
        List<GameObject> destroyed = null;
        foreach (GameObject robot in live.Keys) {
            if (robot == null)
                (destroyed ??= new List<GameObject>()).Add(robot);
        }

        if (destroyed == null)
            return;

        foreach (GameObject robot in destroyed) {
            live.Remove(robot);
            deathHandlers.Remove(robot);
        }
    }

    private void Subscribe(GameObject robot) {
        RobotStateController state = robot.GetComponent<RobotStateController>();
        if (state == null)
            return;

        Action<RobotState> handler = newState => {
            if (newState == RobotState.Dead && live.ContainsKey(robot))
                Despawn(robot, RobotDespawnReason.Dead);
        };
        state.OnStateChanged += handler;
        deathHandlers[robot] = handler;
    }

    private void Unsubscribe(GameObject robot) {
        if (!deathHandlers.TryGetValue(robot, out Action<RobotState> handler))
            return;

        deathHandlers.Remove(robot);
        if (robot == null)
            return;

        RobotStateController state = robot.GetComponent<RobotStateController>();
        if (state != null)
            state.OnStateChanged -= handler;
    }
}
