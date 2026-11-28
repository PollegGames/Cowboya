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
    [SerializeField, Tooltip("Mesh (or sprite) tinted for feedback; optional. Keep it when swapping the placeholder art.")]
    private Renderer feedbackRenderer;
    [SerializeField] private Color purchasedColor = new Color(0.3f, 1f, 0.35f, 1f);
    [SerializeField] private Color refusedColor = new Color(1f, 0.3f, 0.25f, 1f);
    [SerializeField, Min(0f)] private float feedbackDuration = 0.35f;

    private ToggleButton toggleButton;
    private MaterialPropertyBlock tintBlock;
    private Coroutine feedbackRoutine;

    public int OfferIndex => offerIndex;
    public BatteryMachine Machine => machine;

    /// <summary>Wires the button. Used by tests and the prefab baker.</summary>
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
        ClearTint();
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
        ApplyTint(color);
        yield return new WaitForSeconds(feedbackDuration);
        ClearTint();
        feedbackRoutine = null;
    }

    private void ApplyTint(Color color) {
        tintBlock ??= new MaterialPropertyBlock();
        feedbackRenderer.GetPropertyBlock(tintBlock);
        // _BaseColor: URP materials; _Color: sprites and built-in materials.
        tintBlock.SetColor("_BaseColor", color);
        tintBlock.SetColor("_Color", color);
        feedbackRenderer.SetPropertyBlock(tintBlock);
    }

    private void ClearTint() {
        if (feedbackRenderer != null)
            feedbackRenderer.SetPropertyBlock(null);
    }
}
