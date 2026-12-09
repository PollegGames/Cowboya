using System;
using System.Collections.Generic;

/// <summary>
/// Run checkpoint written to disk: the step the Continue button resumes, plus everything the run keeps
/// between deaths (laboratory, run stats, allies). Restart (Play) deletes it.
/// </summary>
[Serializable]
public class RunSaveData
{
    public const int CurrentVersion = 2;
    public const int OldestReadableVersion = 1;

    public int SaveVersion = CurrentVersion;
    public int ReachedStepIndex;
    public int ReachedLevelIndex = 1;

    /// <summary>True when the checkpoint was written by a player death (Continue starts in the laboratory).</summary>
    public bool WrittenAfterDeath;

    /// <summary>Number of deaths since the run was started from level 1.</summary>
    public int DeathCount;

    /// <summary>Whether the snapshots below were written (version 1 checkpoints have none).</summary>
    public bool HasRunSnapshot;

    /// <summary><see cref="LaboratoryProgress"/> serialized with JsonUtility.</summary>
    public string LaboratoryJson;

    public PlayerRunStatsSnapshot RunStats = new PlayerRunStatsSnapshot();

    /// <summary>Roles of the run's allies (<see cref="RobotRole"/> values), in recruitment order.</summary>
    public List<int> AllyRoles = new List<int>();

    /// <summary>
    /// Returns whether this checkpoint contains a usable reached run step.
    /// </summary>
    public bool IsValid()
    {
        return SaveVersion >= OldestReadableVersion
            && SaveVersion <= CurrentVersion
            && ReachedStepIndex >= 0
            && ReachedLevelIndex >= 1;
    }
}
