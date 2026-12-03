using UnityEngine;

/// <summary>
/// Purely visual feedback on one player forearm. It only reads the grab and attack state and never
/// touches physics:
/// - grab (the hand attractor is active): two small pincers slide out of the sides of the forearm and
///   open, they close on a held object and slide back in when the grab is released;
/// - attack (the hand hitbox is active): the whole forearm lights up. While glowing, the forearm sprites
///   use a copy of the URP 2D lit sprite shader ("Cowboya/2D/Sprite-Lit-Forearm-Glow") that screen-blends
///   the lit colour toward Glow Color after lighting, so even a pale drawing visibly brightens. A short
///   flash marks the strike start and the glow is held a minimum time so a strike that lands at once
///   still shows. The original material is put back when the glow has faded.
/// Sits on the forearm bone (the parent of the hitbox and grab box), pincers are created as its children.
/// </summary>
[DisallowMultipleComponent]
public class ForearmFeedbackVisual : MonoBehaviour {
    /// <summary>Name of the glow shader used when no glow material is assigned.</summary>
    public const string GlowShaderName = "Cowboya/2D/Sprite-Lit-Forearm-Glow";

    /// <summary>Shader property holding the glow colour.</summary>
    public static readonly int GlowColorPropertyId = Shader.PropertyToID("_GlowColor");

    /// <summary>Shader property holding the glow amount (0 = none, 1 = fully lifted to the glow colour).</summary>
    public static readonly int GlowAmountPropertyId = Shader.PropertyToID("_GlowAmount");

    [Header("Sources (read only)")]
    [SerializeField, Tooltip("Grab attractor of this hand: pincers are out while it is active.")]
    private GrabHandAttractor grabSource;
    [SerializeField, Tooltip("Attack hitbox of this hand: the forearm glows while it is active.")]
    private AttackHitbox attackSource;
    [SerializeField, Tooltip("Optional: when this arm holds something, the pincers close on it.")]
    private CowboyGrabController grabController;
    [SerializeField] private CowboyArmSide arm = CowboyArmSide.Right;

    [Header("Pincers (mesh)")]
    [SerializeField, Tooltip("Pincer mesh, pointing right (+X) with its base at the origin. Empty = built-in placeholder claw (simple shapes). The lower pincer is the same mesh mirrored on Y.")]
    private Mesh pincerMesh;
    [SerializeField, Tooltip("Pincer material (put the drawing here). Empty = the forearm material tinted with Pincer Color. The placeholder UVs cover its bounding box (0..1).")]
    private Material pincerMaterial;
    [SerializeField, Tooltip("Vertex colour of the placeholder claw (multiplied by the material).")]
    private Color pincerColor = new Color(0.62f, 0.65f, 0.7f, 1f);
    [SerializeField, Tooltip("Optional existing pincer objects. Created automatically under this bone when empty.")]
    private MeshRenderer upperPincer;
    [SerializeField] private MeshRenderer lowerPincer;
    [SerializeField, Min(0.01f), Tooltip("Seconds to slide out and open when the grab starts.")]
    private float extendDuration = 0.12f;
    [SerializeField, Min(0.01f), Tooltip("Seconds to slide back in when the grab is released.")]
    private float retractDuration = 0.1f;
    [SerializeField, Tooltip("Place the pincers from the bone's BoxCollider2D (the forearm outline): retracted inside it, fully out just past its long sides, near its tip. Off = use the two offsets below as they are.")]
    private bool placeFromBoneCollider = true;
    [SerializeField, Min(0f), Tooltip("With Place From Bone Collider: how far past the forearm side the pincer base sits when fully out.")]
    private float sideOutset = 0.08f;
    [SerializeField, Min(0f), Tooltip("With Place From Bone Collider: distance from the forearm tip back to the pincer base, along the forearm.")]
    private float tipInset = 0.45f;
    [SerializeField, Tooltip("Local position (bone space) of the upper pincer when retracted. The lower one is mirrored on Y. Computed from the bone collider when Place From Bone Collider is on.")]
    private Vector2 retractedOffset = new Vector2(1.15f, 0.1f);
    [SerializeField, Tooltip("Local position (bone space) of the upper pincer when fully out. The lower one is mirrored on Y. Computed from the bone collider when Place From Bone Collider is on.")]
    private Vector2 extendedOffset = new Vector2(1.3f, 0.3f);
    [SerializeField, Tooltip("Opening angle (degrees) of each pincer while grabbing with nothing held.")]
    private float openAngle = 35f;
    [SerializeField, Tooltip("Angle (degrees) of each pincer once something is held (closed on it).")]
    private float holdAngle = 8f;
    [SerializeField, Min(0.01f)] private float pincerScale = 0.7f;
    [SerializeField, Tooltip("Sorting order relative to the forearm sprite. Positive draws the pincers over the forearm edge so they always show; negative hides whatever part overlaps the forearm.")]
    private int sortingOrderOffset = 1;
    [SerializeField, Tooltip("Sorting order used when no forearm renderer is assigned.")]
    private int fallbackSortingOrder = 20;

