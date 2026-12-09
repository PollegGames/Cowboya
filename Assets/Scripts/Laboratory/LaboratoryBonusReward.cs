using UnityEngine;

/// <summary>
/// DocBot's colored cube or cartridge reward. The player's first grab moves it into the run's laboratory
/// storage (free colored cube or owned cartridge) and frees DocBot's hand.
/// </summary>
[DisallowMultipleComponent]
public sealed class LaboratoryBonusReward : MonoBehaviour {
    private LaboratoryProgress progress;
    private DocBotItemHolder holder;
    private CubePickup cube;
    private ModificationCartridge cartridge;
    private bool claimed;

    public bool Claimed => claimed;

    /// <summary>Connects the item to the run's reward and to the DocBot hand holding it.</summary>
    public void Configure(LaboratoryProgress laboratoryProgress, DocBotItemHolder itemHolder) {
        progress = laboratoryProgress;
        holder = itemHolder;
        cube = GetComponent<CubePickup>();
        cartridge = GetComponent<ModificationCartridge>();
        if (cube != null) {
            cube.OnGrabbed -= HandleCubeGrabbed;
            cube.OnGrabbed += HandleCubeGrabbed;
        }

        if (cartridge != null) {
            cartridge.Grabbed -= HandleCartridgeGrabbed;
            cartridge.Grabbed += HandleCartridgeGrabbed;
        }
    }

    private void HandleCubeGrabbed(CubePickup grabbed) {
        TryClaim(grabbed != null ? grabbed.transform.parent : null);
    }

    private void HandleCartridgeGrabbed(ModificationCartridge grabbed) {
        TryClaim(grabbed != null ? grabbed.CurrentHolder : null);
    }

    private void TryClaim(Transform newHolder) {
        if (claimed || progress == null) {
            return;
        }

        if (newHolder == null || newHolder.GetComponentInParent<CowboyGrabController>() == null) {
            return;
        }

        if (!progress.TryClaimAvailableBonusReward()) {
            Debug.LogWarning("DocBot's reward was taken without a reward waiting in the laboratory.", this);
        }

        claimed = true;
        holder?.NotifyBonusItemTaken(gameObject);
        Unsubscribe();
    }

    private void Unsubscribe() {
        if (cube != null) {
            cube.OnGrabbed -= HandleCubeGrabbed;
        }

        if (cartridge != null) {
            cartridge.Grabbed -= HandleCartridgeGrabbed;
        }
    }

    private void OnDestroy() {
        Unsubscribe();
    }
}
