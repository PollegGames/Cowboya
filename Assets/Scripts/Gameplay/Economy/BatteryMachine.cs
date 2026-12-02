using System;
using System.Collections;
using UnityEngine;

/// <summary>One battery sold by the <see cref="BatteryMachine"/>.</summary>
[Serializable]
public struct BatteryOffer {
    [Min(0f), Tooltip("Max energy added for the current level when the battery is picked up.")]
    public float Energy;
    [Min(0), Tooltip("Price in gears.")]
    public int Price;
    [Tooltip("Battery dropped in the hatch (Battery+N prefab drawn by the user).")]
    public BatteryPickup Prefab;

    public BatteryOffer(float energy, int price, BatteryPickup prefab = null) {
        Energy = energy;
        Price = price;
        Prefab = prefab;
    }
}

/// <summary>Outcome of a purchase attempt.</summary>
public enum BatteryPurchaseResult {
    Purchased,
    NotEnoughGears,
    InvalidOffer,
    NoRunStats,
    NoPlayer,
    HatchOccupied,
}

/// <summary>
/// Battery vending machine (user's drawing BatteriesVendorMachine.png on the machine body mesh).
/// The player hits one of the four drawn buttons (<see cref="BatteryMachineButton"/>): the offer's gears are
/// spent and its Battery+N prefab drops into the hatch at the bottom left. Picking the battery up gives max
/// energy for the current level only (<see cref="BatteryPickup"/>, <see cref="PlayerRunStats.LevelMaxEnergyBonus"/>).
/// Put this component on the body (mesh filter + renderer with the drawing): <see cref="TryBuildLayout"/> places
/// the buttons and the hatch on the drawing from positions measured on the texture.
/// </summary>
public class BatteryMachine : MonoBehaviour {
    /// <summary>Default offers: 10/20/30/40 energy for 5/10/15/20 gears (prefabs are set by the baker).</summary>
    public static readonly BatteryOffer[] DefaultOffers = {
        new BatteryOffer(10f, 5),
        new BatteryOffer(20f, 10),
        new BatteryOffer(30f, 15),
        new BatteryOffer(40f, 20),
    };

    // Measured on Resources/Furnitures/BatteriesVendorMachine.png (1920 x 1334, room canvas): fractions of the
    // texture from its bottom-left corner. Buttons in offer order: 1 (+10), 2 (+20), 3 (+30), 4 (+40).
    public static readonly Vector2[] ButtonCenters = {
        new Vector2(0.6201f, 0.5139f),
        new Vector2(0.6370f, 0.5139f),
        new Vector2(0.6203f, 0.4831f),
        new Vector2(0.6370f, 0.4831f),
    };
    public static readonly Vector2 ButtonSize = new Vector2(0.0115f, 0.0270f);
    public static readonly Vector2 HatchCenter = new Vector2(0.5932f, 0.4494f);
    public static readonly Vector2 HatchSize = new Vector2(0.0302f, 0.0232f);

    public const string ButtonPrefix = "BuyButton_";
    public const string HatchName = "Hatch";
    public const string FeedbackName = "Feedback";
    public const string GrabZoneName = "GrabZone";
    private const int GrabbableLayer = 13; // CubeUpgrade: in the player's grab mask (like the lever grab zones).
    private const float FeedbackFrontOffset = -0.01f;
    private const float ButtonHitScale = 1.25f;

    [SerializeField, Tooltip("Batteries for sale, one per button (index 0 = button 1).")]
    private BatteryOffer[] offers = (BatteryOffer[])DefaultOffers.Clone();
    [SerializeField, Tooltip("Where bought batteries appear (bottom-left hatch of the drawing).")]
    private Transform hatch;
    [SerializeField, Tooltip("Also fills the bought energy when the battery is picked up, like plugging in a charged battery.")]
    private bool fillBoughtEnergy = true;
    [SerializeField, Tooltip("Refuses a new purchase while the last battery still waits in the hatch.")]
    private bool oneBatteryAtATime = true;
    [SerializeField, Min(0f), Tooltip("Battery distance in front of the hatch (toward the camera). The machine stands "
        + "at room depth 0.2 and actors at 0.35, so 0.15 puts the battery at actor depth.")]
    private float batteryFrontOffset = 0.15f;
    [SerializeField, Range(0.1f, 1f), Tooltip("Largest battery size as a fraction of the hatch height.")]
    private float batteryFitInHatch = 0.8f;
    [SerializeField, Min(0f), Tooltip("Seconds the battery takes to drop from the top of the hatch to its bottom.")]
    private float dropDuration = 0.25f;
    [SerializeField, Tooltip("Transparent material of the button feedback quads (shown only while flashing).")]
    private Material feedbackMaterial;

