using UnityEngine;

/// <summary>What DocBot holds out at the next visit in exchange for one Junk.</summary>
public enum ScientistRewardKind {
    None = 0,
    WhiteCube = 1,
    ColoredCube = 2,
    Cartridge = 3
}

/// <summary>
/// Chances of DocBot's reward for one Junk. The first gift gives 60% white cube, 30% colored cube and
/// 10% cartridge; each gift already made lowers the colored and cartridge chances (the white cube takes
/// the rest). Only a new run (Play) resets the gift count.
/// </summary>
public static class ScientistRewardOdds {
    public const float BaseColoredChance = 0.30f;
    public const float BaseCartridgeChance = 0.10f;
    /// <summary>Multiplier applied to the colored and cartridge chances for each gift already made.</summary>
    public const float DecayPerGift = 0.85f;

    /// <summary>Chances for the next gift after <paramref name="giftsBefore"/> earlier gifts.</summary>
    public static void GetChances(
        int giftsBefore,
        bool cartridgeAvailable,
        out float white,
        out float colored,
        out float cartridge) {
        float factor = Mathf.Pow(DecayPerGift, Mathf.Max(0, giftsBefore));
        colored = BaseColoredChance * factor;
        cartridge = cartridgeAvailable ? BaseCartridgeChance * factor : 0f;
        white = 1f - colored - cartridge;
    }

    /// <summary>
    /// Picks the reward kind for <paramref name="roll"/> in [0, 1): white first, then colored, then cartridge.
    /// </summary>
    public static ScientistRewardKind Pick(int giftsBefore, bool cartridgeAvailable, float roll) {
        GetChances(giftsBefore, cartridgeAvailable, out float white, out float colored, out _);
        float value = Mathf.Clamp01(roll);
        if (value < white) {
            return ScientistRewardKind.WhiteCube;
        }

        if (value < white + colored || !cartridgeAvailable) {
            return ScientistRewardKind.ColoredCube;
        }

        return ScientistRewardKind.Cartridge;
    }
}
