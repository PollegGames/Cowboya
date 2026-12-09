using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The allies of the whole run. Scene robots are destroyed when the next level loads, so the run remembers each
/// ally's role here and <see cref="RobotAllyRunRestorer"/> brings it back near the player in the next level.
/// An ally leaves the roster only when it dies or is released, never when its scene unloads.
/// </summary>
public static class RobotAllyRunRoster {
    private struct Entry {
        public int Id;
        public RobotRole Role;
    }

    private static readonly List<Entry> entries = new List<Entry>();
    private static readonly List<Entry> levelStartEntries = new List<Entry>();
    private static int nextId = 1;

    /// <summary>Number of allies kept for the run.</summary>
    public static int Count => entries.Count;

    /// <summary>Roles of the run's allies, in recruitment order.</summary>
    public static List<RobotRole> GetRoles() {
        var roles = new List<RobotRole>(entries.Count);
        foreach (Entry entry in entries)
            roles.Add(entry.Role);
        return roles;
    }

    /// <summary>Ids of the run's allies, in recruitment order.</summary>
    public static List<int> GetIds() {
        var ids = new List<int>(entries.Count);
        foreach (Entry entry in entries)
            ids.Add(entry.Id);
        return ids;
    }

    /// <summary>Role of the ally <paramref name="id"/>.</summary>
    public static bool TryGetRole(int id, out RobotRole role) {
        foreach (Entry entry in entries) {
            if (entry.Id == id) {
                role = entry.Role;
                return true;
            }
        }

        role = RobotRole.Worker;
        return false;
    }

    /// <summary>Whether the ally <paramref name="id"/> is still kept for the run.</summary>
    public static bool Contains(int id) {
        return TryGetRole(id, out _);
    }

    /// <summary>Remembers a new ally for the rest of the run.</summary>
    /// <returns>The id that links the live robot to its roster entry.</returns>
    public static int Add(RobotRole role) {
        int id = nextId++;
        entries.Add(new Entry { Id = id, Role = role });
        return id;
    }

    /// <summary>Forgets an ally (it died or was released).</summary>
    public static bool Remove(int id) {
        for (int i = 0; i < entries.Count; i++) {
            if (entries[i].Id == id) {
                entries.RemoveAt(i);
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Remembers the roster as it is when a level starts, so restarting the level brings back the same allies.
    /// </summary>
    public static void BeginLevel() {
        levelStartEntries.Clear();
        levelStartEntries.AddRange(entries);
    }

    /// <summary>Goes back to the roster of the last <see cref="BeginLevel"/>. Called when a level is restarted.</summary>
    public static void RevertToLevelStart() {
        entries.Clear();
        entries.AddRange(levelStartEntries);
    }

    /// <summary>
    /// Replaces the roster with <paramref name="roles"/> (a run checkpoint restored by Continue). Ids are new.
    /// </summary>
    public static void RestoreRoles(IEnumerable<RobotRole> roles) {
        Clear();
        if (roles != null) {
            foreach (RobotRole role in roles) {
                Add(role);
            }
        }

        BeginLevel();
    }

    /// <summary>Forgets every ally. Called when a run starts or ends, when the game starts, and by tests.</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    public static void Clear() {
        entries.Clear();
        levelStartEntries.Clear();
    }
}
