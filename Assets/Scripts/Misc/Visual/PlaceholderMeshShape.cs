using UnityEngine;

/// <summary>
/// Placeholder art made of a simple procedural mesh (rectangle or disc) in the XY plane,
/// facing the camera (-Z), tinted through a MaterialPropertyBlock.
/// To swap in the final drawing: remove this component (or untick generateMesh), then assign
/// your own mesh to the MeshFilter and your material to the MeshRenderer.
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public sealed class PlaceholderMeshShape : MonoBehaviour {
    public enum ShapeKind {
        Rectangle,
        Disc
    }

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    [Tooltip("Untick to keep a mesh assigned by hand on the MeshFilter.")]
    [SerializeField] private bool generateMesh = true;
    [SerializeField] private ShapeKind shape = ShapeKind.Rectangle;
    [Tooltip("Width and height in local units.")]
    [SerializeField] private Vector2 size = Vector2.one;
    [SerializeField, Range(3, 64)] private int discSegments = 24;
    [SerializeField] private Color color = Color.white;

    private Mesh generatedMesh;
    private MaterialPropertyBlock propertyBlock;

    public ShapeKind Shape => shape;
    public Vector2 Size => size;
    public Color Color => color;

    private void OnEnable() {
        Rebuild();
    }

    private void OnValidate() {
        if (isActiveAndEnabled)
            Rebuild();
    }

    private void OnDestroy() {
        if (generatedMesh == null)
            return;

        if (Application.isPlaying)
            Destroy(generatedMesh);
        else
            DestroyImmediate(generatedMesh);
    }

    /// <summary>Regenerates the mesh (when generateMesh is set) and reapplies the color.</summary>
    public void Rebuild() {
        if (generateMesh) {
            MeshFilter filter = GetComponent<MeshFilter>();
            if (generatedMesh == null) {
                generatedMesh = new Mesh { name = "Placeholder" + shape, hideFlags = HideFlags.DontSave };
            }

            Fill(generatedMesh);
            filter.sharedMesh = generatedMesh;
        }

        SetColor(color);
    }

    /// <summary>Tints the renderer without creating a material instance.</summary>
    public void SetColor(Color value) {
        color = value;
        ApplyTint(GetComponent<Renderer>(), value, ref propertyBlock);
    }

    /// <summary>Sets _BaseColor and _Color of a renderer through a property block.</summary>
    public static void ApplyTint(Renderer target, Color value, ref MaterialPropertyBlock block) {
        if (target == null)
            return;

        block ??= new MaterialPropertyBlock();
        target.GetPropertyBlock(block);
        block.SetColor(BaseColorId, value);
        block.SetColor(ColorId, value);
        target.SetPropertyBlock(block);
    }

    private void Fill(Mesh mesh) {
        mesh.Clear();
        Vector2 half = size * 0.5f;

        if (shape == ShapeKind.Rectangle) {
            mesh.vertices = new[] {
                new Vector3(-half.x, -half.y, 0f),
                new Vector3(-half.x, half.y, 0f),
                new Vector3(half.x, half.y, 0f),
                new Vector3(half.x, -half.y, 0f)
            };
            mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        } else {
            int segments = Mathf.Max(3, discSegments);
            var vertices = new Vector3[segments + 1];
            var uvs = new Vector2[segments + 1];
            var triangles = new int[segments * 3];
            vertices[0] = Vector3.zero;
            uvs[0] = new Vector2(0.5f, 0.5f);

            for (int i = 0; i < segments; i++) {
                float angle = i * Mathf.PI * 2f / segments;
                float cos = Mathf.Cos(angle);
                float sin = Mathf.Sin(angle);
                vertices[i + 1] = new Vector3(cos * half.x, sin * half.y, 0f);
                uvs[i + 1] = new Vector2(0.5f + cos * 0.5f, 0.5f + sin * 0.5f);

                // Clockwise seen from the camera (-Z) so the face is visible.
                triangles[i * 3] = 0;
                triangles[i * 3 + 1] = (i + 1) % segments + 1;
                triangles[i * 3 + 2] = i + 1;
            }

            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.triangles = triangles;
        }

        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
    }
}
