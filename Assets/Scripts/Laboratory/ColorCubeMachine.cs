using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Colored-cube machine (UpgradeStatsMachine). Owns the four color slots and keeps their screens
/// in sync with the run state. Cubes stay stored for the whole run. When the machine head is
/// connected to the player and the lever is pulled down, the upgrade procedure applies the stored
/// cubes one by one (the counters go down) and detaches the head at the end.
/// When this component is in a laboratory room, the room disables the legacy immediate intake.
/// </summary>
[DisallowMultipleComponent]
public sealed class ColorCubeMachine : MonoBehaviour {
    /// <summary>Slot colors from left to right, matching the machine artwork.</summary>
    public static readonly LaboratoryCubeType[] SlotOrder = {
        LaboratoryCubeType.MaxEnergy,
        LaboratoryCubeType.EnergyRecharge,
        LaboratoryCubeType.AttackDamage,
        LaboratoryCubeType.MaxHealth
    };

    public enum ProcedureState {
        Idle = 0,
        Transferring = 1
    }

    [SerializeField] private ColorCubeSlot[] slots = new ColorCubeSlot[0];

    [Header("Upgrade Procedure")]
    [SerializeField] private UpgradeMachineLever lever;
    [SerializeField] private UpgradeMachineHeadLink headLink;
    [Tooltip("Bonus per cube. Empty: defaults (health +10, energy +10, recharge +5, force +5).")]
    [SerializeField] private CubeUpgradeSO upgradeValues;
    [Tooltip("Seconds between two cubes during the procedure.")]
    [SerializeField, Min(0f)] private float secondsPerCube = 0.3f;

    private LaboratoryProgress progressOverride;
    private float nextTickTime;
    private int nextSlotIndex;

    /// <summary>Applies one cube to the player. Replaceable for tests; default uses the connected player.</summary>
    public Func<LaboratoryCubeType, bool> CubeApplier { get; set; }

    public IReadOnlyList<ColorCubeSlot> Slots => slots;
    public UpgradeMachineLever Lever => lever;
    public UpgradeMachineHeadLink HeadLink => headLink;
    public ProcedureState State { get; private set; }

    /// <summary>Raised when the procedure starts (true) and ends (false).</summary>
    public event Action<bool> ProcedureRunning;

    /// <summary>Run state used by the machine: the override when set, else the active laboratory.</summary>
    public LaboratoryProgress Progress => progressOverride ?? LaboratoryCubeMachine.ResolveProgress();

    /// <summary>Forces the run state used by the machine. For tests and tools; null restores the default.</summary>
    public void UseProgress(LaboratoryProgress progress) {
        progressOverride = progress;
        RefreshCounters();
    }

    /// <summary>Assigns the procedure parts. Used by the layout builder and tests.</summary>
    public void ConfigureProcedure(UpgradeMachineLever machineLever, UpgradeMachineHeadLink link) {
        Unsubscribe();
        lever = machineLever;
        headLink = link;
        Subscribe();
    }

    private void Awake() {
        // Not baked in the prefab yet: build the slots, screens, lever and head now. The ProBuilder body
        // mesh may not exist yet at this point; Start tries again.
        if (NeedsLayout()) {
            TryBuildLayout(logFailures: false);
        }

        BindSlots();
    }

    private bool NeedsLayout() {
        bool hasSlots = (slots != null && slots.Length > 0) || GetComponentInChildren<ColorCubeSlot>(true) != null;
        return !hasSlots || lever == null || headLink == null;
    }

    private void OnEnable() {
        Subscribe();
    }

    private void OnDisable() {
        Unsubscribe();
        if (State == ProcedureState.Transferring) {
            EndProcedure(false);
        }
    }

    private void Start() {
        if (NeedsLayout()) {
            TryBuildLayout(logFailures: true);
        }

        ConfigureAnimationPlacements();
        RefreshCounters();
    }

