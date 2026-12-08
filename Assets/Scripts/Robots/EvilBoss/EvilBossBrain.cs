using UnityEngine;

/// <summary>
/// AI of the Evil Boss. It plays the cowboy rig like a player would, through <see cref="EvilBossInput"/>:
/// walks toward the player, lifts one forearm over its head while tracking the player (wind-up), freezes
/// it up there for a short readable moment, then brings it down in an arc over the top onto the player
/// (the arm's speed arms the forearm hitbox, exactly like the player's attack), or tries to catch the
/// player with a hand, lifts it and throws it. It attacks rarely (long cooldown) but very hard.
/// </summary>
[DefaultExecutionOrder(-50)]
[DisallowMultipleComponent]
public class EvilBossBrain : MonoBehaviour {
    /// <summary>What the Evil Boss is currently doing.</summary>
    public enum Phase {
        Idle,
        Chase,
        Windup,
        Strike,
        GrabReach,
        GrabHold,
        Recover
    }

    /// <summary>Default damage of one forearm strike (the Boss deals 5).</summary>
    public const int DefaultAttackDamage = 25;

    /// <summary>Default seconds between two attacks (the Boss waits 1 s plus a 0.5-1 s wind-up).</summary>
    public const float DefaultAttackCooldown = 4f;

    /// <summary>Default wind-up duration before a strike.</summary>
    public const float DefaultWindupDuration = 0.9f;

    [Header("References")]
    [SerializeField] private EvilBossInput input;
    [SerializeField] private EvilBossMovementController movement;
    [SerializeField] private RobotStateController stateController;
    [SerializeField] private CowboyGrabController grabController;
    [SerializeField, Tooltip("Shoulder / reach origin of the aim (same transform as the aim target's circle center).")]
    private Transform aimOrigin;
    [SerializeField] private AttackHitbox[] attackHitboxes = new AttackHitbox[0];

    [Header("Perception")]
    [SerializeField, Min(0f), Tooltip("The Evil Boss notices the player closer than this (world units).")]
    private float detectionRange = 16f;
    [SerializeField, Min(0f), Tooltip("Ignores the player when the height difference is larger (another floor).")]
    private float maxVerticalDistance = 5f;

    [Header("Movement")]
    [SerializeField, Min(0f), Tooltip("Walks toward the player until it is this close horizontally.")]
    private float engageDistance = 2.6f;
    [SerializeField, Min(0f), Tooltip("Starts an attack or a grab when the player is this close.")]
    private float attackRange = 3.4f;

    [Header("Attack (rare but very strong)")]
    [SerializeField, Min(1), Tooltip("Damage of one forearm strike. Applied to both forearm hitboxes on Awake.")]
    private int attackDamage = DefaultAttackDamage;
    [SerializeField, Min(0f), Tooltip("Seconds between the end of an attack (or grab) and the next one.")]
    private float attackCooldown = DefaultAttackCooldown;
    [SerializeField, Min(0f), Tooltip("Seconds the forearm stays raised behind before the strike (telegraph).")]
    private float windupDuration = DefaultWindupDuration;
    [SerializeField, Min(0.05f), Tooltip("Seconds the swing lasts.")]
    private float strikeDuration = 0.45f;

    [Header("Overhead Strike")]
    [SerializeField, Range(0f, 1f), Tooltip("Part of the wind-up spent lifting the arm from the front up over the head.")]
    private float raiseFraction = 0.55f;
    [SerializeField, Min(0f), Tooltip("Last seconds of the wind-up where the raised arm freezes and the aim stops following the player: the dodge window.")]
    private float strikeLockDuration = 0.2f;
    [SerializeField, Range(60f, 150f), Tooltip("Angle of the raised arm (0 = forward, 90 = straight up, more = behind the head).")]
    private float raisedArmAngle = 115f;
    [SerializeField, Range(0f, 90f), Tooltip("Degrees the swing goes on past the player, so the hand is still fast when it reaches it.")]
    private float strikeFollowThrough = 35f;
    [SerializeField, Min(0f), Tooltip("Seconds before the first attack once the player is noticed.")]
    private float firstAttackDelay = 1.5f;

