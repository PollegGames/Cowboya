using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Screens and collect animation of the white-cube machine (MachineBuilder, spawn room).
/// Big screen: preview of the next room to unlock, white cubes stored / white cubes needed, and a
/// status icon (green check when the goal is reached, red cross while the machine is off, on the
/// first laboratory visit). Small screen: free white cubes still in the laboratory.
/// A cube taken by the intake is pulled into the fan and fades out while the CollectingCubeWhite
/// glow rises; the glow fades after the cube is gone.
/// Everything is created at runtime on the machine art, so the layout fractions below can be tuned
/// in the inspector. Added by <see cref="LaboratoryRoom"/> when the prefab does not have it.
/// </summary>
[DisallowMultipleComponent]
public sealed class WhiteCubeMachine : MonoBehaviour {
    // Positions are fractions of the 2360x1640 room canvas (from its bottom-left corner), measured on
    // MachineBuilderOn and the Preview* textures.
    private const string PreviewColorRoomPath = "Furnitures/PreviewUpgradeMachine";
    private const string PreviewStatsRoomPath = "Furnitures/PreviewScreenStats";
    private const string ReadyIconPath = "Furnitures/PreviewCheckGreen";
    private const string LockedIconPath = "Furnitures/PreviewCrossRed";
    private const string CollectGlowPath = "Menu/Screen/CollectingCubeWhite";

    // Where each icon is painted in its texture.
    private static readonly Rect ColorRoomPreviewSource = Rect.MinMaxRect(0.3750f, 0.5098f, 0.3894f, 0.5274f);
    private static readonly Rect StatsRoomPreviewSource = Rect.MinMaxRect(0.4873f, 0.5067f, 0.5140f, 0.5323f);
    private static readonly Rect ReadyIconSource = Rect.MinMaxRect(0.3890f, 0.5012f, 0.3924f, 0.5055f);
    private static readonly Rect LockedIconSource = Rect.MinMaxRect(0.3890f, 0.5006f, 0.3928f, 0.5061f);

    [Header("Big screen")]
    [Tooltip("Area of the room preview (left part of the big screen), canvas fractions.")]
    [SerializeField] private Rect previewArea = Rect.MinMaxRect(0.4877f, 0.5073f, 0.5131f, 0.5311f);
    [Tooltip("Center of the 'white cubes stored' counter, left of the painted slash.")]
    [SerializeField] private Vector2 depositedCenter = new Vector2(0.5205f, 0.5195f);
    [Tooltip("Center of the 'white cubes needed' counter, right of the painted slash.")]
    [SerializeField] private Vector2 requiredCenter = new Vector2(0.5340f, 0.5195f);
    [Tooltip("Center of the check / cross icon.")]
    [SerializeField] private Vector2 statusCenter = new Vector2(0.5340f, 0.5300f);
    [SerializeField, Min(0f)] private float statusHeight = 0.0065f;

    [Header("Small screen")]
    [Tooltip("Center of the 'white cubes left in the laboratory' counter, right of the painted cube.")]
    [SerializeField] private Vector2 remainingCenter = new Vector2(0.5635f, 0.5240f);

    [Header("Digits")]
    [Tooltip("Digit height, canvas fraction.")]
    [SerializeField, Min(0f)] private float digitHeight = 0.011f;

    [Header("Room previews (empty: cut from Resources/Furnitures)")]
    [SerializeField] private Sprite colorRoomPreview;
    [SerializeField] private Sprite statsRoomPreview;
    [Tooltip("No art yet: the preview stays empty while this room is the next one.")]
    [SerializeField] private Sprite upgradesRoomPreview;
    [SerializeField] private Sprite readyIcon;
    [SerializeField] private Sprite lockedIcon;

    [Header("Collect")]
    [Tooltip("Glow over the fan while a cube is collected. Empty: Resources/Menu/Screen/CollectingCubeWhite.")]
    [SerializeField] private Sprite collectGlowSprite;
    [SerializeField, Min(0f)] private float absorbSeconds = 0.35f;
    [SerializeField, Range(0f, 1f)] private float absorbEndScale = 0.4f;
    [Tooltip("Seconds for the glow to fade once the cube is gone.")]
    [SerializeField, Min(0f)] private float glowFadeSeconds = 0.6f;
    [SerializeField] private int glowSortingOrder = 30;

    [Header("Render")]
    [Tooltip("World Z offset toward the camera.")]
    [SerializeField] private float frontOffset = -0.02f;