    /// <summary>
    /// The collect smoke and the charging glow are painted on canvases of the same frame as the machine art
    /// (any resolution): their sprite rect gives where and how big they are on the machine. The smoke is painted
    /// on the first slot; the other slots get it shifted by the slot spacing. Returns false when the body
    /// mesh or its UVs are missing (the animations then keep their fallback placement).
    /// </summary>
    public bool ConfigureAnimationPlacements() {
        MeshFilter bodyMesh = GetComponent<MeshFilter>();
        MeshRenderer bodyRenderer = GetComponent<MeshRenderer>();
        if (bodyMesh == null || bodyMesh.sharedMesh == null || bodyRenderer == null || bodyRenderer.sharedMaterial == null) {
            return false;
        }

        var canvas = new MachineArtCanvas(bodyMesh, bodyRenderer.sharedMaterial);
        if (!canvas.TryGetPoint(new Vector2(SlotCenterX[0], SlotCenterY), out _)) {
            return false;
        }

        BindSlots();
        for (int i = 0; i < slots.Length; i++) {
            ColorCubeSlot slot = slots[i];
            int column = slot != null ? Array.IndexOf(SlotOrder, slot.AcceptedType) : -1;
            if (column < 0 || !MachineArtCanvas.TryGetSpriteRect(slot.SmokeSprite, out Vector2 center, out Vector2 size)) {
                continue;
            }

            float shift = SlotCenterX[column] - SlotCenterX[0];
            Vector2 smokeCenter = new Vector2(center.x + shift, center.y);
            Vector3 smokePoint = canvas.Point(smokeCenter.x, smokeCenter.y, 0f);
            Vector3 slotPoint = canvas.Point(SlotCenterX[column], SlotCenterY, 0f);
            slot.ConfigureSmokePlacement(smokePoint - slotPoint, canvas.Size(smokeCenter.x, smokeCenter.y, size.x, size.y));
        }

        UpgradeMachineHead machineHead = ResolveHead();
        if (machineHead != null && MachineArtCanvas.TryGetSpriteRect(machineHead.ChargeGlowSprite, out Vector2 glowCenter, out Vector2 glowSize)) {
            Vector3 glowPoint = canvas.Point(glowCenter.x, glowCenter.y, 0f);
            Vector3 mouthPoint = canvas.Point(HeadMouthPoint.x, HeadMouthPoint.y, 0f);
            machineHead.ConfigureChargeGlowPlacement(glowPoint - mouthPoint, canvas.Size(glowCenter.x, glowCenter.y, glowSize.x, glowSize.y));
        }

        return true;
    }

    private void Update() {
        if (State == ProcedureState.Transferring && Time.time >= nextTickTime) {
            nextTickTime = Time.time + secondsPerCube;
            TickProcedure();
        }

        RefreshCounters();
    }

    /// <summary>Re-reads every count from the run state and updates the screens.</summary>
    public void RefreshCounters() {
        LaboratoryProgress progress = Progress;
        for (int i = 0; i < slots.Length; i++) {
            ColorCubeSlot slot = slots[i];
            if (slot != null && slot.Counter != null) {
                slot.Counter.SetValue(progress != null ? progress.GetColorMachineCount(slot.AcceptedType) : 0);
            }
        }
    }

    // ---- Procedure ----

    /// <summary>
    /// Starts the upgrade when the head is connected and cubes are stored. Called when the lever
    /// reaches the bottom. Returns true when the procedure started.
    /// </summary>
    public bool TryStartProcedure() {
        if (State == ProcedureState.Transferring) {
            return false;
        }

        if (headLink == null || !headLink.IsConnected) {
            Debug.Log("[Laboratory] Lever pulled, but the machine head is not connected to the player.", this);
            return false;
        }

        LaboratoryProgress progress = Progress;
        if (progress == null || progress.ColorMachineTotal <= 0) {
            Debug.Log("[Laboratory] Lever pulled, but the machine holds no cube.", this);
            return false;
        }

        State = ProcedureState.Transferring;
        nextSlotIndex = 0;
        nextTickTime = Time.time + secondsPerCube;
        Debug.Log($"[Laboratory] Upgrade procedure started: {progress.ColorMachineTotal} cube(s).", this);
        ProcedureRunning?.Invoke(true);
        return true;
    }

    /// <summary>
    /// Applies one stored cube, taking the colors in turn so every counter goes down together.
    /// Ends the procedure when the head is disconnected or the machine is empty.
    /// </summary>
    public void TickProcedure() {
        if (State != ProcedureState.Transferring) {
            return;
        }

        if (headLink == null || !headLink.IsConnected) {
            Debug.Log("[Laboratory] Upgrade procedure stopped: head disconnected. The remaining cubes stay stored.", this);
            EndProcedure(false);
            return;
        }

        LaboratoryProgress progress = Progress;
        if (progress == null || !TryTakeNextCube(progress, out LaboratoryCubeType type)) {
            EndProcedure(true);
            return;
        }

        ApplyCube(type);
        ResolveHead()?.PlayChargePulse(Mathf.Max(secondsPerCube, 0.2f));
        RefreshCounters();

        if (progress.ColorMachineTotal <= 0) {
            EndProcedure(true);
        }
    }

    private UpgradeMachineHead head;

    private UpgradeMachineHead ResolveHead() {
        if (head == null) {
            head = GetComponentInChildren<UpgradeMachineHead>(true);
        }

        return head;
    }

