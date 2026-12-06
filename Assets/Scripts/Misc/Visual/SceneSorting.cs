using UnityEngine;

/// <summary>
/// Sorting orders (one sorting layer, Default) of the sprites, which do not write depth: between two sprites
/// that overlap, the higher order is drawn on top whatever their Z. Bands, from the back to the front:
/// world sprites (robots, cubes, machine decorations, digits) 0 to 20 &lt; player 50 to 70 &lt; object held by
/// the player 80 &lt; walls around the rooms (Floors/*) 100. The player is the most visible element of the
/// canvas: only the walls around the rooms are drawn over it. See Docs/Rendering_Depth_Convention.md.
/// </summary>
public static class SceneSorting {
    /// <summary>Highest order of the world sprites (robots, items, machine decorations).</summary>
    public const int WorldMaxOrder = 20;

    /// <summary>Added to every sprite of the player: its parts (2 to 15) land in 52 to 65.</summary>
    public const int PlayerOrderOffset = 50;

    /// <summary>Object held by the player: in front of its hands (the old held order 20 was above parts 2 to 15).</summary>
    public const int HeldByPlayerOrder = 80;

    /// <summary>Walls around the rooms (Floors/*): the only art drawn over the player.</summary>
    public const int RoomWallOrder = 100;

    /// <summary>
    /// Moves every renderer of the player (sprites, pincer meshes) into the player band. Renderers at the room
    /// wall order or above (minimap copies) are left as they are. Returns how many renderers moved. Call once.
    /// </summary>
    public static int ApplyPlayerBand(GameObject player) {
        if (player == null) {
            return 0;
        }

        int moved = 0;
        foreach (Renderer renderer in player.GetComponentsInChildren<Renderer>(true)) {
            // Already in the band (second call), or a minimap copy / wall at RoomWallOrder.
            if (renderer.sortingOrder >= PlayerOrderOffset) {
                continue;
            }

            renderer.sortingOrder += PlayerOrderOffset;
            moved++;
        }

        return moved;
    }

    /// <summary>True when the renderers under <paramref name="holder"/> are in the player band.</summary>
    public static bool IsInPlayerBand(Component holder) {
        if (holder == null) {
            return false;
        }

        foreach (SpriteRenderer sprite in holder.GetComponentsInChildren<SpriteRenderer>(true)) {
            if (sprite.sortingOrder >= PlayerOrderOffset && sprite.sortingOrder < RoomWallOrder) {
                return true;
            }
        }

        return false;
    }
}
