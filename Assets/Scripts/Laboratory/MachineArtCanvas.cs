using UnityEngine;

/// <summary>
/// Maps a position in a machine texture (fractions from its bottom-left corner) to the world
/// point of the body mesh showing it, through the mesh UVs and the material tiling/offset.
/// The laboratory machine quads cover the whole room canvas (2360x1640 frame, any resolution),
/// so a fraction measured on any texture of that frame lands on the same spot of the machine.
/// </summary>
public sealed class MachineArtCanvas {
    private readonly MeshFilter filter;
    private readonly Transform meshTransform;
    private readonly Vector3[] vertices;
    private readonly Vector2[] uvs;
    private readonly int[] triangles;
    private readonly Vector2 tiling;
    private readonly Vector2 offset;

    public MachineArtCanvas(MeshFilter meshFilter, Material material) {
        filter = meshFilter;
        meshTransform = meshFilter.transform;
        Mesh mesh = meshFilter.sharedMesh;
        vertices = mesh.vertices;
        uvs = mesh.uv;
        triangles = mesh.triangles;
        string property = material.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex";
        tiling = material.GetTextureScale(property);
        offset = material.GetTextureOffset(property);
    }

    /// <summary>
    /// Canvas of the machine body on this object (mesh filter and renderer on the same object),
    /// or null when the mesh or its material is missing.
    /// </summary>
    public static MachineArtCanvas FromBody(GameObject body) {
        if (body == null) {
            return null;
        }

        MeshFilter bodyMesh = body.GetComponent<MeshFilter>();
        MeshRenderer bodyRenderer = body.GetComponent<MeshRenderer>();
        if (bodyMesh == null || bodyMesh.sharedMesh == null || bodyRenderer == null || bodyRenderer.sharedMaterial == null) {
            return null;
        }

        return new MachineArtCanvas(bodyMesh, bodyRenderer.sharedMaterial);
    }

    public MeshFilter Surface => filter;
    public Vector3[] Vertices => vertices;

    /// <summary>World point of the texture fraction, moved by zOffset along world Z (negative = toward the camera).</summary>
    public Vector3 Point(float fx, float fy, float zOffset) {
        if (!TryGetPoint(new Vector2(fx, fy), out Vector3 point)) {
            Debug.LogWarning($"[{nameof(MachineArtCanvas)}] Texture point ({fx}, {fy}) is outside the body mesh.");
        }

        point.z += zOffset;
        return point;
    }

    /// <summary>World size of a texture rectangle centered on (fx, fy).</summary>
    public Vector2 Size(float fx, float fy, float width, float height) {
        TryGetPoint(new Vector2(fx - width * 0.5f, fy - height * 0.5f), out Vector3 a);
        TryGetPoint(new Vector2(fx + width * 0.5f, fy + height * 0.5f), out Vector3 b);
        return new Vector2(Mathf.Abs(b.x - a.x), Mathf.Abs(b.y - a.y));
    }

    public bool TryGetPoint(Vector2 textureFraction, out Vector3 world) {
        world = meshTransform.position;
        if (!TryLocate(textureFraction, out int i0, out int i1, out int i2, out Vector3 weights)) {
            return false;
        }

        Vector3 local = vertices[i0] * weights.x + vertices[i1] * weights.y + vertices[i2] * weights.z;
        world = meshTransform.TransformPoint(local);
        return true;
    }

    /// <summary>Triangle of the mesh showing this texture point, and the point's barycentric weights in it.</summary>
    public bool TryLocate(Vector2 textureFraction, out int i0, out int i1, out int i2, out Vector3 weights) {
        i0 = i1 = i2 = 0;
        weights = Vector3.zero;
        if (uvs == null || uvs.Length != vertices.Length || Mathf.Approximately(tiling.x, 0f) || Mathf.Approximately(tiling.y, 0f)) {
            return false;
        }

        Vector2 uv = new Vector2((textureFraction.x - offset.x) / tiling.x, (textureFraction.y - offset.y) / tiling.y);
        for (int t = 0; t + 2 < triangles.Length; t += 3) {
            if (TryBarycentric(uv, uvs[triangles[t]], uvs[triangles[t + 1]], uvs[triangles[t + 2]], out weights)) {
                i0 = triangles[t];
                i1 = triangles[t + 1];
                i2 = triangles[t + 2];
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Glues the object to the art at this texture point, so it follows the room warp. Returns the follower,
    /// or null when the point is outside the mesh.
    /// </summary>
    public WarpSurfaceFollower Glue(Transform target, Vector2 textureFraction) {
        if (target == null || !TryLocate(textureFraction, out int a, out int b, out int c, out Vector3 weights)) {
            return null;
        }

        WarpSurfaceFollower follower = target.GetComponent<WarpSurfaceFollower>();
        if (follower == null) {
            follower = target.gameObject.AddComponent<WarpSurfaceFollower>();
        }

        follower.Bind(filter, a, b, c, weights, vertices);
        return follower;
    }

    /// <summary>Center and size of a sprite's rect as fractions of its whole texture (from the bottom-left corner).</summary>
    public static bool TryGetSpriteRect(Sprite sprite, out Vector2 center, out Vector2 size) {
        center = size = Vector2.zero;
        if (sprite == null || sprite.texture == null || sprite.texture.width <= 0 || sprite.texture.height <= 0) {
            return false;
        }

        Vector2 texture = new Vector2(sprite.texture.width, sprite.texture.height);
        center = sprite.rect.center / texture;
        size = sprite.rect.size / texture;
        return true;
    }

    /// <summary>
    /// Cuts a sprite out of a full-canvas texture. The rect is in fractions of the texture (from the
    /// bottom-left corner), so it works whatever resolution the texture was imported at.
    /// </summary>
    public static Sprite CutSprite(Texture2D texture, Rect fractionRect, string spriteName = null) {
        if (texture == null) {
            return null;
        }

        float x = Mathf.Clamp(Mathf.Floor(fractionRect.xMin * texture.width), 0f, texture.width - 1f);
        float y = Mathf.Clamp(Mathf.Floor(fractionRect.yMin * texture.height), 0f, texture.height - 1f);
        float xMax = Mathf.Clamp(Mathf.Ceil(fractionRect.xMax * texture.width), x + 1f, texture.width);
        float yMax = Mathf.Clamp(Mathf.Ceil(fractionRect.yMax * texture.height), y + 1f, texture.height);
        Sprite sprite = Sprite.Create(texture, new Rect(x, y, xMax - x, yMax - y), new Vector2(0.5f, 0.5f), 100f);
        sprite.name = string.IsNullOrEmpty(spriteName) ? texture.name : spriteName;
        return sprite;
    }

    private static bool TryBarycentric(Vector2 p, Vector2 a, Vector2 b, Vector2 c, out Vector3 weights) {
        weights = Vector3.zero;
        Vector2 v0 = b - a;
        Vector2 v1 = c - a;
        Vector2 v2 = p - a;
        float denominator = v0.x * v1.y - v1.x * v0.y;
        if (Mathf.Abs(denominator) < 1e-9f) {
            return false;
        }

        float v = (v2.x * v1.y - v1.x * v2.y) / denominator;
        float w = (v0.x * v2.y - v2.x * v0.y) / denominator;
        float u = 1f - v - w;
        const float epsilon = -1e-4f;
        if (u < epsilon || v < epsilon || w < epsilon) {
            return false;
        }

        weights = new Vector3(u, v, w);
        return true;
    }
}
