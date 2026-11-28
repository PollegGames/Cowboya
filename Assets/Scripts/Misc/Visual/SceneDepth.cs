/// <summary>
/// Depth (world Z) convention of the rooms. The camera is orthographic and looks along +Z, so a smaller Z is
/// closer to the camera. Rooms and machines are opaque meshes that write depth; sprites (robots, cubes, player)
/// are only depth-tested, so a sprite whose Z is behind a room mesh is hidden whatever its sorting order.
/// See Docs/Rendering_Depth_Convention.md.
/// </summary>
public static class SceneDepth {
    /// <summary>
    /// Distance toward the camera between the room wall (machines' art, spawn points glued to it) and the
    /// actors walking or flying in the room. Matches the room waypoints (room-local Y of about 0.35).
    /// </summary>
    public const float ActorOffsetFromWall = 0.35f;

    /// <summary>Returns the world Z placed <paramref name="offset"/> units in front of <paramref name="wallZ"/>.</summary>
    public static float InFrontOf(float wallZ, float offset) {
        return wallZ - offset;
    }
}