    private PlayerRunStats runStatsOverride;
    private BatteryPickup lastBattery;

    /// <summary>Raised after every attempt with the offer index and the outcome.</summary>
    public event Action<int, BatteryPurchaseResult> PurchaseAttempted;

    public int OfferCount => offers != null ? offers.Length : 0;
    public Transform Hatch => hatch;
    public BatteryPickup LastBattery => lastBattery;

    /// <summary>The offer at <paramref name="index"/>, or a zero offer when out of range.</summary>
    public BatteryOffer GetOffer(int index) {
        return offers != null && index >= 0 && index < offers.Length ? offers[index] : default;
    }

    /// <summary>Replaces the offers. Used by tests and the prefab baker.</summary>
    public void SetOffers(BatteryOffer[] newOffers) {
        offers = newOffers != null ? (BatteryOffer[])newOffers.Clone() : Array.Empty<BatteryOffer>();
    }

    /// <summary>Uses these run stats instead of the run's. Used by tests.</summary>
    public void SetRunStatsOverride(PlayerRunStats runStats) {
        runStatsOverride = runStats;
    }

    /// <summary>Sets where batteries appear and the feedback material. Used by tests and the prefab baker.</summary>
    public void Configure(Transform hatchPoint, Material buttonFeedbackMaterial) {
        hatch = hatchPoint;
        feedbackMaterial = buttonFeedbackMaterial;
    }

    /// <summary>Buys the offer at <paramref name="index"/>: spends its gears and drops its battery in the hatch.</summary>
    public BatteryPurchaseResult TryPurchase(int index) {
        BatteryPurchaseResult result = Purchase(index);
        Debug.Log($"[{nameof(BatteryMachine)}] Button {index + 1}: {result}.", this);
        PurchaseAttempted?.Invoke(index, result);
        return result;
    }

    private BatteryPurchaseResult Purchase(int index) {
        if (offers == null || index < 0 || index >= offers.Length)
            return BatteryPurchaseResult.InvalidOffer;

        BatteryOffer offer = offers[index];
        if (offer.Energy <= 0f || offer.Price < 0 || offer.Prefab == null)
            return BatteryPurchaseResult.InvalidOffer;
        if (oneBatteryAtATime && lastBattery != null && lastBattery.IsParked)
            return BatteryPurchaseResult.HatchOccupied;

        PlayerRunStats runStats = ResolveRunStats();
        if (runStats == null)
            return BatteryPurchaseResult.NoRunStats;
        if (!runStats.TrySpendGears(offer.Price))
            return BatteryPurchaseResult.NotEnoughGears;

        lastBattery = DropBattery(offer);
        return BatteryPurchaseResult.Purchased;
    }

    private BatteryPickup DropBattery(BatteryOffer offer) {
        Transform spawnPoint = hatch != null ? hatch : transform;
        Vector3 rest = spawnPoint.position;
        rest.z = SceneDepth.InFrontOf(rest.z, batteryFrontOffset);

        BatteryPickup battery = Instantiate(offer.Prefab, rest, Quaternion.identity);
        battery.name = offer.Prefab.name;
        FitInHatch(battery);
        battery.ConfigureLevelEnergyBonus(offer.Energy, fillBoughtEnergy, runStatsOverride);
        battery.Park();

        if (Application.isPlaying && isActiveAndEnabled && dropDuration > 0f && hatch != null)
            StartCoroutine(Drop(battery, rest));
        return battery;
    }

    /// <summary>Shrinks the battery when it is taller than the hatch (never enlarges it).</summary>
    private void FitInHatch(BatteryPickup battery) {
        if (hatch == null)
            return;

        float hatchHeight = HatchWorldHeight();
        Bounds bounds = WorldBounds(battery.gameObject);
        if (hatchHeight <= 0f || bounds.size.y <= 0f)
            return;

        float maxHeight = hatchHeight * batteryFitInHatch;
        if (bounds.size.y > maxHeight)
            battery.transform.localScale *= maxHeight / bounds.size.y;
    }

