/// <summary>
/// Body modification carried by a cartridge of the modification machine. Serialized numeric values must not
/// be reordered.
/// </summary>
public enum ModificationId {
    /// <summary>No modification: going through the machine puts the robot back in its normal mode.</summary>
    Normal = 0,
    /// <summary>Test cartridge (SampleModification): runs the whole machine cycle and changes nothing.</summary>
    Sample = 1
}

/// <summary>
/// Applies a modification to the player once the machine has processed it. Every modification is a no-op for
/// now: the machine cycle (cartridge, doors, aspiration, exit) is tested first, the real effects come later.
/// </summary>
public static class RobotModifications {
    /// <summary>Applies <paramref name="modification"/> to the player. Returns true when something changed.</summary>
    public static bool Apply(ModificationId modification, PlayerMovementController player) {
        switch (modification) {
            case ModificationId.Normal:
            case ModificationId.Sample:
            default:
                UnityEngine.Debug.Log($"[ModificationMachine] Modification '{modification}' applied to '{(player != null ? player.name : "none")}' (no effect yet).");
                return false;
        }
    }
}
