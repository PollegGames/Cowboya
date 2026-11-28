using System;
using UnityEngine;

/// <summary>One battery sold by the <see cref="BatteryMachine"/>.</summary>
[Serializable]
public struct BatteryOffer {
    [Min(0f), Tooltip("Max energy added for the current level.")]
    public float Energy;
    [Min(0), Tooltip("Price in gears.")]
    public int Price;

    public BatteryOffer(float energy, int price) {
        Energy = energy;
        Price = price;
    }
}

/// <summary>Outcome of a purchase attempt.</summary>
public enum BatteryPurchaseResult {
    Purchased,
    NotEnoughGears,
    InvalidOffer,
    NoRunStats,
    NoPlayer,
}

/// <summary>
/// Sells max energy for gears. The bought energy only lasts for the current level:
/// it is stored in <see cref="PlayerRunStats.LevelMaxEnergyBonus"/>, which the next level clears.
/// The player buys by hitting one of the machine's buttons (<see cref="BatteryMachineButton"/>,
/// a <see cref="ToggleButton"/> like the other machines).
/// </summary>
public class BatteryMachine : MonoBehaviour {
    /// <summary>Default offers: 10/20/30/40 energy for 5/10/15/20 gears.</summary>
    public static readonly BatteryOffer[] DefaultOffers = {
        new BatteryOffer(10f, 5),
        new BatteryOffer(20f, 10),
        new BatteryOffer(30f, 15),
        new BatteryOffer(40f, 20),
    };

    [SerializeField, Tooltip("Batteries for sale, one per button index.")]
    private BatteryOffer[] offers = (BatteryOffer[])DefaultOffers.Clone();
    [SerializeField, Tooltip("Also fills the bought energy, like plugging in a charged battery.")]
    private bool fillBoughtEnergy = true;

    private PlayerRunStats runStatsOverride;
    private RobotStats playerOverride;

    /// <summary>Raised after every attempt with the offer index and the outcome.</summary>
    public event Action<int, BatteryPurchaseResult> PurchaseAttempted;

    public int OfferCount => offers != null ? offers.Length : 0;

    /// <summary>The offer at <paramref name="index"/>, or a zero offer when out of range.</summary>
    public BatteryOffer GetOffer(int index) {
        return offers != null && index >= 0 && index < offers.Length ? offers[index] : default;
    }

    /// <summary>Replaces the offers. Used by tests and the prefab baker.</summary>
    public void SetOffers(BatteryOffer[] newOffers) {
        offers = newOffers != null ? (BatteryOffer[])newOffers.Clone() : Array.Empty<BatteryOffer>();
    }

    /// <summary>Uses these stats instead of the run's and the player's. Used by tests.</summary>
    public void SetOverrides(PlayerRunStats runStats, RobotStats player) {
        runStatsOverride = runStats;
        playerOverride = player;
    }

    /// <summary>Buys the offer at <paramref name="index"/> for the current player.</summary>
    public BatteryPurchaseResult TryPurchase(int index) {
        BatteryPurchaseResult result;
        if (offers == null || index < 0 || index >= offers.Length)
            result = BatteryPurchaseResult.InvalidOffer;
        else
            result = Purchase(offers[index], ResolveRunStats(), ResolvePlayer(), fillBoughtEnergy);

        Debug.Log($"[{nameof(BatteryMachine)}] Offer {index}: {result}.", this);
        PurchaseAttempted?.Invoke(index, result);
        return result;
    }

    /// <summary>
    /// Spends the offer's gears and raises the player's max energy for the current level.
    /// Nothing changes unless the result is <see cref="BatteryPurchaseResult.Purchased"/>.
    /// </summary>
    public static BatteryPurchaseResult Purchase(BatteryOffer offer, PlayerRunStats runStats, RobotStats player, bool fillEnergy) {
        if (offer.Energy <= 0f || offer.Price < 0)
            return BatteryPurchaseResult.InvalidOffer;
        if (runStats == null)
            return BatteryPurchaseResult.NoRunStats;
        if (player == null)
            return BatteryPurchaseResult.NoPlayer;
        if (!runStats.TrySpendGears(offer.Price))
            return BatteryPurchaseResult.NotEnoughGears;

        runStats.AddLevelMaxEnergyBonus(offer.Energy);
        player.MaxEnergy += offer.Energy;
        // UpdateEnergy also raises OnEnergyChanged so the HUD bar picks up the new max.
        player.UpdateEnergy(fillEnergy ? offer.Energy : 0f);
        return BatteryPurchaseResult.Purchased;
    }

    private PlayerRunStats ResolveRunStats() {
        if (runStatsOverride != null)
            return runStatsOverride;

        RunProgressManager run = RunProgressManager.Instance;
        return run != null ? run.RunStats : null;
    }

    private RobotStats ResolvePlayer() {
        if (playerOverride != null)
            return playerOverride;

        PlayerBrain player = FindFirstObjectByType<PlayerBrain>();
        RobotStateController state = player != null ? player.GetComponent<RobotStateController>() : null;
        return state != null ? state.Stats : null;
    }
}
