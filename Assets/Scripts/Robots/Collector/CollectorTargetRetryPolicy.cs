using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Remembers corpses the Collector failed to bring back, so the machine stops relaunching
/// a mission that cannot succeed (corpse behind a floor, out of flight reach, ...).
/// After <see cref="MaxFailedAttempts"/> failed missions a corpse is parked: it is skipped
/// until it moves by <see cref="MovedDistanceToRetry"/> (fresh attempts) or until
/// <see cref="RetryDelay"/> has elapsed (one more attempt, parked again if it fails).
/// Pure logic with explicit time and positions, so it is testable in Edit Mode.
/// </summary>
public sealed class CollectorTargetRetryPolicy {
    private readonly Dictionary<int, FailureRecord> records = new();

    public CollectorTargetRetryPolicy(int maxFailedAttempts, float retryDelay, float movedDistanceToRetry) {
        MaxFailedAttempts = Mathf.Max(1, maxFailedAttempts);
        RetryDelay = Mathf.Max(0f, retryDelay);
        MovedDistanceToRetry = Mathf.Max(0.01f, movedDistanceToRetry);
    }

    public int MaxFailedAttempts { get; }
    public float RetryDelay { get; }
    public float MovedDistanceToRetry { get; }
    public int TrackedTargetCount => records.Count;

    /// <summary>
    /// Records one failed mission for a corpse generation. Returns true when the corpse
    /// is now parked.
    /// </summary>
    public bool RegisterFailure(int targetId, int generation, Vector2 center, float now) {
        if (!records.TryGetValue(targetId, out FailureRecord record) || record.Generation != generation)
            record = new FailureRecord { Generation = generation };

        record.FailedAttempts++;
        record.LastFailureCenter = center;
        bool parked = record.FailedAttempts >= MaxFailedAttempts;
        record.ParkedUntil = parked ? now + RetryDelay : float.NegativeInfinity;
        records[targetId] = record;
        return parked;
    }

    /// <summary>
    /// Returns whether the corpse must be skipped for now. A corpse that moved far enough
    /// since its last failure is forgotten and gets fresh attempts.
    /// </summary>
    public bool IsParked(int targetId, int generation, Vector2 center, float now) {
        if (!records.TryGetValue(targetId, out FailureRecord record))
            return false;

        if (record.Generation != generation
            || (center - record.LastFailureCenter).sqrMagnitude
                >= MovedDistanceToRetry * MovedDistanceToRetry) {
            records.Remove(targetId);
            return false;
        }

        return record.FailedAttempts >= MaxFailedAttempts && now < record.ParkedUntil;
    }

    /// <summary>Gets the failed mission count recorded for a corpse generation.</summary>
    public int GetFailedAttempts(int targetId, int generation) {
        return records.TryGetValue(targetId, out FailureRecord record) && record.Generation == generation
            ? record.FailedAttempts
            : 0;
    }

    /// <summary>Forgets a corpse (collected, released or no longer dead).</summary>
    public void Forget(int targetId) {
        records.Remove(targetId);
    }

    /// <summary>Forgets every corpse.</summary>
    public void Clear() {
        records.Clear();
    }

    private struct FailureRecord {
        public int Generation;
        public int FailedAttempts;
        public Vector2 LastFailureCenter;
        public float ParkedUntil;
    }
}
