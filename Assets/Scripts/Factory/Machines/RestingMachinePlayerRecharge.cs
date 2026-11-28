using UnityEngine;

/// <summary>Where the player stands relative to a rest machine.</summary>
public enum RestRechargeZone {
    None,
    Proximity,
    Slot
}

/// <summary>
/// Recharges the player's current energy around a rest machine, on top of the natural
/// recharge of <see cref="EnergyBot"/>:
/// - player inside the slot area: strong recharge (slotRechargePerSecond);
/// - player simply passing near the machine (within proximityRadius): smaller bonus
///   (proximityRechargePerSecond), applied even while walking, when the natural recharge
///   is paused by energy spending.
/// Only current energy is touched, never the max energy. Nothing happens while the machine
/// is OFF (when requireMachineOn is set).
/// </summary>
public sealed class RestingMachinePlayerRecharge : MonoBehaviour {
    [SerializeField] private BaseMachine machine;
    [Tooltip("Trigger of the rest slot. The player inside its bounds gets the slot recharge.")]
    [SerializeField] private Collider2D slotZone;
    [Tooltip("Centre of the proximity circle. Defaults to this transform.")]
    [SerializeField] private Transform proximityCenter;
    [Tooltip("Distance (world units) under which the player gets the proximity bonus.")]
    [SerializeField, Min(0f)] private float proximityRadius = 3f;
    [Tooltip("Extra energy per second while the player passes near the machine.")]
    [SerializeField, Min(0f)] private float proximityRechargePerSecond = 3f;
    [Tooltip("Extra energy per second while the player stands in the machine slot.")]
    [SerializeField, Min(0f)] private float slotRechargePerSecond = 12f;
    [Tooltip("No recharge while the machine is switched OFF.")]
    [SerializeField] private bool requireMachineOn = true;
    [Tooltip("Optional explicit player energy. Found automatically from the PlayerBrain otherwise.")]
    [SerializeField] private EnergyBot playerEnergy;
    [Tooltip("Seconds between two searches of the player when it is not found yet.")]
    [SerializeField, Min(0.1f)] private float playerSearchInterval = 1f;

    private float nextPlayerSearchTime;
    private Rigidbody2D playerBody;
    private bool playerBodySearched;

    public BaseMachine Machine => machine;
    public Collider2D SlotZone => slotZone;
    public float ProximityRadius => proximityRadius;
    public float ProximityRechargePerSecond => proximityRechargePerSecond;
    public float SlotRechargePerSecond => slotRechargePerSecond;

    /// <summary>Assigns the references and rates. Used by tests and builders.</summary>
    public void Configure(BaseMachine targetMachine, Collider2D slot, EnergyBot energy, float radius,
        float proximityRate, float slotRate) {
        machine = targetMachine;
        slotZone = slot;
        playerEnergy = energy;
        proximityRadius = Mathf.Max(0f, radius);
        proximityRechargePerSecond = Mathf.Max(0f, proximityRate);
        slotRechargePerSecond = Mathf.Max(0f, slotRate);
    }

    private void Update() {
        Tick(Time.deltaTime);
    }

    /// <summary>Applies the recharge matching the player's current position for deltaTime seconds.</summary>
    /// <param name="deltaTime">Elapsed time in seconds.</param>
    /// <returns>Energy added this tick.</returns>
    public float Tick(float deltaTime) {
        if (deltaTime <= 0f)
            return 0f;

        EnergyBot energy = ResolvePlayerEnergy();
        if (energy == null)
            return 0f;

        float rate = GetRechargeRate(ResolveZone(ResolvePlayerPosition(energy)));
        if (rate <= 0f)
            return 0f;

        float before = energy.CurrentEnergy;
        energy.AddEnergy(rate * deltaTime);
        return energy.CurrentEnergy - before;
    }

    /// <summary>Energy per second granted in a zone (0 when the machine is OFF and must be ON).</summary>
    public float GetRechargeRate(RestRechargeZone zone) {
        if (requireMachineOn && machine != null && !machine.IsOn)
            return 0f;

        switch (zone) {
            case RestRechargeZone.Slot:
                return Mathf.Max(slotRechargePerSecond, proximityRechargePerSecond);
            case RestRechargeZone.Proximity:
                return proximityRechargePerSecond;
            default:
                return 0f;
        }
    }

    /// <summary>Slot when inside the slot bounds, Proximity within the radius, None otherwise.</summary>
    /// <param name="worldPosition">Player position; only X/Y are used.</param>
    public RestRechargeZone ResolveZone(Vector3 worldPosition) {
        Vector2 point = worldPosition;

        if (slotZone != null && slotZone.enabled && IsInsideXY(slotZone.bounds, point))
            return RestRechargeZone.Slot;

        Transform center = proximityCenter != null ? proximityCenter : transform;
        Vector2 centerPoint = center.position;
        if ((point - centerPoint).sqrMagnitude <= proximityRadius * proximityRadius)
            return RestRechargeZone.Proximity;

        return RestRechargeZone.None;
    }

    private static bool IsInsideXY(Bounds bounds, Vector2 point) {
        return point.x >= bounds.min.x && point.x <= bounds.max.x
            && point.y >= bounds.min.y && point.y <= bounds.max.y;
    }

    private Vector3 ResolvePlayerPosition(EnergyBot energy) {
        // The ragdoll body moves away from the root: prefer the movement body when there is one.
        if (playerBody == null && !playerBodySearched) {
            playerBodySearched = true;
            PlayerMovementController movement = energy.GetComponent<PlayerMovementController>();
            if (movement != null)
                playerBody = movement.BodyReference;
        }

        return playerBody != null ? playerBody.transform.position : energy.transform.position;
    }

    private EnergyBot ResolvePlayerEnergy() {
        if (playerEnergy != null)
            return playerEnergy;

        if (!Application.isPlaying || Time.time < nextPlayerSearchTime)
            return null;

        nextPlayerSearchTime = Time.time + playerSearchInterval;
        playerBody = null;
        playerBodySearched = false;
        PlayerBrain player = FindFirstObjectByType<PlayerBrain>();
        if (player != null)
            playerEnergy = player.GetComponent<EnergyBot>();
        return playerEnergy;
    }

    private void OnDrawGizmosSelected() {
        Transform center = proximityCenter != null ? proximityCenter : transform;
        Gizmos.color = new Color(0.3f, 0.8f, 1f, 0.6f);
        Gizmos.DrawWireSphere(center.position, proximityRadius);
    }
}