    private readonly List<GameObject> absorbing = new List<GameObject>();
    private LaboratoryProgress progressOverride;
    private LaboratoryCubeMachine intake;
    private DigitCounterDisplay depositedCounter;
    private DigitCounterDisplay requiredCounter;
    private DigitCounterDisplay remainingCounter;
    private SpriteRenderer previewRenderer;
    private Transform previewRoot;
    private SpriteRenderer statusRenderer;
    private Transform statusRoot;
    private SpriteRenderer glowRenderer;
    private float glowAlpha;
    private bool built;
    private bool hasPreviewRoom;
    private LaboratoryRoomId shownPreviewRoom;

    public LaboratoryProgress Progress => progressOverride ?? LaboratoryCubeMachine.ResolveProgress();
    public DigitCounterDisplay DepositedCounter => depositedCounter;
    public DigitCounterDisplay RequiredCounter => requiredCounter;
    public DigitCounterDisplay RemainingCounter => remainingCounter;
    public SpriteRenderer PreviewRenderer => previewRenderer;
    public SpriteRenderer StatusRenderer => statusRenderer;
    public SpriteRenderer GlowRenderer => glowRenderer;
    public LaboratoryCubeMachine Intake => intake;
    public float GlowAlpha => glowAlpha;

    /// <summary>Room shown in the preview, or false when the preview is empty.</summary>
    public bool TryGetPreviewRoom(out LaboratoryRoomId room) {
        room = shownPreviewRoom;
        return hasPreviewRoom;
    }

    /// <summary>Forces the run state used by the screens. For tests and tools; null restores the default.</summary>
    public void UseProgress(LaboratoryProgress progress) {
        progressOverride = progress;
        RefreshScreens();
    }

    private void Start() {
        TryBuild();
        BindIntake(FindIntake());
        RefreshScreens();
    }

    private void OnDisable() {
        // A cube mid-absorb is already stored: never leave it behind half faded.
        foreach (GameObject cubeObject in absorbing) {
            if (cubeObject != null) {
                Destroy(cubeObject);
            }
        }

        absorbing.Clear();
        glowAlpha = 0f;
        ApplyGlowAlpha();
    }

    private void OnDestroy() {
        BindIntake(null);
    }

    private void Update() {
        RefreshScreens();
        UpdateGlow(Time.deltaTime);
    }

    /// <summary>
    /// Creates the counters, preview, status icon and glow on the machine art. Returns false when the
    /// body mesh, its material or its UVs are missing. Safe to call again.
    /// </summary>
    public bool TryBuild() {
        if (built) {
            return true;
        }

        MachineArtCanvas canvas = MachineArtCanvas.FromBody(gameObject);
        if (canvas == null || !canvas.TryGetPoint(depositedCenter, out _)) {
            Debug.LogWarning($"[{nameof(WhiteCubeMachine)}] Needs the machine body mesh, material and UVs on this object.", this);
            return false;
        }

        depositedCounter = CreateCounter(canvas, "Screen_WhiteStored", depositedCenter);
        requiredCounter = CreateCounter(canvas, "Screen_WhiteNeeded", requiredCenter);
        remainingCounter = CreateCounter(canvas, "Screen_WhiteLeft", remainingCenter);

        previewRoot = CreateAnchor(canvas, "RoomPreview", previewArea.center);
        previewRenderer = ColorCubeSlot.CreateCenteredSprite(previewRoot, null, 4);
        statusRoot = CreateAnchor(canvas, "Status", statusCenter);
        statusRenderer = ColorCubeSlot.CreateCenteredSprite(statusRoot, null, 6);

        Sprite glow = ResolveGlowSprite();
        if (MachineArtCanvas.TryGetSpriteRect(glow, out Vector2 glowCenter, out Vector2 glowSize)) {
            Transform glowRoot = CreateAnchor(canvas, "CollectGlow", glowCenter);
            glowRenderer = ColorCubeSlot.CreateCenteredSprite(glowRoot, glow, glowSortingOrder);
            FitScale(glowRoot, glow, canvas.Size(glowCenter.x, glowCenter.y, glowSize.x, glowSize.y), keepAspect: false);
        }

        built = true;
        return true;
    }