    private bool TryTakeNextCube(LaboratoryProgress progress, out LaboratoryCubeType type) {
        for (int offset = 0; offset < SlotOrder.Length; offset++) {
            int index = (nextSlotIndex + offset) % SlotOrder.Length;
            if (progress.TryTakeColorMachineCube(SlotOrder[index])) {
                type = SlotOrder[index];
                nextSlotIndex = (index + 1) % SlotOrder.Length;
                return true;
            }
        }

        type = default;
        return false;
    }

    private void ApplyCube(LaboratoryCubeType type) {
        if (CubeApplier != null) {
            CubeApplier(type);
            return;
        }

        if (upgradeValues == null) {
            upgradeValues = ScriptableObject.CreateInstance<CubeUpgradeSO>();
        }

        LaboratoryCubeMachine.ApplyCubeToPlayer(type, headLink != null ? headLink.ConnectedPlayer : null, upgradeValues, this);
    }

    private void EndProcedure(bool completed) {
        State = ProcedureState.Idle;
        if (completed) {
            Debug.Log("[Laboratory] Upgrade procedure finished: every stored cube was applied.", this);
            headLink?.Detach();
        }

        ProcedureRunning?.Invoke(false);
    }

    private void OnLeverPulledDown() {
        TryStartProcedure();
    }

    private void Subscribe() {
        if (lever != null) {
            lever.PulledDown -= OnLeverPulledDown;
            lever.PulledDown += OnLeverPulledDown;
        }
    }

    private void Unsubscribe() {
        if (lever != null) {
            lever.PulledDown -= OnLeverPulledDown;
        }
    }

    private void BindSlots() {
        if (slots == null || slots.Length == 0) {
            slots = GetComponentsInChildren<ColorCubeSlot>(true);
        }

        for (int i = 0; i < slots.Length; i++) {
            if (slots[i] != null) {
                slots[i].Bind(this);
            }
        }
    }

    // The machine quads cover the whole 2360x1640 room canvas; these are positions in that canvas,
    // as fractions from its bottom-left corner, measured on the machine textures.
    private static readonly float[] SlotCenterX = { 0.5406f, 0.5708f, 0.6010f, 0.6313f };
    private const float SlotCenterY = 0.484f;
    private static readonly Vector2 SlotSize = new Vector2(0.024f, 0.038f);
    private static readonly float[] ScreenCenterX = { 0.546f, 0.576f, 0.606f, 0.636f };
    private const float ScreenCenterY = 0.522f;
    private const float DigitHeightFraction = 0.010f;
    private const float DigitSpriteHeight = 0.3f;
    // Lever art (UpgradeStatsMachineActiveHandle): x 0.655..0.665, y 0.495..0.517. Pivot = bottom of the stem.
    private static readonly Vector2 LeverCenter = new Vector2(0.660f, 0.506f);
    private static readonly Vector2 LeverGrabSize = new Vector2(0.016f, 0.030f);
    private static readonly Vector2 LeverPivot = new Vector2(0.660f, 0.495f);
    private const float LeverPullFraction = 0.022f; // About the lever art height.
    // Head art (UpgradeStatsMachineHeadConnection): x 0.678..0.699, y 0.527..0.556; cyan mouth at the bottom.
    private static readonly Vector2 HeadCenter = new Vector2(0.6886f, 0.5415f);
    private static readonly Vector2 HeadSize = new Vector2(0.0212f, 0.0293f);
    private static readonly Vector2 HeadMouthPoint = new Vector2(0.6886f, 0.5305f);
    // Tube art (UpgradeStatsMachineTubeConnection): leaves the machine at (1570, 738) px, enters the head at (1618, 738) px.
    private static readonly Vector2 TubeAnchorPoint = new Vector2(0.6653f, 0.5500f);
    private static readonly Vector2 TubeEndPoint = new Vector2(0.6856f, 0.5500f);
    private const int GrabbableLayer = 13; // CubeUpgrade: in the player's grab mask.

    /// <summary>
    /// Creates (or re-places) the four slots and screens, the lever grab zone and its pivot, the grabbable head
    /// and the tube anchor. Runs by itself when the machine starts without slots; from the component menu
    /// (Build Slots And Screens) it bakes them in the prefab so they can be adjusted by hand (running it
    /// again resets their positions). Children keep a world-aligned rotation: the body mesh is rotated and
    /// 2D colliders must stay in the XY plane. Returns false when the body mesh or its UVs are missing.
    /// </summary>
    [ContextMenu("Build Slots And Screens")]
    public void BuildLayout() {
        TryBuildLayout(logFailures: true);
    }

