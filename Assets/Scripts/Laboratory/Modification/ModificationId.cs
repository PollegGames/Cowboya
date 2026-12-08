/// <summary>
/// Body modification carried by a cartridge of the modification machine. Serialized numeric values must not
/// be reordered.
/// </summary>
public enum ModificationId {
    /// <summary>Normal cartridge (SampleModification drawing), or no cartridge: the robot gets back its normal body (every kit off).</summary>
    Normal = 0,
    /// <summary>Former test cartridge, no longer baked: runs the whole machine cycle and changes nothing.</summary>
    Sample = 1,
    /// <summary>Wheels cartridge (WheelsModification): the robot rolls on wheels instead of walking.</summary>
    Wheels = 2,
    /// <summary>Boxing cartridge (BoxingModification): a boxing glove on each hand, punches hit much harder.</summary>
    Boxing = 3
}

/// <summary>
/// Applies a modification to the player once the machine has processed it, and keeps the player's body
/// modifications for the rest of the run (<see cref="PlayerRunStats.BodyModifications"/>), so the next level
/// spawns the player the same way (<see cref="ApplyBodies"/>).
/// Wheels and Boxing stack: the player can have both. The Normal cartridge takes every kit off.
/// </summary>
public static class RobotModifications {
    /// <summary>
    /// Applies <paramref name="modification"/> to the player and records it in the run. Returns true when the
    /// body changed. The Sample cartridge changes nothing and records nothing.
    /// </summary>
    public static bool Apply(ModificationId modification, PlayerMovementController player) {
        if (modification == ModificationId.Sample) {
            UnityEngine.Debug.Log($"[ModificationMachine] Modification 'Sample' applied to '{(player != null ? player.name : "none")}' (no effect).");
            return false;
        }

        bool changed = player != null && ApplyBody(modification, player.gameObject);
        PlayerRunStats run = RunProgressManager.Instance != null ? RunProgressManager.Instance.RunStats : null;
        if (run != null) {
            Record(run.BodyModifications, modification);
        }

        UnityEngine.Debug.Log($"[ModificationMachine] Modification '{modification}' applied to '{(player != null ? player.name : "none")}' (changed={changed}).");
        return changed;
    }

    /// <summary>
    /// True when <paramref name="modification"/> adds to the body modifications already installed (Wheels and
    /// Boxing). A future cartridge that must replace the others returns false here.
    /// </summary>
    public static bool Stacks(ModificationId modification) {
        return modification == ModificationId.Wheels || modification == ModificationId.Boxing;
    }

    /// <summary>
    /// Updates the list of installed body modifications as <paramref name="modification"/> would: Normal empties
    /// it, Sample leaves it alone, a stacking one is added once, any other replaces the whole list.
    /// </summary>
    public static void Record(System.Collections.Generic.List<ModificationId> installed, ModificationId modification) {
        if (installed == null || modification == ModificationId.Sample) {
            return;
        }

        if (modification == ModificationId.Normal || !Stacks(modification)) {
            installed.Clear();
        }

        if (modification != ModificationId.Normal && !installed.Contains(modification)) {
            installed.Add(modification);
        }
    }

    /// <summary>
    /// Gives the robot the body of <paramref name="modification"/>, without recording it: Wheels mounts the wheel
    /// kit and Boxing the gloves (each keeps the other), Normal takes every kit off, Sample changes nothing.
    /// Used by the machine. Returns true when the body changed.
    /// </summary>
    public static bool ApplyBody(ModificationId modification, UnityEngine.GameObject robot) {
        if (robot == null || modification == ModificationId.Sample) {
            return false;
        }

        bool changed = false;
        if (!Stacks(modification)) {
            changed |= SetWheels(robot, false);
            changed |= SetGloves(robot, false);
        }

        if (modification == ModificationId.Wheels) {
            changed |= SetWheels(robot, true);
        } else if (modification == ModificationId.Boxing) {
            changed |= SetGloves(robot, true);
        }

        return changed;
    }

    /// <summary>
    /// Gives the robot exactly the body modifications of <paramref name="installed"/> (every other kit off). Used
    /// when the player spawns, from <see cref="PlayerRunStats.BodyModifications"/>. Returns true when the body
    /// changed.
    /// </summary>
    public static bool ApplyBodies(System.Collections.Generic.IEnumerable<ModificationId> installed, UnityEngine.GameObject robot) {
        if (robot == null) {
            return false;
        }

        bool wantWheels = false;
        bool wantGloves = false;
        if (installed != null) {
            foreach (ModificationId modification in installed) {
                wantWheels |= modification == ModificationId.Wheels;
                wantGloves |= modification == ModificationId.Boxing;
            }
        }

        bool changed = SetWheels(robot, wantWheels);
        changed |= SetGloves(robot, wantGloves);
        return changed;
    }

    private static bool SetWheels(UnityEngine.GameObject robot, bool on) {
        RobotWheelDrive wheels = robot.GetComponent<RobotWheelDrive>();
        if (wheels == null || wheels.WheelsOn == on) {
            return false;
        }

        wheels.SetWheelsOn(on);
        return true;
    }

    private static bool SetGloves(UnityEngine.GameObject robot, bool on) {
        RobotBoxingGloves gloves = robot.GetComponent<RobotBoxingGloves>();
        if (gloves == null || gloves.GlovesOn == on) {
            return false;
        }

        gloves.SetGlovesOn(on);
        return true;
    }
}
