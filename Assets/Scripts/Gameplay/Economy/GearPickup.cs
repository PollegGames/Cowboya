using UnityEngine;

/// <summary>
/// Gear dropped by a killed robot. It falls, then flies to the player once they are within
/// <see cref="MagnetRadius"/> and is added to <see cref="PlayerRunStats.Gears"/> on contact.
/// A gear inside the leg zone (a narrow band under the body, down to the feet) is collected at once,
/// so the player does not have to crouch to pick up a gear lying at their feet.
/// No button press: collection is automatic.
/// </summary>
public class GearPickup : MonoBehaviour {
    [SerializeField, Min(1), Tooltip("Gears added to the run counter by this pickup.")]
    private int value = 1;
    [SerializeField, Min(0f), Tooltip("Distance at which the gear starts flying to the player.")]
    private float magnetRadius = 2.5f;
    [SerializeField, Min(0f), Tooltip("Distance at which the gear is collected.")]
    private float collectRadius = 0.35f;
    [SerializeField, Min(0f), Tooltip("Flight speed toward the player (units per second).")]
    private float magnetSpeed = 9f;
    [SerializeField, Min(0f), Tooltip("Seconds after spawning before the magnet works, so the drop is visible.")]
    private float magnetDelay = 0.4f;
    [SerializeField, Min(0f), Tooltip("Half width of the leg zone around the body (horizontal reach of the legs).")]
    private float legZoneHalfWidth = 0.75f;
    [SerializeField, Min(0f), Tooltip("Depth of the leg zone under the body: covers the legs down to the floor "
        + "(the player's feet are about 3.4 units under the body).")]
    private float legZoneDepth = 3.8f;
    [SerializeField, Min(0.05f), Tooltip("Seconds between two searches for the player while none is known.")]
    private float playerSearchInterval = 0.5f;

    private Transform target;
    private PlayerRunStats runStatsOverride;
    private Rigidbody2D body;
    private float age;
    private float nextSearchTime;
    private bool attracted;
    private bool collected;

    public int Value => value;
    public float MagnetRadius => magnetRadius;
    public float CollectRadius => collectRadius;
    public float LegZoneHalfWidth => legZoneHalfWidth;
    public float LegZoneDepth => legZoneDepth;
    public bool IsAttracted => attracted;
    public bool IsCollected => collected;

    /// <summary>Sets the tunables. Used by tests and the prefab baker.</summary>
    public void Configure(int gearValue, float magnet, float collect, float speed, float delay) {
        value = Mathf.Max(1, gearValue);
        magnetRadius = Mathf.Max(0f, magnet);
        collectRadius = Mathf.Max(0f, collect);
        magnetSpeed = Mathf.Max(0f, speed);
        magnetDelay = Mathf.Max(0f, delay);
    }

    /// <summary>Sets the leg zone: half width around the body and depth under it.</summary>
    public void ConfigureLegZone(float halfWidth, float depth) {
        legZoneHalfWidth = Mathf.Max(0f, halfWidth);
        legZoneDepth = Mathf.Max(0f, depth);
    }

    /// <summary>
    /// True when <paramref name="gearPosition"/> is in the leg zone of a body at <paramref name="bodyPosition"/>:
    /// at most <paramref name="halfWidth"/> to the side and between the body and <paramref name="depth"/> under it.
    /// </summary>
    public static bool IsInLegZone(Vector2 gearPosition, Vector2 bodyPosition, float halfWidth, float depth) {
        Vector2 offset = gearPosition - bodyPosition;
        return Mathf.Abs(offset.x) <= halfWidth && offset.y <= 0f && offset.y >= -depth;
    }

    /// <summary>Uses this transform as the player instead of searching the scene. Used by tests.</summary>
    public void SetTarget(Transform player) {
        target = player;
    }

    /// <summary>Credits these run stats instead of the run's. Used by tests.</summary>
    public void SetRunStatsOverride(PlayerRunStats stats) {
        runStatsOverride = stats;
    }

    private void Awake() {
        body = GetComponent<Rigidbody2D>();
    }

    private void Update() {
        Tick(Time.deltaTime);
    }

    /// <summary>
    /// Advances the gear by <paramref name="deltaTime"/>: magnet, flight and collection.
    /// </summary>
    /// <returns>True when the gear was collected during this step.</returns>
    public bool Tick(float deltaTime) {
        if (collected)
            return false;

        age += deltaTime;
        Transform player = ResolveTarget();
        if (player == null || age < magnetDelay)
            return false;

        Vector2 position = transform.position;
        Vector2 playerPosition = player.position;
        if (IsInLegZone(position, playerPosition, legZoneHalfWidth, legZoneDepth)) {
            Collect();
            return true;
        }

        float distance = Vector2.Distance(position, playerPosition);

        if (!attracted && distance <= magnetRadius)
            StartAttraction();

        if (!attracted)
            return false;

        Vector2 next = Vector2.MoveTowards(position, playerPosition, magnetSpeed * deltaTime);
        transform.position = new Vector3(next.x, next.y, transform.position.z);

        if (Vector2.Distance(next, playerPosition) > collectRadius)
            return false;

        Collect();
        return true;
    }

    /// <summary>Adds the gear to the run counter and removes it from the scene.</summary>
    public void Collect() {
        if (collected)
            return;

        collected = true;
        PlayerRunStats stats = ResolveRunStats();
        if (stats != null)
            stats.AddGears(value);
        else
            Debug.LogWarning($"[{nameof(GearPickup)}] Collected outside a run: gear not counted.");

        if (Application.isPlaying)
            Destroy(gameObject);
        else
            gameObject.SetActive(false);
    }

    private void StartAttraction() {
        attracted = true;
        if (body == null)
            body = GetComponent<Rigidbody2D>();

        if (body != null) {
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0f;
            body.bodyType = RigidbodyType2D.Kinematic;
            body.simulated = false;
        }
    }

    private Transform ResolveTarget() {
        if (target != null)
            return target;

        if (Time.time < nextSearchTime)
            return null;

        nextSearchTime = Time.time + playerSearchInterval;
        PlayerMovementController movement = FindFirstObjectByType<PlayerMovementController>();
        if (movement == null)
            return null;

        target = movement.BodyReference != null ? movement.BodyReference.transform : movement.transform;
        return target;
    }

    private PlayerRunStats ResolveRunStats() {
        if (runStatsOverride != null)
            return runStatsOverride;

        RunProgressManager run = RunProgressManager.Instance;
        return run != null ? run.RunStats : null;
    }
}
