using System.Collections.Generic;
using CowBoya.Robots;
using UnityEngine;

/// <summary>
/// Walks the Evil Boss exactly like the player walks the cowboy (the master walk animation through
/// <see cref="RobotLocomotionController"/>), from <see cref="EvilBossInput"/> instead of the gamepad.
/// It is deliberately not a <see cref="PlayerMovementController"/>: many systems find "the player" through
/// that component (cameras, followers, pickups), and they must keep ignoring the Evil Boss.
/// </summary>
[RequireComponent(typeof(RobotLocomotionController), typeof(Inventory))]
public class EvilBossMovementController : MonoBehaviour {
    private const float DirectionDeadzone = 0.1f;

    [Header("Components")]
    [SerializeField] private RobotLocomotionController locomotion;
    [SerializeField] private RobotStateController stateController;
    [SerializeField] private EvilBossInput input;
    [SerializeField] private Inventory inventory;
    [SerializeField] private SimplePuppetBinder puppetBinder;

    [Header("Body")]
    [SerializeField, Tooltip("Main body rigidbody: its position is the Evil Boss position.")]
    private Rigidbody2D bodyReference;

    [Header("Faint Handling")]
    [SerializeField] private List<Rigidbody2D> faintRigidbodies2D = new List<Rigidbody2D>();

    [Header("Fall (once every factory robot is saved)")]
    [SerializeField, Range(30f, 100f), Tooltip("The body turns this much around its foot (90 = flat).")]
    private float toppleTargetAngle = 88f;
    [SerializeField, Min(0.05f), Tooltip("Seconds the fall lasts.")]
    private float toppleDuration = 0.9f;

    private bool isToppling;
    private bool hasFallen;
    private float toppleStartTime;
    private float toppleDirection = 1f;
    private Vector2 topplePivot;
    private readonly List<Rigidbody2D> toppleBodies = new List<Rigidbody2D>();
    private readonly List<Vector2> toppleStartPositions = new List<Vector2>();
    private readonly List<float> toppleStartRotations = new List<float>();

    /// <summary>True while the downed Evil Boss is being tipped over.</summary>
    public bool IsToppling => isToppling;

    private readonly Dictionary<Rigidbody2D, bool> defaultFreezeRotation = new Dictionary<Rigidbody2D, bool>();
    private bool flipped;
    private bool isFaint;
    private float horizontalInput;

    /// <summary>Main body rigidbody (position of the Evil Boss).</summary>
    public Rigidbody2D BodyReference => bodyReference;

    /// <summary>True when the Evil Boss faces left.</summary>
    public bool IsFacingLeft => flipped;

    /// <summary>World position of the body (falls back to the root).</summary>
    public Vector2 BodyPosition => bodyReference != null ? bodyReference.position : (Vector2)transform.position;

    private void Awake() {
        if (locomotion == null) {
            locomotion = GetComponent<RobotLocomotionController>();
        }

        if (stateController == null) {
            stateController = GetComponent<RobotStateController>();
        }

        if (input == null) {
            input = GetComponent<EvilBossInput>();
        }

        if (inventory == null) {
            inventory = GetComponent<Inventory>();
        }

        if (puppetBinder == null) {
            puppetBinder = GetComponent<SimplePuppetBinder>();
        }

        if (stateController != null) {
            stateController.OnStateChanged += HandleStateChange;
        }

        foreach (Rigidbody2D body in faintRigidbodies2D) {
            if (body != null && !defaultFreezeRotation.ContainsKey(body)) {
                defaultFreezeRotation.Add(body, body.freezeRotation);
            }
        }

        ApplyFacing();
    }

    private void OnDestroy() {
        if (stateController != null) {
            stateController.OnStateChanged -= HandleStateChange;
        }
    }

    private void Update() {
        if (stateController != null && stateController.CurrentState != RobotState.Alive) {
            return;
        }

        horizontalInput = input != null ? input.Movement.x : 0f;
        if (Mathf.Abs(horizontalInput) > DirectionDeadzone) {
            SetFlipped(horizontalInput < 0f);
        }

        locomotion.HandleMovement(Mathf.Abs(horizontalInput) > DirectionDeadzone ? horizontalInput : 0f, flipped);

        if (input != null && input.JumpDown && Mathf.Abs(horizontalInput) > DirectionDeadzone) {
            locomotion.Jump();
        }
    }

    /// <summary>
    /// Turns toward a horizontal direction without walking (used to face the player before a strike).
    /// </summary>
    public void FaceTowards(float directionX) {
        if (Mathf.Abs(directionX) > 0.01f) {
            SetFlipped(directionX < 0f);
        }
    }

    private void SetFlipped(bool left) {
        if (left == flipped) {
            return;
        }

        flipped = left;
        ApplyFacing();
    }

    private void ApplyFacing() {
        if (locomotion != null) {
            locomotion.SetFacingDirection(!flipped);
        }
    }

    private void HandleStateChange(RobotState newState) {
        switch (newState) {
            case RobotState.Alive:
                RecoverFromFaint();
                break;
            case RobotState.Faint:
                Faint();
                break;
            case RobotState.Dead:
                inventory?.DropAll();
                break;
        }
    }

    private void Faint() {
        if (isFaint) {
            return;
        }

        isFaint = true;

        // Like the Boss, it powers down standing unless every factory robot is saved (BossRagdollRule).
        if (BossRagdollRule.KeepsPose(this)) {
            return;
        }

        ReleaseFaintRagdoll();
    }