    /// <summary>Uses this intake: its accepted cubes play the collect animation.</summary>
    public void BindIntake(LaboratoryCubeMachine machine) {
        if (intake != null && intake.CubeAbsorber == AbsorbCube) {
            intake.CubeAbsorber = null;
        }

        intake = machine;
        if (intake != null) {
            intake.CubeAbsorber = AbsorbCube;
        }
    }

    private LaboratoryCubeMachine FindIntake() {
        LaboratoryRoom room = GetComponentInParent<LaboratoryRoom>();
        IEnumerable<LaboratoryCubeMachine> candidates = room != null
            ? room.GetComponentsInChildren<LaboratoryCubeMachine>(true)
            : FindObjectsByType<LaboratoryCubeMachine>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (LaboratoryCubeMachine candidate in candidates) {
            if (candidate.Kind == LaboratoryCubeMachineKind.WhiteCubeRoomBuilder) {
                return candidate;
            }
        }

        return null;
    }

    /// <summary>Re-reads the run state and updates every screen.</summary>
    public void RefreshScreens() {
        if (!built) {
            return;
        }

        LaboratoryProgress progress = Progress;
        bool hasNext = false;
        LaboratoryRoomId nextRoom = default;
        int cost = 0;
        if (progress != null) {
            hasNext = progress.TryGetNextRoomToUnlock(out nextRoom, out cost);
        }

        int stored = progress != null ? progress.WhiteCubeMachineBank : 0;
        SetCounter(depositedCounter, hasNext, stored);
        SetCounter(requiredCounter, hasNext, cost);
        SetCounter(remainingCounter, progress != null, progress != null ? progress.GetLaboratoryFreeCubeCount(LaboratoryCubeType.White) : 0);

        Sprite preview = hasNext ? ResolvePreview(nextRoom) : null;
        hasPreviewRoom = preview != null;
        shownPreviewRoom = nextRoom;
        ShowSprite(previewRenderer, previewRoot, preview, previewArea.size, keepAspect: true);

        Sprite status = null;
        if (progress != null) {
            if (!progress.HasVisitedLaboratory) {
                status = ResolveIcon(ref lockedIcon, LockedIconPath, LockedIconSource);
            }
            else if (!hasNext || stored >= cost) {
                status = ResolveIcon(ref readyIcon, ReadyIconPath, ReadyIconSource);
            }
        }

        ShowSprite(statusRenderer, statusRoot, status, new Vector2(statusHeight, statusHeight), keepAspect: true);
    }

    private static void SetCounter(DigitCounterDisplay counter, bool visible, int value) {
        if (counter == null) {
            return;
        }

        if (counter.gameObject.activeSelf != visible) {
            counter.gameObject.SetActive(visible);
        }

        if (visible) {
            counter.SetValue(value);
        }
    }

    private void ShowSprite(SpriteRenderer target, Transform root, Sprite sprite, Vector2 areaFraction, bool keepAspect) {
        if (target == null) {
            return;
        }

        if (target.sprite != sprite) {
            target.sprite = sprite;
            target.transform.localPosition = sprite != null ? -sprite.bounds.center : Vector3.zero;
            MachineArtCanvas canvas = MachineArtCanvas.FromBody(gameObject);
            if (sprite != null && canvas != null) {
                Vector2 center = root == previewRoot ? previewArea.center : statusCenter;
                FitScale(root, sprite, canvas.Size(center.x, center.y, areaFraction.x, areaFraction.y), keepAspect);
            }
        }

        Color color = target.color;
        color.a = sprite != null ? 1f : 0f;
        target.color = color;
        target.enabled = sprite != null;
    }

    private Sprite ResolvePreview(LaboratoryRoomId room) {
        switch (room) {
            case LaboratoryRoomId.ColorCubes:
                return ResolveIcon(ref colorRoomPreview, PreviewColorRoomPath, ColorRoomPreviewSource);
            case LaboratoryRoomId.Stats:
                return ResolveIcon(ref statsRoomPreview, PreviewStatsRoomPath, StatsRoomPreviewSource);
            case LaboratoryRoomId.Upgrades:
                return upgradesRoomPreview;
            default:
                return null;
        }
    }

    private static Sprite ResolveIcon(ref Sprite cached, string texturePath, Rect source) {
        if (cached == null) {
            cached = MachineArtCanvas.CutSprite(Resources.Load<Texture2D>(texturePath), source);
        }

        return cached;
    }

