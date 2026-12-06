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
    }

    private void RecoverFromFaint() {
        if (!isFaint) {
            return;
        }

        isFaint = false;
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
