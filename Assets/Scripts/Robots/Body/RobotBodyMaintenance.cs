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

        RobotAllyController ally = controller.GetComponent<RobotAllyController>();
        if (!isBoss && ally != null && ally.IsAlly)
        {
            // An ally is a robot the player saved: never recycle it into the pool (it would come back as a fresh
            // enemy that can be saved again). It drops its path and its controller picks a new one.
            if (controller is RobotBodyController allyBody)
                allyBody.StopMovement();
            Debug.Log($"[RobotBodyMaintenance] Ally '{controller.name}' is stuck; it stays and re-plans.", controller);
            return;
        }

        if (!ShouldRespawnWhenStuck(isBoss, isAlly: false))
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

        // The level's population takes the robot out, spawns its replacement (RobotReplacementRules: a stuck
        // Worker comes back at its home) and sends the body back to the pool.
        RobotPopulation population = RobotPopulation.Current;
        if (population != null)
        {
            population.Despawn(controller.gameObject, RobotDespawnReason.Stuck);
            return;
        }

        // No level population (a scene set up by hand, a test): the old direct path.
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
        return ShouldRespawnWhenStuck(isBoss, isAlly: false);
    }

    /// <summary>
    /// Whether a robot stuck on its path is replaced by a new one. Never for the Boss nor for an ally of the player.
    /// </summary>
    public static bool ShouldRespawnWhenStuck(bool isBoss, bool isAlly)
    {
        // Workers stand for every non-Boss enemy here: the table only singles out the Boss and the allies.
        return RobotReplacementRules.LeavesWhenStuck(
            isBoss ? RobotRole.Boss : RobotRole.Worker,
            isAlly ? RobotSide.Ally : RobotSide.Enemy);
    }

    public void OnReleaseToPool()
    {
    }

    public void OnAcquireFromPool()
    {
    }
}

