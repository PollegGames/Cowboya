using UnityEngine;

/// <summary>
/// Workers have no perception zone: this sensor tells the brain when the player comes within
/// <see cref="RobotMoralityRules.WorkerNoticeDistance"/>, with the player's morality, so a Worker can flee
/// a player of very low morality. Added by <see cref="RobotBrainNew"/>; it only works for Workers.
/// </summary>
[DisallowMultipleComponent]
public sealed class RobotMoralitySensor : MonoBehaviour {
    private const float CheckInterval = 0.3f;

    private RobotBrainNew brain;
    private RobotHeartNew heart;
    private Transform player;
    private bool playerNearby;
    private float nextCheck;

    private void Awake() {
        brain = GetComponent<RobotBrainNew>();
        heart = GetComponent<RobotHeartNew>();
        nextCheck = Random.value * CheckInterval;
    }

    private void Update() {
        nextCheck -= Time.deltaTime;
        if (nextCheck > 0f) {
            return;
        }

        nextCheck = CheckInterval;
        if (brain == null || !brain.isActiveAndEnabled || heart == null || heart.Role != RobotRole.Worker
            || RobotAllegiance.IsAlly(GetComponent<RobotStateController>())) {
            SetNearby(false, 0f);
            return;
        }

        if (player == null) {
            GameObject tagged = GameObject.FindWithTag("Player");
            PlayerBrain playerBrain = tagged != null ? tagged.GetComponentInParent<PlayerBrain>() : null;
            player = playerBrain != null ? playerBrain.transform : tagged != null ? tagged.transform : null;
        }

        if (player == null) {
            SetNearby(false, 0f);
            return;
        }

        Vector2 delta = player.position - transform.position;
        bool nearby = delta.sqrMagnitude <= RobotMoralityRules.WorkerNoticeDistance * RobotMoralityRules.WorkerNoticeDistance;
        SetNearby(nearby, nearby ? RobotMoralityRules.ReadPlayerMorality(player) : 0f);
    }

    private void SetNearby(bool nearby, float morality) {
        if (!nearby && !playerNearby) {
            return;
        }

        playerNearby = nearby;
        brain?.OnPlayerNearbyObserved(player, nearby, morality);
    }
}
