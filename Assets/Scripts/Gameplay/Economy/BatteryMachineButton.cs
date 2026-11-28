using System.Collections;
using UnityEngine;

/// <summary>
/// One button of the <see cref="BatteryMachine"/>. Hit it like any machine button (the player's
/// <see cref="ToggleBox"/> triggers the <see cref="ToggleButton"/>) to buy the offer at <see cref="OfferIndex"/>.
/// The button flashes green when the purchase works and red when it is refused.
/// </summary>
[RequireComponent(typeof(ToggleButton))]
public class BatteryMachineButton : MonoBehaviour {
    [SerializeField] private BatteryMachine machine;
    [SerializeField, Min(0)] private int offerIndex;
    [SerializeField, Tooltip("Tinted for feedback; optional.")]
    private SpriteRenderer feedbackRenderer;
    [SerializeField] private Color purchasedColor = new Color(0.3f, 1f, 0.35f, 1f);
    [SerializeField] private Color refusedColor = new Color(1f, 0.3f, 0.25f, 1f);
    [SerializeField, Min(0f)] private float feedbackDuration = 0.35f;

    private ToggleButton toggleButton;
    private Color idleColor = Color.white;
    private Coroutine feedbackRoutine;

    public int OfferIndex => offerIndex;
    public BatteryMachine Machine => machine;

    /// <summary>Wires the button. Used by tests and the prefab baker.</summary>
    public void Configure(BatteryMachine targetMachine, int index, SpriteRenderer feedback) {
        machine = targetMachine;
        offerIndex = Mathf.Max(0, index);
        feedbackRenderer = feedback;
    }

    private void Awake() {
        if (machine == null)
            machine = GetComponentInParent<BatteryMachine>();
        if (feedbackRenderer != null)
            idleColor = feedbackRenderer.color;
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
        if (feedbackRenderer != null)
            feedbackRenderer.color = idleColor;
        feedbackRoutine = null;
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

    private void ShowFeedback(bool purchased) {
        if (feedbackRenderer == null || !Application.isPlaying || !isActiveAndEnabled)
            return;

        if (feedbackRoutine != null)
            StopCoroutine(feedbackRoutine);
        feedbackRoutine = StartCoroutine(Flash(purchased ? purchasedColor : refusedColor));
    }

    private IEnumerator Flash(Color color) {
        feedbackRenderer.color = color;
        yield return new WaitForSeconds(feedbackDuration);
        feedbackRenderer.color = idleColor;
        feedbackRoutine = null;
    }
}