    [Header("Attack glow")]
    [SerializeField, Tooltip("Forearm sprites made brighter during the attack.")]
    private SpriteRenderer[] forearmRenderers = new SpriteRenderer[0];
    [SerializeField, Tooltip("Material using the 'Cowboya/2D/Sprite-Lit-Forearm-Glow' shader, put on the forearm sprites while they glow (a private copy is made). Empty = built from the shader.")]
    private Material glowMaterial;
    [SerializeField, Tooltip("Colour the forearm is lifted toward. Light colours give the strongest glow.")]
    private Color glowColor = new Color(1f, 0.82f, 0.62f, 1f);
    [SerializeField, Range(0f, 1f), Tooltip("Steady glow strength during the attack (0 = none, 1 = forearm fully lifted to the glow colour).")]
    private float glowStrength = 0.65f;
    [SerializeField, Range(0f, 1f), Tooltip("Extra strength added at the very start of a strike (total is capped at 1).")]
    private float flashBoost = 0.35f;
    [SerializeField, Min(0f), Tooltip("Duration (seconds) of the start-of-strike flash.")]
    private float flashDuration = 0.1f;
    [SerializeField, Min(0f), Tooltip("Minimum time (seconds) the glow stays at full strength after a strike starts, even if the strike lands and ends at once.")]
    private float minimumGlowTime = 0.18f;
    [SerializeField, Min(0.001f), Tooltip("Seconds to reach full glow.")]
    private float glowFadeIn = 0.03f;
    [SerializeField, Min(0.001f), Tooltip("Seconds to fade back to normal once the attack is over.")]
    private float glowFadeOut = 0.2f;

    private float pincerDeploy;
    private float pincerOpen;
    private float glowAmount;
    private float flashTimer;
    private float holdTimer;
    private bool offsetsResolved;
    private bool wasAttacking;
    private Material glowInstance;
    private Material[] originalMaterials;
    private bool glowMaterialMissingLogged;

    /// <summary>0 = pincers fully retracted, 1 = fully out.</summary>
    public float PincerDeploy => pincerDeploy;

    /// <summary>True while the pincers are visible (at least partly out).</summary>
    public bool PincersVisible => upperPincer != null && upperPincer.enabled;

    /// <summary>0 = no glow, 1 = full attack glow (envelope, before strength and flash).</summary>
    public float GlowAmount => glowAmount;

    /// <summary>Glow amount currently sent to the shader (strength and flash included, 0..1).</summary>
    public float AppliedGlowAmount { get; private set; }

    /// <summary>Private glow material put on the forearm sprites while glowing (null until first needed).</summary>
    public Material GlowMaterialInstance => glowInstance;

    public MeshRenderer UpperPincer => upperPincer;
    public MeshRenderer LowerPincer => lowerPincer;

    /// <summary>
    /// Wires the component from code (tests, tools).
    /// </summary>
    public void Configure(GrabHandAttractor grab, AttackHitbox attack, SpriteRenderer[] forearms) {
        RestoreOriginalMaterials();
        grabSource = grab;
        attackSource = attack;
        forearmRenderers = forearms ?? new SpriteRenderer[0];
    }

    private void LateUpdate() {
        Tick(Time.deltaTime);
    }

