using UnityEngine;

/// <summary>
/// Emergency-stop style power button of a machine (big red mushroom cap).
/// - Machine ON: the cap is up; a press pushes it in and latches it there -> machine OFF.
/// - Machine OFF: the cap stays in; a new press pops it back out -> machine ON.
/// The cap always follows the machine state, so it pops out by itself when something else
/// switches the machine back on (guard reactivation...).
/// It is pressed through <see cref="ToggleButton"/> (hand <see cref="ToggleBox"/> hit wired to
/// <see cref="Press"/>) or by grabbing it (a grab = one press), like <see cref="MachinePowerLever"/>.
/// The art is a placeholder made of simple meshes (<see cref="PlaceholderMeshShape"/>): swap
/// in the final drawn meshes on the Housing / Cap / StateLight children.
/// </summary>
public sealed class EmergencyStopButton : MonoBehaviour, IGrabbable {
    [SerializeField] private BaseMachine machine;
    [Tooltip("Mushroom cap; moves down by pressedDepth when pushed in.")]
    [SerializeField] private Transform cap;
    [Tooltip("Optional renderer of the cap, darkened while pushed in.")]
    [SerializeField] private Renderer capRenderer;
    [Tooltip("Optional light tinted with the machine state.")]
    [SerializeField] private Renderer stateIndicator;
    [SerializeField] private Color capUpColor = new Color(0.95f, 0.1f, 0.08f, 1f);
    [SerializeField] private Color capPressedColor = new Color(0.55f, 0.05f, 0.04f, 1f);
    [SerializeField] private Color onColor = new Color(0.2f, 0.85f, 0.3f, 1f);
    [SerializeField] private Color offColor = new Color(0.9f, 0.2f, 0.15f, 1f);
    [Tooltip("Local distance the cap sinks when pushed in.")]
    [SerializeField, Min(0f)] private float pressedDepth = 0.18f;
    [Tooltip("Local Y scale factor of the cap when pushed in (squashed look).")]
    [SerializeField, Range(0.1f, 1f)] private float pressedSquash = 0.75f;

    private Vector3 capUpPosition;
    private Vector3 capUpScale;
    private bool capRestCaptured;
    private bool isHeld;
    private BaseMachine boundMachine;
    private MaterialPropertyBlock tintBlock;

    /// <summary>True when the cap is pushed in (machine OFF).</summary>
    public bool IsPressed => machine != null && !machine.IsOn;

    public bool IsHeld => isHeld;
    public BaseMachine Machine => machine;
    public Transform Cap => cap;

    /// <summary>Assigns the button parts and syncs the art with the machine. Used by tests and builders.</summary>
    public void Configure(BaseMachine targetMachine, Transform capTransform, Renderer capArt = null,
        Renderer indicator = null) {
        machine = targetMachine;
        cap = capTransform;
        capRenderer = capArt;
        stateIndicator = indicator;
        capRestCaptured = false;
        BindMachine();
        ApplyVisual();
    }

    private void OnEnable() {
        BindMachine();
        ApplyVisual();
    }

    private void OnDisable() {
        UnbindMachine();
        isHeld = false;
    }

    /// <summary>
    /// Pushes the button: ON machine -> latched in, machine OFF; OFF machine -> pops out, machine ON.
    /// </summary>
    public void Press() {
        if (machine == null)
            return;

        machine.SetState(!machine.IsOn);
        ApplyVisual();
    }

    // ---- IGrabbable ----

    public bool CanBeGrabbed(Inventory inventory) {
        _ = inventory;
        return isActiveAndEnabled && machine != null;
    }

    public void OnGrab(Transform grabParent) {
        _ = grabParent;
        if (isHeld)
            return;

        isHeld = true;
        Press();
    }

    public void OnAttract(Vector2 attractPoint) {
        _ = attractPoint;
    }

    public void OnRelease(Vector2 throwForce) {
        _ = throwForce;
        isHeld = false;
    }

    // ---- Visual ----

    private void HandleMachinePowerChanged(MachinePowerChangedEvent evt) {
        _ = evt;
        ApplyVisual();
    }

    private void BindMachine() {
        if (boundMachine == machine)
            return;

        UnbindMachine();
        if (machine == null)
            return;

        machine.OnMachinePowerChanged += HandleMachinePowerChanged;
        boundMachine = machine;
    }

    private void UnbindMachine() {
        if (boundMachine != null)
            boundMachine.OnMachinePowerChanged -= HandleMachinePowerChanged;
        boundMachine = null;
    }

    private void ApplyVisual() {
        bool pressed = IsPressed;

        if (cap != null) {
            if (!capRestCaptured) {
                capRestCaptured = true;
                capUpPosition = cap.localPosition;
                capUpScale = cap.localScale;
            }

            cap.localPosition = pressed ? capUpPosition + Vector3.down * pressedDepth : capUpPosition;
            cap.localScale = pressed
                ? new Vector3(capUpScale.x, capUpScale.y * pressedSquash, capUpScale.z)
                : capUpScale;
        }

        if (capRenderer != null)
            PlaceholderMeshShape.ApplyTint(capRenderer, pressed ? capPressedColor : capUpColor, ref tintBlock);

        if (stateIndicator != null)
            PlaceholderMeshShape.ApplyTint(stateIndicator, pressed ? offColor : onColor, ref tintBlock);
    }
}
