using UnityEngine;

/// <summary>
/// Places the cube collector drawing (panel and tray) at <see cref="SceneDepth.CollectorTrayOffset"/> in front of
/// the room wall when the game starts: in front of the robots, behind the player (A_Corriger 26). The depth is
/// set from the wall, so it does not depend on where each room placed the collector.
/// See Docs/Rendering_Depth_Convention.md.
/// </summary>
[DisallowMultipleComponent]
public sealed class CollectorTrayDepth : MonoBehaviour {
    [Tooltip("Child showing the collector drawing (panel and tray).")]
    [SerializeField] private string artName = "CubeCollectorBackground";

    /// <summary>The collector drawing moved by <see cref="Apply"/>, null when missing.</summary>
    public Transform Art => transform.Find(artName);

    private void Awake() {
        Apply();
    }

    /// <summary>Moves the drawing to the collector depth. Returns false outside a room or without the drawing.</summary>
    public bool Apply() {
        Transform art = Art;
        if (art == null || !SceneDepth.TryGetRoomWallZ(transform, out float wallZ)) {
            return false;
        }

        Vector3 position = art.position;
        position.z = SceneDepth.InFrontOf(wallZ, SceneDepth.CollectorTrayOffset);
        art.position = position;
        return true;
    }
}
