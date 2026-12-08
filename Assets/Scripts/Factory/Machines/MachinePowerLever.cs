using UnityEngine;

/// <summary>
/// Two-position power lever of a machine: up = ON, down = OFF. Unlike the spring-back
/// <see cref="UpgradeMachineLever"/>, it stays where it is left.
/// The player moves it by grabbing it and moving the hand up or down, or by pushing it with a
/// hand (any collider under a <see cref="ToggleBox"/>). The handle either rotates around its
/// pivot (<see cref="LeverMotion.Rotate"/>) or slides between two local positions
/// (<see cref="LeverMotion.Slide"/>, a slider in a drawn slot), and follows the machine when
/// something else switches it (guard reactivation, power off...).
/// Put it on an object with a trigger Collider2D on a layer the player can grab.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public sealed class MachinePowerLever : MonoBehaviour, IGrabbable, IPriorityGrabTarget, IHandLock
{
    /// <summary>How the handle shows the lever position.</summary>
    public enum LeverMotion
    {
        Rotate,
        Slide
    }

    [SerializeField] private BaseMachine machine;
    [Tooltip("Moving part of the lever: rotates around its own origin, or slides between Up/Down Local Position.")]
    [SerializeField] private Transform handle;
    [SerializeField] private LeverMotion motion = LeverMotion.Rotate;
    [Tooltip("Slide: handle local position in the up (ON) position.")]
    [SerializeField] private Vector3 upLocalPosition;
    [Tooltip("Slide: handle local position in the down (OFF) position.")]
    [SerializeField] private Vector3 downLocalPosition;
    [Tooltip("Optional renderer showing the drawn ON/OFF art; gets On/Off Material with the machine state.")]
    [SerializeField] private Renderer stateArt;
    [SerializeField] private Material onMaterial;
    [SerializeField] private Material offMaterial;
    [Tooltip("Optional knob/indicator mesh tinted with the machine state (base color of its material).")]
    [SerializeField] private Renderer stateIndicator;
    [SerializeField] private Color onColor = new Color(0.2f, 0.85f, 0.3f, 1f);
    [SerializeField] private Color offColor = new Color(0.9f, 0.2f, 0.15f, 1f);
    [Tooltip("Local Z angle of the handle in the up (ON) position.")]
    [SerializeField] private float upAngle = -35f;
    [Tooltip("Local Z angle of the handle in the down (OFF) position.")]
    [SerializeField] private float downAngle = -145f;
    [Tooltip("Vertical hand travel (world units) for a full up-to-down throw.")]
    [SerializeField, Min(0.01f)] private float throwDistance = 0.8f;
    [Tooltip("Lever position (0 up .. 1 down) past which the machine switches OFF.")]
    [SerializeField, Range(0.5f, 1f)] private float offThreshold = 0.8f;
    [Tooltip("Lever position under which the machine switches back ON.")]
    [SerializeField, Range(0f, 0.5f)] private float onThreshold = 0.2f;
    [Tooltip("Hand-locked lever: lever travel per unit of aim travel. Above 1, a short aim movement throws the whole lever.")]
    [SerializeField, Min(0.1f)] private float aimTravelGain = 2.5f;
    [Tooltip("Released past half way, the lever finishes its throw and switches the machine.")]
    [SerializeField] private bool commitPastHalfOnRelease = true;
    [Tooltip("Lever travel per second when it settles into a position on its own.")]
    [SerializeField, Min(0f)] private float settleSpeed = 4f;

    private float position;
    private bool isHeld;
    private bool hasGrabReference;
    private float grabStartHandY;
    private float grabStartPosition;
    private bool handLocked;
    private bool hasAimReference;
    private float aimStartTravel;
    private Collider2D pusher;
    private float pusherLastY;
    private BaseMachine boundMachine;
    private MaterialPropertyBlock indicatorBlock;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    /// <summary>0 = fully up (ON), 1 = fully down (OFF).</summary>
    public float Position => position;

    /// <summary>True when the lever sits in its upper half (ON side).</summary>
    public bool IsUp => position < 0.5f;

    public bool IsHeld => isHeld;
    public BaseMachine Machine => machine;
    public Transform Handle => handle;

    /// <summary>Assigns the lever parts and snaps it to the machine state. Used by tests and builders.</summary>
    public void Configure(BaseMachine targetMachine, Transform handleTransform, Renderer indicator = null)
    {
        machine = targetMachine;
        handle = handleTransform;
        stateIndicator = indicator;
        BindMachine();
        SnapToMachineState();
    }

    /// <summary>Switches the handle to sliding between two local positions. Used by tests and builders.</summary>
    public void ConfigureSlide(Vector3 upPosition, Vector3 downPosition, Renderer art = null,
        Material artOn = null, Material artOff = null)
    {
        motion = LeverMotion.Slide;
        upLocalPosition = upPosition;
        downLocalPosition = downPosition;
        stateArt = art;
        onMaterial = artOn;
        offMaterial = artOff;
        ApplyVisual();
    }

    public LeverMotion Motion => motion;

    private void Awake()
    {
        Collider2D area = GetComponent<Collider2D>();
        if (area != null)
            area.isTrigger = true;
    }

    private void OnEnable()
    {
        BindMachine();
        SnapToMachineState();
    }

    private void OnDisable()
    {
        UnbindMachine();
        isHeld = false;
        pusher = null;
    }

    private void Update()
    {
        if (isHeld)
            return;

        if (pusher != null)
        {
            if (!pusher.isActiveAndEnabled)
            {
                pusher = null;
            }
            else
            {
                float y = pusher.bounds.center.y;
                float delta = pusherLastY - y;
                pusherLastY = y;
                if (!Mathf.Approximately(delta, 0f))
                {
                    SetLeverPosition(position + delta / throwDistance);
                    return;
                }
            }
        }

        float target = SettleTarget();
        if (!Mathf.Approximately(position, target))
            SetLeverPosition(Mathf.MoveTowards(position, target, settleSpeed * Time.deltaTime));
    }

    // ---- IGrabbable ----

    public bool CanBeGrabbed(Inventory inventory)
    {
        _ = inventory;
        return isActiveAndEnabled;
    }

    public void OnGrab(Transform grabParent)
    {
        _ = grabParent;
        isHeld = true;
        grabStartPosition = position;
        // The hand is reported through OnAttract: take the reference there to avoid a jump.
        hasGrabReference = false;
        handLocked = false;
        hasAimReference = false;
    }

    public void OnAttract(Vector2 attractPoint)
    {
        // A player arm drives the lever through DriveHandLock: the hand is pinned on the knob.
        if (!isHeld || handLocked)
            return;

        if (!hasGrabReference)
        {
            hasGrabReference = true;
            grabStartHandY = attractPoint.y;
            return;
        }

        SetLeverPosition(grabStartPosition + (grabStartHandY - attractPoint.y) / throwDistance);
    }

    public void OnRelease(Vector2 throwForce)
    {
        _ = throwForce;
        if (isHeld && commitPastHalfOnRelease)
            CommitPastHalf();
        isHeld = false;
        hasGrabReference = false;
        handLocked = false;
        hasAimReference = false;
    }

    // ---- IHandLock (the hand stays hooked on the knob) ----

    /// <summary>World position of the knob (slider) or of the handle pivot (rotating lever).</summary>
    public Vector2 HandLockPoint => handle != null ? (Vector2)handle.position : (Vector2)transform.position;

    /// <summary>
    /// Moves the lever by the aim movement along its travel since the grab (no jump at the grab) and
    /// returns the knob position, where the holding hand stays.
    /// </summary>
    public Vector2 DriveHandLock(Vector2 aimPoint)
    {
        if (!isHeld)
            return HandLockPoint;

        handLocked = true;
        float travel = AimTravel(aimPoint);
        if (!hasAimReference)
        {
            hasAimReference = true;
            aimStartTravel = travel;
            grabStartPosition = position;
            return HandLockPoint;
        }

        SetLeverPosition(grabStartPosition + (travel - aimStartTravel) * aimTravelGain);
        return HandLockPoint;
    }

    /// <summary>
    /// Lever travel (0 up .. 1 down) matching <paramref name="aimPoint"/>: its projection on the slider rail,
    /// or its height over the throw distance for a rotating lever.
    /// </summary>
    private float AimTravel(Vector2 aimPoint)
    {
        if (motion == LeverMotion.Slide && handle != null && handle.parent != null)
        {
            Vector2 up = handle.parent.TransformPoint(upLocalPosition);
            Vector2 down = handle.parent.TransformPoint(downLocalPosition);
            Vector2 rail = down - up;
            float lengthSq = rail.sqrMagnitude;
            if (lengthSq > 0.000001f)
                return Vector2.Dot(aimPoint - up, rail) / lengthSq;
        }

        return -aimPoint.y / throwDistance;
    }

    // ---- Touch (hand pushes the lever) ----

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (pusher != null || !IsPusher(other))
            return;

        pusher = other;
        pusherLastY = other.bounds.center.y;
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        if (other == pusher)
            pusher = null;
    }

    private static bool IsPusher(Collider2D other)
    {
        return other != null && other.GetComponentInParent<ToggleBox>() != null;
    }

    // ---- Position and machine ----

    /// <summary>
    /// Moves the lever (clamped to 0..1), updates the art and switches the machine when a
    /// threshold is crossed: down past offThreshold = OFF, up past onThreshold = ON.
    /// </summary>
    public void SetLeverPosition(float value)
    {
        position = Mathf.Clamp01(value);
        ApplyVisual();

        if (machine == null)
            return;

        if (machine.IsOn && position >= offThreshold)
            machine.SetState(false);
        else if (!machine.IsOn && position <= onThreshold)
            machine.SetState(true);
    }

    /// <summary>Puts the lever straight to the end matching the machine state.</summary>
    public void SnapToMachineState()
    {
        if (machine == null)
        {
            ApplyVisual();
            return;
        }

        position = machine.IsOn ? 0f : 1f;
        ApplyVisual();
    }

    /// <summary>
    /// Released past half way: switches the machine to that side, so the lever settles there instead of
    /// springing back.
    /// </summary>
    private void CommitPastHalf()
    {
        if (machine == null)
            return;

        bool wantOn = position < 0.5f;
        if (machine.IsOn != wantOn)
            machine.SetState(wantOn);
    }

    private float SettleTarget()
    {
        if (machine != null)
            return machine.IsOn ? 0f : 1f;
        return position >= 0.5f ? 1f : 0f;
    }

    private void HandleMachinePowerChanged(MachinePowerChangedEvent evt)
    {
        // Switched by something else: the Update settle moves the handle to the new end.
        ApplyIndicator();
    }

    private void BindMachine()
    {
        if (boundMachine == machine)
            return;

        UnbindMachine();
        if (machine == null)
            return;

        machine.OnMachinePowerChanged += HandleMachinePowerChanged;
        boundMachine = machine;
    }

    private void UnbindMachine()
    {
        if (boundMachine != null)
            boundMachine.OnMachinePowerChanged -= HandleMachinePowerChanged;
        boundMachine = null;
    }

    private void ApplyVisual()
    {
        if (handle != null)
        {
            if (motion == LeverMotion.Slide)
                handle.localPosition = Vector3.Lerp(upLocalPosition, downLocalPosition, position);
            else
                handle.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(upAngle, downAngle, position));
        }
        ApplyIndicator();
    }

    private void ApplyIndicator()
    {
        bool on = machine != null ? machine.IsOn : IsUp;

        if (stateArt != null)
        {
            Material art = on ? onMaterial : offMaterial;
            if (art != null && stateArt.sharedMaterial != art)
                stateArt.sharedMaterial = art;
        }

        if (stateIndicator == null)
            return;

        Color color = on ? onColor : offColor;
        indicatorBlock ??= new MaterialPropertyBlock();
        stateIndicator.GetPropertyBlock(indicatorBlock);
        indicatorBlock.SetColor(BaseColorId, color);
        indicatorBlock.SetColor(ColorId, color);
        stateIndicator.SetPropertyBlock(indicatorBlock);
    }
}
