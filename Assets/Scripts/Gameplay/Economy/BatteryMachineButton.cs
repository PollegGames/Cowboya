using System.Collections;
using UnityEngine;

/// <summary>
/// One of the four drawn buttons of the <see cref="BatteryMachine"/>: an invisible zone over the drawing.
/// Hit it with the hand like the machine levers (the hand's <see cref="ToggleBox"/> triggers the
/// <see cref="ToggleButton"/>) or grab it (a grab = one press, like <see cref="EmergencyStopButton"/>) to buy
/// the offer at <see cref="OfferIndex"/>. A quad over the drawn button flashes green when the battery drops
/// and red when the purchase is refused (no image: a plain tinted mesh, hidden the rest of the time).
/// </summary>
[RequireComponent(typeof(ToggleButton))]
public class BatteryMachineButton : MonoBehaviour, IGrabbable {
    [SerializeField] private BatteryMachine machine;
    [SerializeField, Min(0)] private int offerIndex;
    [SerializeField, Tooltip("Quad over the drawn button, enabled only while flashing; optional.")]
    private Renderer feedbackRenderer;
    [SerializeField] private Color purchasedColor = new Color(0.3f, 1f, 0.35f, 0.45f);
    [SerializeField] private Color refusedColor = new Color(1f, 0.25f, 0.2f, 0.45f);
    [SerializeField, Min(0f)] private float feedbackDuration = 0.35f;

    private ToggleButton toggleButton;
    private MaterialPropertyBlock tintBlock;
    private Coroutine feedbackRoutine;
    private bool isHeld;

    public int OfferIndex => offerIndex;
    public BatteryMachine Machine => machine;
    public Renderer FeedbackRenderer => feedbackRenderer;

    /// <summary>Wires the button. Used by tests and the machine layout.</summary>
    public void Configure(BatteryMachine targetMachine, int index, Renderer feedback) {
        machine = targetMachine;
        offerIndex = Mathf.Max(0, index);
        feedbackRenderer = feedback;
    }

    private void Awake() {
        if (machine == null)
            machine = GetComponentInParent<BatteryMachine>();
    }

    private void OnEnable() {
        toggleButton = GetComponent<ToggleButton>();
        if (toggleButton.OnToggle == null)
            toggleButton.OnToggle = new UnityEngine.Events.UnityEvent();
        toggleButton.OnToggle.RemoveListener(Press);
        toggleButton.OnToggle.AddListener(Press);
    }

    private void OnDisable() {
        if (toggleButton != null && toggleButton.OnToggle != null)
            toggleButton.OnToggle.RemoveListener(Press);
        HideFeedback();
        feedbackRoutine = null;
        isHeld = false;
    }

    /// <summary>Tries to buy this button's offer (ToggleButton callback).</summary>
    public void Press() {
        TryPress();
    }

    /// <summary>Tries to buy this button's offer and returns the outcome.</summary>
    public BatteryPurchaseResult TryPress() {
        if (machine == null) {
            Debug.LogWarning($"[{nameof(BatteryMachineButton)}] '{name}' has no machine.", this);
            return BatteryPurchaseResult.InvalidOffer;
        }

        BatteryPurchaseResult result = machine.TryPurchase(offerIndex);
        ShowFeedback(result == BatteryPurchaseResult.Purchased);
        return result;
    }

    // ---- IGrabbable: a grab is one press ----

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

    // ---- Feedback ----

    private void ShowFeedback(bool purchased) {
        if (feedbackRenderer == null || !Application.isPlaying || !isActiveAndEnabled)
            return;

        if (feedbackRoutine != null)
            StopCoroutine(feedbackRoutine);
        feedbackRoutine = StartCoroutine(Flash(purchased ? purchasedColor : refusedColor));
    }

    private IEnumerator Flash(Color color) {
        PlaceholderMeshShape.ApplyTint(feedbackRenderer, color, ref tintBlock);
        feedbackRenderer.enabled = true;
        yield return new WaitForSeconds(feedbackDuration);
        HideFeedback();
        feedbackRoutine = null;
    }

    private void HideFeedback() {
        if (feedbackRenderer != null)
            feedbackRenderer.enabled = false;
    }
}