    private void OnDisable() {
        pincerDeploy = 0f;
        pincerOpen = 0f;
        glowAmount = 0f;
        flashTimer = 0f;
        holdTimer = 0f;
        wasAttacking = false;
        AppliedGlowAmount = 0f;
        ApplyPincers();
        RestoreOriginalMaterials();
    }

    private void OnDestroy() {
        RestoreOriginalMaterials();
        if (glowInstance != null) {
            DestroyGlowInstance();
        }
    }

    /// <summary>
    /// Advances the pincer and glow animations by <paramref name="deltaTime"/> seconds from the current
    /// grab/attack state.
    /// </summary>
    public void Tick(float deltaTime) {
        ResolvePincerOffsets();
        EnsurePincers();
        deltaTime = Mathf.Max(0f, deltaTime);
        UpdatePincers(deltaTime);
        UpdateGlow(deltaTime);
    }

    /// <summary>Local position (bone space) of the upper pincer when fully out.</summary>
    public Vector2 ExtendedOffset => extendedOffset;

    private void ResolvePincerOffsets() {
        if (offsetsResolved) {
            return;
        }

        offsetsResolved = true;
        if (!placeFromBoneCollider) {
            return;
        }

        BoxCollider2D outline = GetComponent<BoxCollider2D>();
        if (outline == null) {
            return;
        }

        float halfHeight = Mathf.Abs(outline.size.y) * 0.5f + Mathf.Abs(outline.offset.y);
        float tipX = outline.offset.x + Mathf.Abs(outline.size.x) * 0.5f;
        float baseX = tipX - tipInset;
        retractedOffset = new Vector2(baseX, halfHeight * 0.4f);
        extendedOffset = new Vector2(baseX, halfHeight + sideOutset);
    }

    private bool IsGrabActive() {
        return grabSource != null && grabSource.IsActive;
    }

    private bool IsAttackActive() {
        return attackSource != null && attackSource.IsActive;
    }

    private bool IsHolding() {
        return grabController != null && grabController.HasHeldObject(arm);
    }

    private void UpdatePincers(float deltaTime) {
        bool grabbing = IsGrabActive();
        float duration = grabbing ? extendDuration : retractDuration;
        pincerDeploy = Mathf.MoveTowards(pincerDeploy, grabbing ? 1f : 0f, deltaTime / duration);

        float targetOpen = grabbing ? (IsHolding() ? holdAngle : openAngle) : 0f;
        float openSpeed = Mathf.Max(Mathf.Abs(openAngle), Mathf.Abs(holdAngle), 1f) / extendDuration;
        pincerOpen = Mathf.MoveTowards(pincerOpen, targetOpen, openSpeed * deltaTime);

        ApplyPincers();
    }

    private void ApplyPincers() {
        float eased = Mathf.SmoothStep(0f, 1f, pincerDeploy);
        Vector2 offset = Vector2.Lerp(retractedOffset, extendedOffset, eased);
        float angle = pincerOpen * eased;
        bool visible = pincerDeploy > 0.001f;
        PlacePincer(upperPincer, new Vector3(offset.x, offset.y, 0f), angle, 1f, visible);
        PlacePincer(lowerPincer, new Vector3(offset.x, -offset.y, 0f), -angle, -1f, visible);
    }

    private void PlacePincer(MeshRenderer pincer, Vector3 localPosition, float angle, float mirrorY, bool visible) {
        if (pincer == null) {
            return;
        }

        Transform pincerTransform = pincer.transform;
        pincerTransform.localPosition = localPosition;
        pincerTransform.localRotation = Quaternion.Euler(0f, 0f, angle);
        float scale = pincerScale * Mathf.Lerp(0.6f, 1f, Mathf.Clamp01(pincerDeploy));
        pincerTransform.localScale = new Vector3(scale, scale * mirrorY, 1f);
        pincer.enabled = visible;
    }

    private void UpdateGlow(float deltaTime) {
        bool attacking = IsAttackActive();
        if (attacking && !wasAttacking) {
            flashTimer = flashDuration;
            holdTimer = minimumGlowTime;
        }

        wasAttacking = attacking;
        flashTimer = Mathf.Max(0f, flashTimer - deltaTime);
        holdTimer = Mathf.Max(0f, holdTimer - deltaTime);
        bool lit = attacking || holdTimer > 0f;
        float fade = lit ? glowFadeIn : glowFadeOut;
        glowAmount = Mathf.MoveTowards(glowAmount, lit ? 1f : 0f, deltaTime / fade);
        ApplyGlow();
    }

