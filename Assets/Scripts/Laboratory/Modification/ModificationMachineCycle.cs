using System;

/// <summary>Step of the modification machine cycle.</summary>
public enum ModificationMachinePhase {
    /// <summary>No cartridge plugged in: doors shut, lights off.</summary>
    Empty,
    /// <summary>Cartridge plugged in: the left door is available (green light).</summary>
    Ready,
    /// <summary>The player stands at the left door: its panels open (orange light).</summary>
    Opening,
    /// <summary>The player, limp, is pulled into the left door (orange light).</summary>
    Aspirating,
    /// <summary>The player is inside, hidden, left door shut (orange light). The modification applies at the end.</summary>
    Processing,
    /// <summary>The right door opens and throws the player out, still limp (red light).</summary>
    Ejecting,
    /// <summary>The right door shuts, the player gets up (red light), then back to <see cref="Ready"/>.</summary>
    Cooldown
}

/// <summary>Light of the machine that is lit (the drawing has green, orange and red from top to bottom).</summary>
public enum ModificationMachineLight {
    None,
    Green,
    Orange,
    Red
}

/// <summary>
/// Timing and rules of the modification machine, without any Unity object, so the whole cycle can be tested:
/// cartridge in, player at the left door, panels open, aspiration, processing, exit by the right door, cooldown.
/// </summary>
public sealed class ModificationMachineCycle {
    private readonly float presenceSeconds;
    private readonly float openSeconds;
    private readonly float aspirateMaxSeconds;
    private readonly float processSeconds;
    private readonly float ejectSeconds;
    private readonly float cooldownSeconds;

    private float phaseTime;
    private float presenceTime;

    /// <summary>Called on every phase change with (previous, next).</summary>
    public event Action<ModificationMachinePhase, ModificationMachinePhase> PhaseChanged;

    public ModificationMachineCycle(
        float presenceSeconds = 1.2f,
        float openSeconds = 1.6f,
        float aspirateMaxSeconds = 3.5f,
        float processSeconds = 5f,
        float ejectSeconds = 2.8f,
        float cooldownSeconds = 3f) {
        this.presenceSeconds = Math.Max(0f, presenceSeconds);
        this.openSeconds = Math.Max(0f, openSeconds);
        this.aspirateMaxSeconds = Math.Max(0f, aspirateMaxSeconds);
        this.processSeconds = Math.Max(0f, processSeconds);
        this.ejectSeconds = Math.Max(0f, ejectSeconds);
        this.cooldownSeconds = Math.Max(0f, cooldownSeconds);
    }

    public ModificationMachinePhase Phase { get; private set; } = ModificationMachinePhase.Empty;

    /// <summary>Seconds spent in the current phase.</summary>
    public float PhaseTime => phaseTime;

    public bool HasCartridge => Phase != ModificationMachinePhase.Empty;

    /// <summary>The cartridge can be pulled out only while the machine waits for the player.</summary>
    public bool CanRemoveCartridge => Phase == ModificationMachinePhase.Ready;

    /// <summary>Panels of the left door (entry) open.</summary>
    public bool EntryOpen => Phase == ModificationMachinePhase.Opening || Phase == ModificationMachinePhase.Aspirating;

    /// <summary>Panels of the right door (exit) open.</summary>
    public bool ExitOpen => Phase == ModificationMachinePhase.Ejecting;

    /// <summary>The machine holds the player limp (ragdoll), from the aspiration to the end of the exit.</summary>
    public bool HoldsPlayer => Phase == ModificationMachinePhase.Aspirating
        || Phase == ModificationMachinePhase.Processing
        || Phase == ModificationMachinePhase.Ejecting;

    /// <summary>The player is inside the machine: not drawn, not simulated.</summary>
    public bool PlayerInside => Phase == ModificationMachinePhase.Processing;

    public ModificationMachineLight Light {
        get {
            switch (Phase) {
                case ModificationMachinePhase.Ready:
                    return ModificationMachineLight.Green;
                case ModificationMachinePhase.Opening:
                case ModificationMachinePhase.Aspirating:
                case ModificationMachinePhase.Processing:
                    return ModificationMachineLight.Orange;
                case ModificationMachinePhase.Ejecting:
                case ModificationMachinePhase.Cooldown:
                    return ModificationMachineLight.Red;
                default:
                    return ModificationMachineLight.None;
            }
        }
    }

    /// <summary>Plugs a cartridge in. Only possible when the slot is empty.</summary>
    public bool InsertCartridge() {
        if (Phase != ModificationMachinePhase.Empty) {
            return false;
        }

        SetPhase(ModificationMachinePhase.Ready);
        return true;
    }

    /// <summary>Pulls the cartridge out. Refused while a player is going through the machine.</summary>
    public bool RemoveCartridge() {
        if (!CanRemoveCartridge) {
            return false;
        }

        SetPhase(ModificationMachinePhase.Empty);
        return true;
    }

    /// <summary>
    /// Advances the cycle. <paramref name="playerAtEntry"/>: the player stands in front of the left door.
    /// <paramref name="playerSwallowed"/>: the aspirated player reached the inside of the left door.
    /// </summary>
    public void Tick(float deltaTime, bool playerAtEntry, bool playerSwallowed) {
        phaseTime += Math.Max(0f, deltaTime);

        switch (Phase) {
            case ModificationMachinePhase.Ready:
                presenceTime = playerAtEntry ? presenceTime + Math.Max(0f, deltaTime) : 0f;
                if (playerAtEntry && presenceTime >= presenceSeconds) {
                    SetPhase(ModificationMachinePhase.Opening);
                }
                break;
            case ModificationMachinePhase.Opening:
                if (phaseTime >= openSeconds) {
                    SetPhase(ModificationMachinePhase.Aspirating);
                }
                break;
            case ModificationMachinePhase.Aspirating:
                // Never stuck: a player held back by something is swallowed anyway after the maximum time.
                if (playerSwallowed || phaseTime >= aspirateMaxSeconds) {
                    SetPhase(ModificationMachinePhase.Processing);
                }
                break;
            case ModificationMachinePhase.Processing:
                if (phaseTime >= processSeconds) {
                    SetPhase(ModificationMachinePhase.Ejecting);
                }
                break;
            case ModificationMachinePhase.Ejecting:
                if (phaseTime >= ejectSeconds) {
                    SetPhase(ModificationMachinePhase.Cooldown);
                }
                break;
            case ModificationMachinePhase.Cooldown:
                if (phaseTime >= cooldownSeconds) {
                    SetPhase(ModificationMachinePhase.Ready);
                }
                break;
        }
    }

    private void SetPhase(ModificationMachinePhase next) {
        ModificationMachinePhase previous = Phase;
        Phase = next;
        phaseTime = 0f;
        presenceTime = 0f;
        PhaseChanged?.Invoke(previous, next);
    }
}