    /// <summary>Builds the layout; returns false (and optionally logs why) when the body mesh or its UVs are missing.</summary>
    public bool TryBuildLayout(bool logFailures) {
        MeshFilter bodyMesh = GetComponent<MeshFilter>();
        MeshRenderer bodyRenderer = GetComponent<MeshRenderer>();
        if (bodyMesh == null || bodyMesh.sharedMesh == null || bodyRenderer == null || bodyRenderer.sharedMaterial == null) {
            if (logFailures) {
                Debug.LogWarning($"[{nameof(ColorCubeMachine)}] Needs the machine body mesh and material on the same object.", this);
            }
            return false;
        }

        var canvas = new MachineArtCanvas(bodyMesh, bodyRenderer.sharedMaterial);
        if (!canvas.TryGetPoint(new Vector2(SlotCenterX[0], SlotCenterY), out _)) {
            if (logFailures) {
                Debug.LogWarning($"[{nameof(ColorCubeMachine)}] Could not find the machine art on the body mesh UVs.", this);
            }
            return false;
        }

        float frontOffset = -0.02f;
        var built = new List<ColorCubeSlot>();

        for (int i = 0; i < SlotOrder.Length; i++) {
            LaboratoryCubeType type = SlotOrder[i];

            Transform screen = FindOrCreateChild($"Screen_{type}");
            screen.SetPositionAndRotation(canvas.Point(ScreenCenterX[i], ScreenCenterY, frontOffset), Quaternion.identity);
            float digitScale = canvas.Size(ScreenCenterX[i], ScreenCenterY, 0f, DigitHeightFraction).y / DigitSpriteHeight;
            screen.localScale = Vector3.one;
            screen.localScale = Vector3.one * (digitScale / Mathf.Max(0.0001f, screen.lossyScale.y));
            DigitCounterDisplay display = GetOrAdd<DigitCounterDisplay>(screen.gameObject);
            display.SetValue(0);
            Glue(screen, canvas, new Vector2(ScreenCenterX[i], ScreenCenterY));

            Transform slotTransform = FindOrCreateChild($"Slot_{type}");
            slotTransform.SetPositionAndRotation(canvas.Point(SlotCenterX[i], SlotCenterY, 0f), Quaternion.identity);
            slotTransform.localScale = Vector3.one;
            BoxCollider2D area = GetOrAdd<BoxCollider2D>(slotTransform.gameObject);
            area.isTrigger = true;
            area.size = WorldSizeToLocal(slotTransform, canvas.Size(SlotCenterX[i], SlotCenterY, SlotSize.x, SlotSize.y));
            ColorCubeSlot slot = GetOrAdd<ColorCubeSlot>(slotTransform.gameObject);
            slot.Configure(type, display);
            Glue(slotTransform, canvas, new Vector2(SlotCenterX[i], SlotCenterY));
            MarkDirty(slot);
            built.Add(slot);
        }

        // Lever: world-aligned grab zone, pivot marker, Handle mesh as the flipping art.
        Transform pivotPoint = FindOrCreateChild("LeverPivot");
        pivotPoint.SetPositionAndRotation(canvas.Point(LeverPivot.x, LeverPivot.y, 0f), Quaternion.identity);
        Glue(pivotPoint, canvas, LeverPivot);
        Transform leverGrab = FindOrCreateChild("LeverGrab");
        leverGrab.SetPositionAndRotation(canvas.Point(LeverCenter.x, LeverCenter.y, 0f), Quaternion.identity);
        Glue(leverGrab, canvas, LeverCenter);
        leverGrab.localScale = Vector3.one;
        leverGrab.gameObject.layer = GrabbableLayer;
        BoxCollider2D leverArea = GetOrAdd<BoxCollider2D>(leverGrab.gameObject);
        leverArea.isTrigger = true;
        leverArea.size = WorldSizeToLocal(leverGrab, canvas.Size(LeverCenter.x, LeverCenter.y, LeverGrabSize.x, LeverGrabSize.y));
        UpgradeMachineLever machineLever = GetOrAdd<UpgradeMachineLever>(leverGrab.gameObject);
        float pullDistance = canvas.Size(LeverCenter.x, LeverCenter.y, 0f, LeverPullFraction).y;
        machineLever.Configure(transform.Find("Handle"), pivotPoint, pullDistance);
        MarkDirty(machineLever);

        // Head and tube: the tube leaves the machine at TubeAnchor; HeadGrab (with HeadMouth and TubeEnd
        // as children) is the grabbable head that moves the Head art and stretches the Tube art.
        Transform oldHook = transform.Find("HeadHook"); // Step 2 marker, replaced by TubeAnchor.
        if (oldHook != null) {
            DestroyLayoutObject(oldHook.gameObject);
        }

        Transform tubeAnchor = FindOrCreateChild("TubeAnchor");
        tubeAnchor.SetPositionAndRotation(canvas.Point(TubeAnchorPoint.x, TubeAnchorPoint.y, 0f), Quaternion.identity);
        Glue(tubeAnchor, canvas, TubeAnchorPoint);
        Transform headRest = FindOrCreateChild("HeadRest");
        headRest.SetPositionAndRotation(canvas.Point(HeadCenter.x, HeadCenter.y, 0f), Quaternion.identity);
        Glue(headRest, canvas, HeadCenter);
        UpgradeMachineHeadLink link = GetOrAdd<UpgradeMachineHeadLink>(gameObject);
        link.Configure(tubeAnchor, link.ConnectRadius, link.MaxDistance, proximity: false);
        MarkDirty(link);

        Transform headGrab = FindOrCreateChild("HeadGrab");
        headGrab.SetPositionAndRotation(canvas.Point(HeadCenter.x, HeadCenter.y, 0f), Quaternion.identity);
        headGrab.localScale = Vector3.one;
        headGrab.gameObject.layer = GrabbableLayer;
        BoxCollider2D headArea = GetOrAdd<BoxCollider2D>(headGrab.gameObject);
        headArea.isTrigger = true;
        headArea.size = WorldSizeToLocal(headGrab, canvas.Size(HeadCenter.x, HeadCenter.y, HeadSize.x, HeadSize.y));
        Transform mouth = FindOrCreateChild(headGrab, "HeadMouth");
        mouth.SetPositionAndRotation(canvas.Point(HeadMouthPoint.x, HeadMouthPoint.y, 0f), Quaternion.identity);
        Transform tubeEnd = FindOrCreateChild(headGrab, "TubeEnd");
        tubeEnd.SetPositionAndRotation(canvas.Point(TubeEndPoint.x, TubeEndPoint.y, 0f), Quaternion.identity);
        UpgradeMachineHead machineHead = GetOrAdd<UpgradeMachineHead>(headGrab.gameObject);
        machineHead.Configure(link, transform.Find("Head"), transform.Find("Tube"), tubeAnchor, tubeEnd, mouth, headRest);
        MarkDirty(machineHead);

        Unsubscribe();
        slots = built.ToArray();
        lever = machineLever;
        headLink = link;
        BindSlots();
        if (isActiveAndEnabled) {
            Subscribe();
        }

        MarkDirty(this);
        Debug.Log("[Laboratory] Colored-cube machine layout built: 4 slots, screens, lever and head.", this);
        return true;
    }