    [Header("Grab")]
    [SerializeField, Range(0f, 1f), Tooltip("Chance that an attack opportunity becomes a grab instead of a strike.")]
    private float grabChance = 0.35f;
    [SerializeField, Min(0f), Tooltip("Seconds the hand reaches for the player before giving up.")]
    private float grabReachDuration = 1f;
    [SerializeField, Min(0f), Tooltip("Seconds the player is held up before being thrown.")]
    private float grabHoldDuration = 1.6f;

    private const float SavedCheckInterval = 1f;

    private Phase phase = Phase.Idle;
    private float nextSavedCheckTime;
    private float phaseStartTime;
    private float nextAttackTime;
    private CowboyArmSide attackArm = CowboyArmSide.Right;
    private bool hadTarget;
    private PlayerBrain player;
    private Rigidbody2D playerBody;
    private float nextPlayerSearchTime;
    private float strikeFacing = 1f;
    private float strikeTargetAngle;

    /// <summary>Current behaviour phase.</summary>
    public Phase CurrentPhase => phase;

    /// <summary>Damage of one strike.</summary>
    public int AttackDamage => attackDamage;

    /// <summary>Seconds between two attacks.</summary>
    public float AttackCooldown => attackCooldown;

    /// <summary>Wind-up seconds before a strike.</summary>
    public float WindupDuration => windupDuration;

    /// <summary>Shortest time between the start of two strikes.</summary>
    public float MinimumAttackInterval => attackCooldown + windupDuration + strikeDuration;

    /// <summary>Chance to grab instead of striking.</summary>
    public float GrabChance => grabChance;

    private void Awake() {
        if (input == null) {
            input = GetComponent<EvilBossInput>();
        }

        if (movement == null) {
            movement = GetComponent<EvilBossMovementController>();
        }

        if (stateController == null) {
            stateController = GetComponent<RobotStateController>();
        }

        if (grabController == null) {
            grabController = GetComponentInChildren<CowboyGrabController>(true);
        }

        if (attackHitboxes == null || attackHitboxes.Length == 0) {
            attackHitboxes = GetComponentsInChildren<AttackHitbox>(true);
        }

        ApplyAttackTuning();
    }

    private void OnEnable() {
        SetPhase(Phase.Idle);
        hadTarget = false;
        input?.ReleaseAll();
    }

    private void OnDisable() {
        input?.ReleaseAll();
    }

    /// <summary>
    /// Writes the strike damage and push into the forearm hitboxes.
    /// </summary>
    public void ApplyAttackTuning() {
        if (attackHitboxes == null) {
            return;
        }

        foreach (AttackHitbox hitbox in attackHitboxes) {
            if (hitbox != null) {
                hitbox.damage = attackDamage;
            }
        }
    }

    private void Update() {
        if (input == null) {
            return;
        }

        if (stateController != null && stateController.CurrentState == RobotState.Alive
            && Time.time >= nextSavedCheckTime) {
            // Saving every factory robot is what brings the Evil Boss down (the factory power does not).
            nextSavedCheckTime = Time.time + SavedCheckInterval;
            if (BossRagdollRule.AreAllFactoryRobotsSaved()) {
                BossRagdollRule.DownEvilBoss(stateController);
            }
        }

        if (stateController != null && stateController.CurrentState != RobotState.Alive) {
            input.ReleaseAll();
            SetPhase(Phase.Idle);
            return;
        }

        if (!TryGetTarget(out Vector2 targetPosition)) {
            input.ReleaseAll();
            hadTarget = false;
            SetPhase(Phase.Idle);
            return;
        }

        if (!hadTarget) {
            hadTarget = true;
            nextAttackTime = Mathf.Max(nextAttackTime, Time.time + firstAttackDelay);
        }

        Vector2 selfPosition = movement != null ? movement.BodyPosition : (Vector2)transform.position;
        Vector2 toTarget = targetPosition - selfPosition;
        float distance = toTarget.magnitude;
        float facing = toTarget.x >= 0f ? 1f : -1f;

        switch (phase) {
            case Phase.Windup:
                UpdateWindup(facing, targetPosition);
                break;
            case Phase.Strike:
                UpdateStrike(targetPosition);
                break;
            case Phase.GrabReach:
                UpdateGrabReach(targetPosition);
                break;
            case Phase.GrabHold:
                UpdateGrabHold(facing);
                break;
            default:
                UpdateApproach(toTarget, distance, facing);
                break;
        }
    }