    private float HatchWorldHeight() {
        BoxCollider2D area = hatch != null ? hatch.GetComponent<BoxCollider2D>() : null;
        return area != null ? area.size.y * Mathf.Abs(hatch.lossyScale.y) : 0f;
    }

    private static Bounds WorldBounds(GameObject target) {
        var bounds = new Bounds(target.transform.position, Vector3.zero);
        bool any = false;
        foreach (SpriteRenderer sprite in target.GetComponentsInChildren<SpriteRenderer>()) {
            if (sprite.sprite == null)
                continue;
            if (!any)
                bounds = sprite.bounds;
            else
                bounds.Encapsulate(sprite.bounds);
            any = true;
        }

        return bounds;
    }

    /// <summary>Short slide from the top of the hatch to its bottom, so the battery reads as dropped in.</summary>
    private IEnumerator Drop(BatteryPickup battery, Vector3 rest) {
        float halfHatch = HatchWorldHeight() * 0.5f;
        float batteryHalf = WorldBounds(battery.gameObject).extents.y;
        Vector3 top = rest + Vector3.up * Mathf.Max(0f, halfHatch - batteryHalf);
        Vector3 bottom = rest - Vector3.up * Mathf.Max(0f, halfHatch - batteryHalf);
        for (float t = 0f; t < dropDuration; t += Time.deltaTime) {
            if (battery == null || !battery.IsParked)
                yield break;
            float k = t / dropDuration;
            battery.transform.position = Vector3.Lerp(top, bottom, k * k);
            yield return null;
        }

        if (battery != null && battery.IsParked)
            battery.transform.position = bottom;
    }

    /// <summary>
    /// Raises <paramref name="player"/>'s max energy by <paramref name="amount"/> for the current level only:
    /// the amount is recorded in <see cref="PlayerRunStats.LevelMaxEnergyBonus"/> (when run stats exist), which
    /// the next level clears. Returns false when nothing was given.
    /// </summary>
    public static bool GrantLevelMaxEnergy(PlayerRunStats runStats, RobotStats player, float amount, bool fillEnergy) {
        if (player == null || amount <= 0f)
            return false;

        if (runStats != null)
            runStats.AddLevelMaxEnergyBonus(amount);
        player.MaxEnergy += amount;
        // UpdateEnergy also raises OnEnergyChanged so the HUD bar picks up the new max.
        player.UpdateEnergy(fillEnergy ? amount : 0f);
        return true;
    }

    /// <summary>The run's stats (or the test override).</summary>
    public static PlayerRunStats ResolveRunStats(PlayerRunStats runStatsOverride) {
        if (runStatsOverride != null)
            return runStatsOverride;

        RunProgressManager run = RunProgressManager.Instance;
        return run != null ? run.RunStats : null;
    }

    private PlayerRunStats ResolveRunStats() {
        return ResolveRunStats(runStatsOverride);
    }

    // ---------- Layout on the drawing ----------

    /// <summary>Places the buttons and the hatch on the drawing (Context menu or the prefab baker).</summary>
    [ContextMenu("Build Buttons And Hatch")]
    public void BuildLayout() {
        TryBuildLayout(logFailures: true);
    }

