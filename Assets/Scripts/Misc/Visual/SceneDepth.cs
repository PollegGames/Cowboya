using UnityEngine;

/// <summary>
/// Depth (world Z) convention of the rooms. The camera is orthographic and looks along +Z, so a smaller Z is
/// closer to the camera. Rooms and machines are opaque meshes that write depth; sprites (robots, cubes, player)
/// are only depth-tested, so a sprite whose Z is behind a room mesh is hidden whatever its sorting order.
/// Offsets below are distances in front of the room wall (room-local Y), from the back to the front:
/// wall 0 &lt; back props (junks) &lt; wall decor (collector hatch) &lt; socket &lt; cable &lt; machines &lt; actors.
/// See Docs/Rendering_Depth_Convention.md.
/// </summary>
public static class SceneDepth {
    /// <summary>
    /// Loose props lying against the wall (junk panels): right in front of the wall, behind every wall decor
    /// such as the robot collector hatch (<see cref="WallDecorOffset"/>).
    /// </summary>
    public const float BackPropOffset = 0.0005f;

    /// <summary>Closest wall decor to the wall: the robot collector hatch (SpawnRobotCollector, 0.001 to 0.005).</summary>
    public const float WallDecorOffset = 0.001f;

    /// <summary>Wall socket of a machine power cable: on the wall, in front of the hatch, behind every machine.</summary>
    public const float SocketOffset = 0.006f;

    /// <summary>Machine power cable (plugged into its socket): in front of the socket, behind every machine.</summary>
    public const float CableOffset = 0.008f;

    /// <summary>
    /// Distance toward the camera between the room wall (machines' art, spawn points glued to it) and the
    /// actors walking or flying in the room. Matches the room waypoints (room-local Y of about 0.35).
    /// </summary>
    public const float ActorOffsetFromWall = 0.35f;

    /// <summary>
    /// Cube collector (panel and tray, CubesCollector.png): far back, right in front of the wall cables and well
    /// behind every actor (<see cref="ActorOffsetFromWall"/>), so robots, cubes and the boss always pass in front of
    /// it, never behind. Applied by <see cref="CollectorTrayDepth"/>.
    /// </summary>
    public const float CollectorTrayOffset = 0.05f;

    /// <summary>
    /// Cubes carried by the work room conveyor (<see cref="CubeConveyorController"/>): in front of the belt
    /// (ConveyorWork, 0.001) and behind the Worker machine (0.03), so the belt and its cubes pass behind it.
    /// </summary>
    public const float ConveyorCubeOffset = 0.015f;

    /// <summary>Returns the world Z placed <paramref name="offset"/> units in front of <paramref name="wallZ"/>.</summary>
    public static float InFrontOf(float wallZ, float offset) {
        return wallZ - offset;
    }

    /// <summary>
    /// World Z of the wall of the room <paramref name="target"/> belongs to (the room root, which carries the
    /// <see cref="RoomManager"/> and the wall mesh). False when the target is not inside a room.
    /// </summary>
    public static bool TryGetRoomWallZ(Transform target, out float wallZ) {
        wallZ = 0f;
        RoomManager room = target != null ? target.GetComponentInParent<RoomManager>(true) : null;
        if (room == null) {
            return false;
        }

        wallZ = room.transform.position.z;
        return true;
    }

    /// <summary>
    /// Actor depth (<see cref="ActorOffsetFromWall"/> in front of the wall) of the room closest to
    /// <paramref name="worldPosition"/> on screen (X/Y). For objects that are not inside a room's hierarchy, such
    /// as robots spawned beside the player. False when the scene has no room.
    /// </summary>
    public static bool TryGetActorZNear(Vector3 worldPosition, out float actorZ) {
        actorZ = 0f;
        RoomManager closest = null;
        float best = float.MaxValue;
        foreach (RoomManager room in Object.FindObjectsByType<RoomManager>(FindObjectsSortMode.None)) {
            float distance = ((Vector2)(room.transform.position - worldPosition)).sqrMagnitude;
            if (distance < best) {
                best = distance;
                closest = room;
            }
        }

        if (closest == null) {
            return false;
        }

        actorZ = InFrontOf(closest.transform.position.z, ActorOffsetFromWall);
        return true;
    }
}
