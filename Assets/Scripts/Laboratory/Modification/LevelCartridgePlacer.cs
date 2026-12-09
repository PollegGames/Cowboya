using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// From level <see cref="FirstLevel"/>, puts each findable cartridge the run does not own yet (Wheels, Boxing)
/// in a random room among the spawning room, the security room and the boss (exit) room. The player brings
/// it back with the cube collector.
/// </summary>
public static class LevelCartridgePlacer {
    /// <summary>First level that places cartridges: the first level of the real game.</summary>
    public const int FirstLevel = 6;

    private const float DropHeight = 1.5f;

    /// <summary>Whether a room can receive a cartridge: spawning, security or boss (exit) room.</summary>
    public static bool IsCandidateRoom(RoomProperties properties) {
        if (properties == null) {
            return false;
        }

        return properties.usageType == UsageType.End
            || properties.poiType == POIType.Security
            || properties.poiType == POIType.Spawning;
    }

    /// <summary>
    /// Places the missing cartridges in <paramref name="rooms"/> when the current level allows it.
    /// Returns how many were placed.
    /// </summary>
    public static int PlaceMissingCartridges(IReadOnlyList<RoomManager> rooms) {
        RunProgressManager run = RunProgressManager.Instance;
        if (run == null || run.IsSandboxRun || run.CurrentLevelIndex < FirstLevel || rooms == null) {
            return 0;
        }

        List<ModificationId> missing = run.LaboratoryProgress.GetMissingCartridges();
        if (missing.Count == 0) {
            return 0;
        }

        var candidates = new List<RoomManager>();
        RoomManager startRoom = null;
        foreach (RoomManager room in rooms) {
            if (room == null) {
                continue;
            }

            if (IsCandidateRoom(room.roomProperties)) {
                candidates.Add(room);
            }
            else if (room.roomProperties != null && room.roomProperties.usageType == UsageType.Start) {
                startRoom = room;
            }
        }

        if (candidates.Count == 0 && startRoom != null) {
            candidates.Add(startRoom);
        }

        if (candidates.Count == 0) {
            Debug.LogWarning("[Cartridges] No spawning, security or boss room: missing cartridges not placed.");
            return 0;
        }

        int placed = 0;
        foreach (ModificationId modification in missing) {
            GameObject prefab = LaboratoryItemPrefabs.LoadCartridge(modification);
            if (prefab == null) {
                continue;
            }

            RoomManager room = candidates[Random.Range(0, candidates.Count)];
            Vector3 position = PickDropPoint(room);
            GameObject cartridge = Object.Instantiate(prefab, position, prefab.transform.rotation);
            cartridge.name = prefab.name;
            placed++;
            Debug.Log($"[Cartridges] {modification} placed in room '{room.name}' at {position}.", cartridge);
        }

        return placed;
    }

    private static Vector3 PickDropPoint(RoomManager room) {
        List<RoomWaypoint> waypoints = room.GetWaypoints();
        if (waypoints != null && waypoints.Count > 0) {
            RoomWaypoint waypoint = waypoints[Random.Range(0, waypoints.Count)];
            if (waypoint != null) {
                return waypoint.WorldPos + Vector3.up * DropHeight;
            }
        }

        return room.GetRoomBounds().center;
    }
}
