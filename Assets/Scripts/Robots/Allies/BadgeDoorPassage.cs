using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Where a robot without a security badge can go along a waypoint path: it stops in front of the first door it
/// cannot open (badge door, wall, door locked by the alarm...) instead of pushing against it.
/// </summary>
public static class BadgeDoorPassage {
    /// <summary>
    /// Index of the last waypoint of <paramref name="path"/> reachable from its first one without a blocked
    /// crossing: <c>path.Count - 1</c> when the whole path is open, -1 for an empty path.
    /// </summary>
    /// <param name="path">Waypoints in walking order.</param>
    /// <param name="isCrossingBlocked">Whether the step from the first waypoint to the second is closed.</param>
    public static int FindLastReachableIndex(
        IReadOnlyList<RoomWaypoint> path,
        Func<RoomWaypoint, RoomWaypoint, bool> isCrossingBlocked) {
        if (path == null || path.Count == 0)
            return -1;
        if (isCrossingBlocked == null)
            return path.Count - 1;

        for (int i = 1; i < path.Count; i++) {
            if (isCrossingBlocked(path[i - 1], path[i]))
                return i - 1;
        }

        return path.Count - 1;
    }

    /// <summary>
    /// A step that walks sideways from one room into the next, i.e. through the door between them.
    /// Lift steps (mostly vertical) are not door crossings.
    /// </summary>
    public static bool IsDoorCrossing(RoomWaypoint from, RoomWaypoint to) {
        if (from == null || to == null || from.parentRoom == null || to.parentRoom == null)
            return false;
        if (ReferenceEquals(from.parentRoom, to.parentRoom))
            return false;

        Vector3 delta = to.WorldPos - from.WorldPos;
        return Mathf.Abs(delta.x) >= Mathf.Abs(delta.y);
    }

    /// <summary>
    /// Whether a robot without a badge cannot take the step <paramref name="from"/> → <paramref name="to"/>:
    /// the door of either room on that side is closed to it.
    /// </summary>
    public static bool IsCrossingBlockedWithoutBadge(RoomWaypoint from, RoomWaypoint to) {
        if (!IsDoorCrossing(from, to))
            return false;

        int side = to.WorldPos.x >= from.WorldPos.x ? 1 : -1;
        return IsRoomSideBlocked(from.parentRoom, side) || IsRoomSideBlocked(to.parentRoom, -side);
    }

    private static bool IsRoomSideBlocked(RoomManager room, int side) {
        if (room == null)
            return false;

        foreach (DoorController door in room.GetComponentsInChildren<DoorController>(true)) {
            if (door == null || door.Side != side)
                continue;
            if (door.roomManager != null && !ReferenceEquals(door.roomManager, room))
                continue;
            if (door.BlocksRobotsWithoutBadge)
                return true;
        }

        return false;
    }
}
