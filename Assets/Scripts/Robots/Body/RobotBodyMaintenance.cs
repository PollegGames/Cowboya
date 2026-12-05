using UnityEngine;

/// <summary>
/// Handles physical maintenance actions such as recovering stuck robots and respawning.
/// Keeps this logic out of Memory to maintain the Heart/Brain/Body separation.
/// </summary>
[RequireComponent(typeof(RobotMemoryNew))]
public class RobotBodyMaintenance : MonoBehaviour, IPooledObject
{
    [SerializeField] private RobotMemoryNew memory;
    private IRobotRespawnService respawnService;

    private void Awake()
    {
        if (memory == null)
            memory = GetComponent<RobotMemoryNew>();
    }

    public void SetRespawnService(IRobotRespawnService service)
    {
        respawnService = service;
    }

    /// <summary>
    /// Generic stuck handler for new BodyController flow.
    /// </summary>
    /// <param name="controller">The stuck robot component.</param>
    /// <param name="isBoss">If true, respawns a boss.</param>
    public void OnStuck(MonoBehaviour controller, bool isBoss)
    {
        HandleRespawn(controller, isBoss);
    }

    private void HandleRespawn(MonoBehaviour controller, bool isBoss)
    {
        if (controller == null)
            return;

        var stateController = controller.GetComponent<RobotStateController>();
        if (stateController != null && stateController.CurrentState == RobotState.Dead)
            return;

        if (!ShouldRespawnWhenStuck(isBoss))
        {
            // The Boss is unique and lives in the end room: never recreate it elsewhere
            // (the respawn used to drop a new Boss on a random Work point, i.e. in the Worker room).
            // Drop the blocked path; its next patrol picks a new end-room target.
            if (controller is RobotBodyController body)
                body.StopMovement();
            // Without a path the patrol would never arrive: finish it so the next one picks another target.
            var heart = controller.GetComponent<RobotHeartNew>();
            if (heart != null && heart.CurrentTask != null && heart.CurrentTask.Type == RobotTaskType.Patrol)
                heart.CompleteCurrentTask();
            Debug.Log($"[Boss] '{controller.name}' is stuck; it stays in its room and re-plans.", controller);
            return;
        }

        var respawn = respawnService;
        if (respawn == null)
        {
            Debug.LogError("[RobotBodyMaintenance] Cannot respawn: service is null!");
        }
        else
        {
            if (isBoss)
                respawn.RespawnBoss();
            else
                respawn.RespawnWorker();
        }

        ObjectPool.Instance.Release(controller.gameObject);
    }

    /// <summary>
    /// Whether a robot stuck on its path is replaced by a new one. Never for the Boss.
    /// </summary>
    public static bool ShouldRespawnWhenStuck(bool isBoss)
    {
        return !isBoss;
    }

    public void OnReleaseToPool()
    {
    }

    public void OnAcquireFromPool()
    {
    }
}