    /// <summary>Glues the object to the machine art at this texture point, so it follows the room warp.</summary>
    private void Glue(Transform target, MachineArtCanvas canvas, Vector2 textureFraction) {
        if (!canvas.TryLocate(textureFraction, out int a, out int b, out int c, out Vector3 weights)) {
            return;
        }

        WarpSurfaceFollower follower = GetOrAdd<WarpSurfaceFollower>(target.gameObject);
        follower.Bind(GetComponent<MeshFilter>(), a, b, c, weights, canvas.Vertices);
        MarkDirty(follower);
    }

    private static void MarkDirty(UnityEngine.Object target) {
#if UNITY_EDITOR
        if (!Application.isPlaying && target != null) {
            UnityEditor.EditorUtility.SetDirty(target);
        }
#endif
    }

    private static void DestroyLayoutObject(GameObject target) {
        if (Application.isPlaying) {
            Destroy(target);
        }
        else {
            DestroyImmediate(target);
        }
    }

    private static Vector2 WorldSizeToLocal(Transform target, Vector2 worldSize) {
        Vector3 lossy = target.lossyScale;
        return new Vector2(
            worldSize.x / Mathf.Max(0.0001f, Mathf.Abs(lossy.x)),
            worldSize.y / Mathf.Max(0.0001f, Mathf.Abs(lossy.y)));
    }

    private Transform FindOrCreateChild(string childName) {
        return FindOrCreateChild(transform, childName);
    }

    private static Transform FindOrCreateChild(Transform parent, string childName) {
        Transform child = parent.Find(childName);
        if (child != null) {
            return child;
        }

        var go = new GameObject(childName);
        go.transform.SetParent(parent, false);
        return go.transform;
    }

    private static T GetOrAdd<T>(GameObject go) where T : Component {
        T component = go.GetComponent<T>();
        return component != null ? component : go.AddComponent<T>();
    }
}