    private Sprite ResolveGlowSprite() {
        if (collectGlowSprite == null) {
            Sprite[] loaded = Resources.LoadAll<Sprite>(CollectGlowPath);
            collectGlowSprite = loaded != null && loaded.Length > 0 ? loaded[0] : null;
        }

        return collectGlowSprite;
    }

    // ---- Collect animation ----

    private void AbsorbCube(CubePickup cube) {
        if (cube == null) {
            return;
        }

        if (!isActiveAndEnabled) {
            Destroy(cube.gameObject);
            return;
        }

        absorbing.Add(cube.gameObject);
        StartCoroutine(AbsorbRoutine(cube.gameObject));
    }

    private IEnumerator AbsorbRoutine(GameObject cubeObject) {
        Vector3 target = glowRenderer != null ? glowRenderer.transform.parent.position
            : intake != null ? intake.transform.position
            : transform.position;
        yield return ColorCubeSlot.AbsorbCube(cubeObject, target, absorbSeconds, absorbEndScale);
        absorbing.Remove(cubeObject);
        if (cubeObject != null) {
            Destroy(cubeObject);
        }
    }

    /// <summary>Glow opacity rises while a cube is absorbed, then fades once it is gone.</summary>
    public void UpdateGlow(float deltaTime) {
        absorbing.RemoveAll(cubeObject => cubeObject == null);
        if (absorbing.Count > 0) {
            glowAlpha = absorbSeconds > 0f ? Mathf.MoveTowards(glowAlpha, 1f, deltaTime / absorbSeconds) : 1f;
        }
        else {
            glowAlpha = glowFadeSeconds > 0f ? Mathf.MoveTowards(glowAlpha, 0f, deltaTime / glowFadeSeconds) : 0f;
        }

        ApplyGlowAlpha();
    }

    private void ApplyGlowAlpha() {
        if (glowRenderer == null) {
            return;
        }

        Color color = glowRenderer.color;
        color.a = glowAlpha;
        glowRenderer.color = color;
        glowRenderer.enabled = glowAlpha > 0f;
    }

    // ---- Layout helpers ----

    private DigitCounterDisplay CreateCounter(MachineArtCanvas canvas, string childName, Vector2 center) {
        Transform anchor = CreateAnchor(canvas, childName, center);
        DigitCounterDisplay display = anchor.gameObject.AddComponent<DigitCounterDisplay>();
        Sprite zero = display.GetDigitSprite(0);
        float spriteHeight = zero != null ? zero.bounds.size.y : 0.3f;
        float worldHeight = canvas.Size(center.x, center.y, 0f, digitHeight).y;
        anchor.localScale = Vector3.one;
        float lossy = Mathf.Max(0.0001f, Mathf.Abs(anchor.lossyScale.y));
        anchor.localScale = Vector3.one * (worldHeight / Mathf.Max(0.0001f, spriteHeight) / lossy);
        display.SetValue(0);
        return display;
    }

    private Transform CreateAnchor(MachineArtCanvas canvas, string childName, Vector2 center) {
        Transform existing = transform.Find(childName);
        if (existing != null) {
            existing.name += "_Old";
            if (Application.isPlaying) {
                Destroy(existing.gameObject);
            }
            else {
                DestroyImmediate(existing.gameObject);
            }
        }

        var anchor = new GameObject(childName).transform;
        anchor.SetParent(transform, false);
        anchor.SetPositionAndRotation(canvas.Point(center.x, center.y, frontOffset), Quaternion.identity);
        canvas.Glue(anchor, center);
        return anchor;
    }

    /// <summary>Scales the root so the sprite covers the world size (fits inside it when keepAspect).</summary>
    private static void FitScale(Transform root, Sprite sprite, Vector2 worldSize, bool keepAspect) {
        Vector2 spriteSize = sprite != null ? (Vector2)sprite.bounds.size : Vector2.zero;
        if (spriteSize.x <= 0f || spriteSize.y <= 0f) {
            return;
        }

        Vector2 scale = new Vector2(worldSize.x / spriteSize.x, worldSize.y / spriteSize.y);
        if (keepAspect) {
            float uniform = Mathf.Min(scale.x, scale.y);
            scale = new Vector2(uniform, uniform);
        }

        root.localScale = Vector3.one;
        Vector3 lossy = root.lossyScale;
        root.localScale = new Vector3(
            scale.x / Mathf.Max(0.0001f, Mathf.Abs(lossy.x)),
            scale.y / Mathf.Max(0.0001f, Mathf.Abs(lossy.y)),
            1f);
    }
}