    /// <summary>
    /// Lets a fainted Evil Boss go limp (puppet off, free rotations). Called on faint when
    /// <see cref="BossRagdollRule"/> allows it, or later once every factory robot is saved.
    /// </summary>
    public void ReleaseFaintRagdoll() {
        if (!isFaint) {
            return;
        }

        if (puppetBinder != null) {
            puppetBinder.enabled = false;
        }

        foreach (Rigidbody2D body in faintRigidbodies2D) {
            if (body != null) {
                body.freezeRotation = false;
            }
        }

        if (!hasFallen) {
            hasFallen = true;
            StartTopple();
        }
    }

    /// <summary>
    /// The limp rig is too stiff to fall by itself (joint limits, spine springs keep it standing), so the fall
    /// is played as an animation: the whole body turns around its lowest point like a falling tree, the bodies
    /// held kinematic so the joints do not fight it. Once flat they are handed back to physics (ragdoll).
    /// It falls toward the side with the most room, so it never goes through a wall.
    /// </summary>
    private void StartTopple() {
        Rigidbody2D[] bodies = GetComponentsInChildren<Rigidbody2D>();
        toppleBodies.Clear();
        foreach (Rigidbody2D body in bodies) {
            if (body != null && body.simulated && body.bodyType == RigidbodyType2D.Dynamic) {
                toppleBodies.Add(body);
            }
        }

        if (toppleBodies.Count < 2) {
            return;
        }

        Rigidbody2D foot = toppleBodies[0];
        float top = float.NegativeInfinity;
        foreach (Rigidbody2D body in toppleBodies) {
            if (body.position.y < foot.position.y) {
                foot = body;
            }

            top = Mathf.Max(top, body.position.y);
        }

        topplePivot = foot.position;
        toppleDirection = ChooseFallSide(top - topplePivot.y);

        // Turn around the foot on the fall side: the other foot then goes up, never into the floor.
        foreach (Rigidbody2D body in toppleBodies) {
            bool low = body.position.y - foot.position.y < 0.3f;
            if (low && (body.position.x - topplePivot.x) * toppleDirection > 0f) {
                topplePivot = body.position;
            }
        }
        toppleStartPositions.Clear();
        toppleStartRotations.Clear();
        foreach (Rigidbody2D body in toppleBodies) {
            toppleStartPositions.Add(body.position - topplePivot);
            toppleStartRotations.Add(body.rotation);
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0f;
            body.bodyType = RigidbodyType2D.Kinematic;
        }

        isToppling = true;
        toppleStartTime = Time.time;
    }

    /// <summary>+1 to fall right, -1 left: forward when there is room, else the side with the most room.</summary>
    private float ChooseFallSide(float height) {
        float forward = flipped ? -1f : 1f;
        Vector2 from = topplePivot + Vector2.up * Mathf.Min(1f, height * 0.25f);
        float roomForward = FreeDistance(from, forward, height);
        if (roomForward >= height) {
            return forward;
        }

        return FreeDistance(from, -forward, height) > roomForward ? -forward : forward;
    }

    private float FreeDistance(Vector2 from, float side, float max) {
        RaycastHit2D[] hits = Physics2D.RaycastAll(from, new Vector2(side, 0f), max);
        float nearest = max;
        foreach (RaycastHit2D hit in hits) {
            if (hit.collider == null || hit.collider.isTrigger || hit.collider.transform.IsChildOf(transform)) {
                continue;
            }

            // Only static scenery (walls, doors) blocks the fall; robots and props are knocked aside.
            if (hit.rigidbody != null && hit.rigidbody.bodyType == RigidbodyType2D.Dynamic) {
                continue;
            }

            nearest = Mathf.Min(nearest, hit.distance);
        }

        return nearest;
    }

    private void FixedUpdate() {
        if (!isToppling) {
            return;
        }

        float t = Mathf.Clamp01((Time.time - toppleStartTime) / Mathf.Max(0.05f, toppleDuration));
        // Ease-in: slow at first, then faster and faster, like a falling body.
        float angle = -toppleDirection * toppleTargetAngle * t * t;
        Quaternion turn = Quaternion.Euler(0f, 0f, angle);
        for (int i = 0; i < toppleBodies.Count; i++) {
            Rigidbody2D body = toppleBodies[i];
            if (body == null) {
                continue;
            }

            body.MovePosition(topplePivot + (Vector2)(turn * toppleStartPositions[i]));
            body.MoveRotation(toppleStartRotations[i] + angle);
        }

        if (t >= 1f) {
            EndTopple();
        }
    }

    /// <summary>Hands the fallen body back to physics: from here on it is a plain ragdoll on the floor.</summary>
    private void EndTopple() {
        isToppling = false;
        foreach (Rigidbody2D body in toppleBodies) {
            if (body != null) {
                body.bodyType = RigidbodyType2D.Dynamic;
                body.linearVelocity = Vector2.zero;
                body.angularVelocity = 0f;
            }
        }
    }

    private void RecoverFromFaint() {
        if (!isFaint) {
            return;
        }

        isFaint = false;
        hasFallen = false;
        if (isToppling) {
            EndTopple();
        }
        if (puppetBinder != null) {
            puppetBinder.enabled = true;
        }

        foreach (KeyValuePair<Rigidbody2D, bool> pair in defaultFreezeRotation) {
            if (pair.Key != null) {
                pair.Key.freezeRotation = pair.Value;
            }
        }
    }
}