    /// <summary>
    /// Creates or moves the four button zones and the hatch onto the drawing, measured as texture fractions and
    /// mapped through the body mesh UVs (<see cref="MachineArtCanvas"/>), and glues them to the warped mesh.
    /// Children keep a world-aligned rotation (the body mesh is rotated; 2D colliders stay in the XY plane).
    /// Returns false when the body mesh, its material or the drawing area on its UVs is missing.
    /// </summary>
    public bool TryBuildLayout(bool logFailures) {
        MachineArtCanvas canvas = MachineArtCanvas.FromBody(gameObject);
        if (canvas == null || !canvas.TryGetPoint(HatchCenter, out _)) {
            if (logFailures)
                Debug.LogWarning($"[{nameof(BatteryMachine)}] Needs the body mesh with the drawing's UVs and material on this object.", this);
            return false;
        }

        for (int i = 0; i < ButtonCenters.Length; i++)
            BuildButton(canvas, i);

        hatch = FindOrCreateChild(transform, HatchName);
        hatch.SetPositionAndRotation(canvas.Point(HatchCenter.x, HatchCenter.y, 0f), Quaternion.identity);
        hatch.localScale = Vector3.one;
        BoxCollider2D hatchArea = GetOrAdd<BoxCollider2D>(hatch.gameObject);
        hatchArea.isTrigger = true;
        hatchArea.enabled = false; // Size reference only: the battery is grabbed through its own collider.
        hatchArea.size = WorldSizeToLocal(hatch, canvas.Size(HatchCenter.x, HatchCenter.y, HatchSize.x, HatchSize.y));
        canvas.Glue(hatch, HatchCenter);
        MarkDirty(hatchArea);
        MarkDirty(this);
        return true;
    }

    private void BuildButton(MachineArtCanvas canvas, int index) {
        Vector2 center = ButtonCenters[index];
        Vector2 worldSize = canvas.Size(center.x, center.y, ButtonSize.x, ButtonSize.y);

        Transform button = FindOrCreateChild(transform, ButtonPrefix + (index + 1));
        button.gameObject.layer = 0; // Hit by the hand's ToggleBox like the machine levers.
        button.SetPositionAndRotation(canvas.Point(center.x, center.y, 0f), Quaternion.identity);
        button.localScale = Vector3.one;
        BoxCollider2D hit = GetOrAdd<BoxCollider2D>(button.gameObject);
        hit.isTrigger = true;
        hit.size = WorldSizeToLocal(button, worldSize * ButtonHitScale);
        GetOrAdd<ToggleButton>(button.gameObject);

        Transform grabZone = FindOrCreateChild(button, GrabZoneName);
        grabZone.gameObject.layer = GrabbableLayer;
        grabZone.localPosition = Vector3.zero;
        grabZone.localRotation = Quaternion.identity;
        grabZone.localScale = Vector3.one;
        BoxCollider2D grab = GetOrAdd<BoxCollider2D>(grabZone.gameObject);
        grab.isTrigger = true;
        grab.size = hit.size;

        Transform feedback = FindOrCreateChild(button, FeedbackName);
        feedback.localPosition = new Vector3(0f, 0f, FeedbackFrontOffset);
        feedback.localRotation = Quaternion.identity;
        feedback.localScale = new Vector3(worldSize.x, worldSize.y, 1f);
        GetOrAdd<MeshFilter>(feedback.gameObject);
        MeshRenderer feedbackRenderer = GetOrAdd<MeshRenderer>(feedback.gameObject);
        GetOrAdd<PlaceholderMeshShape>(feedback.gameObject);
        feedbackRenderer.sharedMaterial = feedbackMaterial;
        feedbackRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        feedbackRenderer.receiveShadows = false;
        feedbackRenderer.enabled = false;

        BatteryMachineButton buy = GetOrAdd<BatteryMachineButton>(button.gameObject);
        buy.Configure(this, index, feedbackRenderer);
        canvas.Glue(button, center);
        MarkDirty(hit);
        MarkDirty(grab);
        MarkDirty(feedbackRenderer);
        MarkDirty(buy);
    }

    private static Vector2 WorldSizeToLocal(Transform target, Vector2 worldSize) {
        Vector3 lossy = target.lossyScale;
        return new Vector2(
            worldSize.x / Mathf.Max(0.0001f, Mathf.Abs(lossy.x)),
            worldSize.y / Mathf.Max(0.0001f, Mathf.Abs(lossy.y)));
    }

    private static Transform FindOrCreateChild(Transform parent, string childName) {
        Transform child = parent.Find(childName);
        if (child != null)
            return child;

        var go = new GameObject(childName);
        go.transform.SetParent(parent, false);
        return go.transform;
    }

    private static T GetOrAdd<T>(GameObject go) where T : Component {
        T component = go.GetComponent<T>();
        return component != null ? component : go.AddComponent<T>();
    }

    private static void MarkDirty(UnityEngine.Object target) {
#if UNITY_EDITOR
        if (!Application.isPlaying && target != null)
            UnityEditor.EditorUtility.SetDirty(target);
#endif
    }
}