    private void ApplyGlow() {
        float flash = flashDuration > 0f ? flashBoost * (flashTimer / flashDuration) : 0f;
        AppliedGlowAmount = Mathf.Clamp01((glowStrength + flash) * glowAmount);
        if (AppliedGlowAmount <= 0f) {
            RestoreOriginalMaterials();
            return;
        }

        Material material = GetGlowInstance();
        if (material == null) {
            return;
        }

        material.SetColor(GlowColorPropertyId, glowColor);
        material.SetFloat(GlowAmountPropertyId, AppliedGlowAmount);
        SwapToGlowMaterial(material);
    }

    private Material GetGlowInstance() {
        if (glowInstance != null) {
            return glowInstance;
        }

        if (glowMaterial != null) {
            glowInstance = new Material(glowMaterial);
        } else {
            Shader shader = Shader.Find(GlowShaderName);
            if (shader != null) {
                glowInstance = new Material(shader);
            }
        }

        if (glowInstance == null) {
            if (!glowMaterialMissingLogged) {
                Debug.LogWarning("[ForearmFeedbackVisual] No glow material and shader '" + GlowShaderName + "' not found: the attack glow is disabled.", this);
                glowMaterialMissingLogged = true;
            }

            return null;
        }

        glowInstance.name = "ForearmAttackGlow (" + name + ")";
        glowInstance.hideFlags = HideFlags.DontSave;
        return glowInstance;
    }

    private void SwapToGlowMaterial(Material material) {
        if (forearmRenderers == null) {
            return;
        }

        if (originalMaterials == null) {
            originalMaterials = new Material[forearmRenderers.Length];
            for (int i = 0; i < forearmRenderers.Length; i++) {
                originalMaterials[i] = forearmRenderers[i] != null ? forearmRenderers[i].sharedMaterial : null;
            }
        }

        for (int i = 0; i < forearmRenderers.Length; i++) {
            SpriteRenderer forearm = forearmRenderers[i];
            if (forearm != null && forearm.sharedMaterial != material) {
                forearm.sharedMaterial = material;
            }
        }
    }

    private void RestoreOriginalMaterials() {
        if (originalMaterials == null) {
            return;
        }

        int count = forearmRenderers != null ? Mathf.Min(forearmRenderers.Length, originalMaterials.Length) : 0;
        for (int i = 0; i < count; i++) {
            SpriteRenderer forearm = forearmRenderers[i];
            if (forearm != null && forearm.sharedMaterial == glowInstance) {
                forearm.sharedMaterial = originalMaterials[i];
            }
        }

        originalMaterials = null;
    }

    private void DestroyGlowInstance() {
        if (Application.isPlaying) {
            Destroy(glowInstance);
        } else {
            DestroyImmediate(glowInstance);
        }

        glowInstance = null;
    }

    /// <summary>
    /// Glow amount a renderer is currently drawn with: the shader's _GlowAmount when its material uses the
    /// glow shader, 0 otherwise.
    /// </summary>
    public static float ReadRenderedGlowAmount(Renderer renderer) {
        if (renderer == null) {
            return 0f;
        }

        Material material = renderer.sharedMaterial;
        if (material == null || !material.HasProperty(GlowAmountPropertyId)) {
            return 0f;
        }

        return material.GetFloat(GlowAmountPropertyId);
    }

    /// <summary>
    /// CPU mirror of the shader's glow step (screen blend toward <paramref name="glow"/>), applied after
    /// lighting. Used to check how much a given pixel colour is lifted.
    /// </summary>
    public static Color ApplyGlowToColor(Color color, Color glow, float amount) {
        amount = Mathf.Clamp01(amount);
        return new Color(
            Screen(color.r, glow.r * amount),
            Screen(color.g, glow.g * amount),
            Screen(color.b, glow.b * amount),
            color.a);
    }

    private static float Screen(float value, float lift) {
        return 1f - (1f - Mathf.Clamp01(value)) * (1f - lift);
    }

