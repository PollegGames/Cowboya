using UnityEngine;

/// <summary>
/// Rest-pose measurements of a robot prefab, read from its transforms (works on prefab assets,
/// which have no live renderer or collider bounds).
/// </summary>
public static class EvilBossBodyMetrics {
    /// <summary>World height of the robot's solid body colliders (the ones on rigidbodies).</summary>
    public static float ColliderHeight(GameObject robot) {
        float min = float.MaxValue;
        float max = float.MinValue;
        foreach (Collider2D collider in robot.GetComponentsInChildren<Collider2D>(true)) {
            if (collider.isTrigger || collider.GetComponent<Rigidbody2D>() == null || !TryGetLocalSize(collider, out Vector2 size)) {
                continue;
            }

            foreach (Vector3 corner in Corners(collider.offset, size)) {
                float y = collider.transform.TransformPoint(corner).y;
                min = Mathf.Min(min, y);
                max = Mathf.Max(max, y);
            }
        }

        return max > min ? max - min : 0f;
    }

    /// <summary>
    /// World height covered by the drawn body sprites (enabled renderers that are not hit or grab boxes).
    /// </summary>
    public static float SpriteHeight(GameObject robot, string namePrefix = null) {
        Rect rect = SpriteRect(robot, namePrefix);
        return rect.height;
    }

    /// <summary>World rectangle covered by the drawn body sprites.</summary>
    public static Rect SpriteRect(GameObject robot, string namePrefix = null) {
        float minX = float.MaxValue;
        float minY = float.MaxValue;
        float maxX = float.MinValue;
        float maxY = float.MinValue;
        foreach (SpriteRenderer renderer in robot.GetComponentsInChildren<SpriteRenderer>(true)) {
            if (!IsBodySprite(renderer) || (namePrefix != null && !renderer.name.StartsWith(namePrefix))) {
                continue;
            }

            Bounds bounds = renderer.sprite.bounds;
            foreach (Vector3 corner in Corners(bounds.center, bounds.size)) {
                Vector3 world = renderer.transform.TransformPoint(corner);
                minX = Mathf.Min(minX, world.x);
                minY = Mathf.Min(minY, world.y);
                maxX = Mathf.Max(maxX, world.x);
                maxY = Mathf.Max(maxY, world.y);
            }
        }

        return maxX > minX ? Rect.MinMaxRect(minX, minY, maxX, maxY) : default;
    }

    /// <summary>Whether this renderer shows a piece of the robot's body.</summary>
    public static bool IsBodySprite(SpriteRenderer renderer) {
        return renderer != null && renderer.enabled && renderer.sprite != null && renderer.gameObject.activeSelf
            && renderer.GetComponent<AttackHitbox>() == null && renderer.GetComponent<GrabHandAttractor>() == null;
    }

    /// <summary>World centre of a sprite renderer's sprite.</summary>
    public static Vector2 SpriteCenter(SpriteRenderer renderer) {
        return renderer.transform.TransformPoint(renderer.sprite.bounds.center);
    }

    /// <summary>World centre and longest world side of a box collider.</summary>
    public static Vector2 BoxCenter(BoxCollider2D box, out float longestSide) {
        Vector3 scale = box.transform.lossyScale;
        longestSide = Mathf.Max(Mathf.Abs(box.size.x * scale.x), Mathf.Abs(box.size.y * scale.y));
        return box.transform.TransformPoint(box.offset);
    }

    private static bool TryGetLocalSize(Collider2D collider, out Vector2 size) {
        switch (collider) {
            case BoxCollider2D box:
                size = box.size;
                return true;
            case CapsuleCollider2D capsule:
                size = capsule.size;
                return true;
            case CircleCollider2D circle:
                size = Vector2.one * circle.radius * 2f;
                return true;
            default:
                size = default;
                return false;
        }
    }

    private static Vector3[] Corners(Vector2 center, Vector2 size) {
        Vector2 half = size * 0.5f;
        return new Vector3[] {
            center + new Vector2(-half.x, -half.y),
            center + new Vector2(-half.x, half.y),
            center + new Vector2(half.x, -half.y),
            center + new Vector2(half.x, half.y),
        };
    }
}