    private void UpdateApproach(Vector2 toTarget, float distance, float facing) {
        ReleaseArms();
        bool farAway = Mathf.Abs(toTarget.x) > engageDistance;
        input.SetMovement(farAway ? facing : 0f);
        if (!farAway) {
            movement?.FaceTowards(facing);
        }

        SetPhaseKeepTime(farAway ? Phase.Chase : Phase.Recover);
        if (Time.time < nextAttackTime || distance > attackRange) {
            return;
        }

        attackArm = attackArm == CowboyArmSide.Right ? CowboyArmSide.Left : CowboyArmSide.Right;
        input.SetMovement(0f);
        movement?.FaceTowards(facing);
        strikeFacing = facing;
        strikeTargetAngle = FacingAngle.FromDirection(toTarget, facing);
        SetPhase(Random.value < grabChance && grabController != null ? Phase.GrabReach : Phase.Windup);
    }

    private void UpdateWindup(float facing, Vector2 targetPosition) {
        input.SetMovement(0f);
        float elapsed = Elapsed();
        bool locked = elapsed >= windupDuration - strikeLockDuration;
        if (!locked) {
            // The arm follows the player until the lock: facing and aimed swing end are refreshed.
            movement?.FaceTowards(facing);
            strikeFacing = facing;
            strikeTargetAngle = FacingAngle.FromDirection(AimToward(targetPosition), strikeFacing);
        }

        // Lift the forearm from the front up over the head: the readable telegraph of a heavy blow.
        float raiseTime = Mathf.Max(0.0001f, windupDuration * raiseFraction);
        float raise = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / raiseTime));
        float liftAngle = Mathf.Lerp(Mathf.Min(strikeTargetAngle, raisedArmAngle), raisedArmAngle, raise);
        input.SetAim(FacingAngle.ToDirection(liftAngle, strikeFacing));
        input.SetAttackHeld(attackArm, true);
        if (elapsed >= windupDuration) {
            SetPhase(Phase.Strike);
        }
    }

    private void UpdateStrike(Vector2 targetPosition) {
        input.SetMovement(0f);
        float t = strikeDuration > 0f ? Mathf.Clamp01(Elapsed() / strikeDuration) : 1f;
        input.SetAim(OverheadStrikeAim(strikeFacing, raisedArmAngle, strikeTargetAngle, strikeFollowThrough, t));
        input.SetAttackHeld(attackArm, true);
        if (Elapsed() >= strikeDuration) {
            EndAttack();
        }
    }

    /// <summary>
    /// Stick aim of the overhead strike at progress <paramref name="t"/> (0..1): the arm comes down from
    /// <paramref name="raisedAngle"/> over the top to the player's direction and a little past it, always
    /// through the top (never from below). Angles are in facing space: 0 forward, 90 up, above 90 behind.
    /// The cubic ease starts heavy and ends fast, so the hand is at its fastest when it reaches the player.
    /// </summary>
    public static Vector2 OverheadStrikeAim(float facing, float raisedAngle, float targetAngle, float followThrough, float t) {
        float target = Mathf.Clamp(targetAngle, -85f, raisedAngle - 10f);
        float end = Mathf.Max(target - followThrough, -100f);
        float eased = Mathf.Clamp01(t);
        eased = eased * eased * eased;
        return FacingAngle.ToDirection(Mathf.Lerp(raisedAngle, end, eased), facing);
    }

    private void UpdateGrabReach(Vector2 targetPosition) {
        input.SetMovement(0f);
        input.SetAim(AimToward(targetPosition));
        input.SetGrabHeld(attackArm, true);
        if (grabController != null && grabController.HasHeldObject(attackArm)) {
            SetPhase(Phase.GrabHold);
            return;
        }

        if (Elapsed() >= grabReachDuration) {
            EndAttack();
        }
    }

    private void UpdateGrabHold(float facing) {
        input.SetMovement(0f);
        // Lift the catch high above the head, then let go: the hand's swing throws it.
        float t = grabHoldDuration > 0f ? Mathf.Clamp01(Elapsed() / grabHoldDuration) : 1f;
        input.SetAim(new Vector2(facing * Mathf.Lerp(0.2f, 1f, t), Mathf.Lerp(1f, 0.3f, t)).normalized);
        input.SetGrabHeld(attackArm, true);
        if (Elapsed() >= grabHoldDuration || grabController == null || !grabController.HasHeldObject(attackArm)) {
            EndAttack();
        }
    }

    private void EndAttack() {
        ReleaseArms();
        nextAttackTime = Time.time + attackCooldown;
        SetPhase(Phase.Recover);
    }

    private void ReleaseArms() {
        input.SetAttackHeld(CowboyArmSide.Left, false);
        input.SetAttackHeld(CowboyArmSide.Right, false);
        input.SetGrabHeld(CowboyArmSide.Left, false);
        input.SetGrabHeld(CowboyArmSide.Right, false);
    }

    private Vector2 AimToward(Vector2 targetPosition) {
        Vector2 origin = aimOrigin != null ? (Vector2)aimOrigin.position : (Vector2)transform.position;
        Vector2 direction = targetPosition - origin;
        return direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector2.right;
    }

    private bool TryGetTarget(out Vector2 position) {
        position = default;
        if ((player == null || !player.isActiveAndEnabled) && Time.time >= nextPlayerSearchTime) {
            nextPlayerSearchTime = Time.time + 1f;
            player = FindFirstObjectByType<PlayerBrain>();
            playerBody = null;
            if (player != null) {
                PlayerGrabbableByEnemy.Ensure(player.gameObject);
                if (player.TryGetComponent(out PlayerMovementController playerMovement)) {
                    playerBody = playerMovement.BodyReference;
                }
            }
        }

        if (player == null || !player.isActiveAndEnabled) {
            return false;
        }

        if (player.TryGetComponent(out RobotStateController playerState) && playerState.CurrentState == RobotState.Dead) {
            return false;
        }

        position = playerBody != null ? playerBody.position : (Vector2)player.transform.position;
        Vector2 selfPosition = movement != null ? movement.BodyPosition : (Vector2)transform.position;
        Vector2 offset = position - selfPosition;
        return IsTargetInReach(offset, detectionRange, maxVerticalDistance);
    }

    /// <summary>
    /// Whether a player at <paramref name="offset"/> from the Evil Boss is noticed.
    /// </summary>
    public static bool IsTargetInReach(Vector2 offset, float detectionRange, float maxVerticalDistance) {
        return offset.magnitude <= detectionRange && Mathf.Abs(offset.y) <= maxVerticalDistance;
    }

    private float Elapsed() {
        return Time.time - phaseStartTime;
    }

    private void SetPhase(Phase next) {
        phase = next;
        phaseStartTime = Time.time;
    }

    private void SetPhaseKeepTime(Phase next) {
        phase = next;
    }
}