    private void EnsurePincers() {
        if (upperPincer != null && lowerPincer != null) {
            return;
        }

        Mesh mesh = pincerMesh;
        if (mesh == null) {
            mesh = BuildPlaceholderPincerMesh(pincerColor);
        }

        if (upperPincer == null) {
            upperPincer = CreatePincer("PincerUpper", mesh, 1f);
        }

        if (lowerPincer == null) {
            lowerPincer = CreatePincer("PincerLower", mesh, -1f);
        }
    }

    private MeshRenderer CreatePincer(string pincerName, Mesh mesh, float mirrorY) {
        var pincerObject = new GameObject(pincerName);
        pincerObject.layer = gameObject.layer;
        pincerObject.transform.SetParent(transform, false);
        pincerObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        var pincer = pincerObject.AddComponent<MeshRenderer>();
        SpriteRenderer reference = FirstForearmRenderer();
        if (reference != null) {
            pincer.sortingLayerID = reference.sortingLayerID;
            pincer.sortingOrder = reference.sortingOrder + sortingOrderOffset;
        } else {
            pincer.sortingOrder = fallbackSortingOrder;
        }

        Material material = pincerMaterial != null ? pincerMaterial : (reference != null ? reference.sharedMaterial : null);
        if (material != null) {
            pincer.sharedMaterial = material;
        }

        pincer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        pincer.receiveShadows = false;
        pincer.enabled = false;
        pincerObject.transform.localPosition = new Vector3(retractedOffset.x, retractedOffset.y * mirrorY, 0f);
        return pincer;
    }

    /// <summary>
    /// Placeholder claw made of simple shapes: a flat hooked blade pointing right (+X), base at the origin,
    /// about 0.6 x 0.2 units, tip bending down toward the forearm axis. UVs span its bounding box (0..1)
    /// so a drawn texture can be put on it through the pincer material.
    /// </summary>
    public static Mesh BuildPlaceholderPincerMesh(Color color) {
        // Upper outline (base to tip) and lower outline (base to just before the tip).
        var vertices = new[] {
            new Vector3(-0.08f, 0.06f, 0f),   // 0 top base
            new Vector3(0.24f, 0.10f, 0f),    // 1 top
            new Vector3(0.40f, 0.08f, 0f),    // 2 top
            new Vector3(0.50f, 0.02f, 0f),    // 3 top, start of the hook
            new Vector3(0.52f, -0.10f, 0f),   // 4 tip
            new Vector3(-0.08f, -0.06f, 0f),  // 5 bottom base
            new Vector3(0.24f, -0.01f, 0f),   // 6 bottom
            new Vector3(0.38f, -0.02f, 0f),   // 7 bottom
            new Vector3(0.44f, -0.08f, 0f),   // 8 inside of the hook
        };
        var triangles = new[] {
            0, 1, 6, 0, 6, 5,
            1, 2, 7, 1, 7, 6,
            2, 3, 8, 2, 8, 7,
            3, 4, 8,
        };

        var bounds = new Rect(-0.08f, -0.10f, 0.60f, 0.20f);
        var uvs = new Vector2[vertices.Length];
        var colors = new Color[vertices.Length];
        Color shade = new Color(color.r * 0.7f, color.g * 0.7f, color.b * 0.7f, color.a);
        for (int i = 0; i < vertices.Length; i++) {
            uvs[i] = new Vector2((vertices[i].x - bounds.xMin) / bounds.width, (vertices[i].y - bounds.yMin) / bounds.height);
            colors[i] = i <= 3 ? color : shade;
        }

        var mesh = new Mesh {
            name = "ForearmPincerPlaceholder",
            vertices = vertices,
            uv = uvs,
            colors = colors,
            triangles = triangles,
        };
        mesh.RecalculateBounds();
        mesh.RecalculateNormals();
        return mesh;
    }

    private SpriteRenderer FirstForearmRenderer() {
        if (forearmRenderers == null) {
            return null;
        }

        for (int i = 0; i < forearmRenderers.Length; i++) {
            if (forearmRenderers[i] != null) {
                return forearmRenderers[i];
            }
        }

        return null;
    }
}
