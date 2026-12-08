using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The one ragdoll rule shared by the Boss and the Evil Boss (Docs/A_Corriger.md, point 36).
/// A boss never goes ragdoll when grabbed or fainted and keeps its puppet pose instead,
/// except once every robot of the factory has been saved: then both bosses go ragdoll.
/// Death is NOT covered: a dead boss always goes ragdoll and breaks apart like any robot.
/// The Evil Boss differs on one point: switching the factory off does not stop it; it powers down and
/// falls over only once every factory robot is saved (<see cref="DownEvilBoss"/>).
/// </summary>
public static class BossRagdollRule {
    private static bool listening;

    /// <summary>
    /// Replaces the scene scan of <see cref="AreAllFactoryRobotsSaved()"/> when set. Used by tests.
    /// </summary>
    public static Func<bool> AllRobotsSavedOverride { get; set; }

    /// <summary>Whether a boss may go ragdoll: only once every factory robot is saved.</summary>
    public static bool CanGoRagdoll(bool allFactoryRobotsSaved) {
        return allFactoryRobotsSaved;
    }

    /// <summary>
    /// Whether a robot keeps its puppet pose instead of going ragdoll. Only bosses do,
    /// and only while some factory robot is still to save.
    /// </summary>
    public static bool KeepsPose(bool isBoss, bool allFactoryRobotsSaved) {
        return isBoss && !CanGoRagdoll(allFactoryRobotsSaved);
    }

    /// <summary>
    /// <see cref="KeepsPose(bool, bool)"/> for a live robot. Scans the scene only for bosses.
    /// </summary>
    public static bool KeepsPose(Component robot) {
        return IsBoss(robot) && KeepsPose(true, AreAllFactoryRobotsSaved());
    }

    /// <summary>Whether the robot is the Boss or the Evil Boss.</summary>
    public static bool IsBoss(Component robot) {
        if (robot == null) {
            return false;
        }

        if (EvilBossRules.IsEvilBoss(robot)) {
            return true;
        }

        return robot.TryGetComponent(out RobotHeartNew heart) && heart.Role == RobotRole.Boss;
    }

    /// <summary>
    /// Every factory robot is saved when at least one was saved and none is still to save.
    /// </summary>
    /// <param name="savedCount">Save-eligible robots already saved (allies included).</param>
    /// <param name="stillToSaveCount">Save-eligible robots still alive and not saved.</param>
    public static bool AreAllFactoryRobotsSaved(int savedCount, int stillToSaveCount) {
        return savedCount > 0 && stillToSaveCount <= 0;
    }

    /// <summary>
    /// Counts the save-eligible robots (Worker, Worker Collector, Security Guard) among
    /// <paramref name="robots"/>: saved ones and allies are saved, dead ones are ignored,
    /// the others are still to save.
    /// </summary>
    public static bool AreAllFactoryRobotsSaved(IEnumerable<RobotStateController> robots) {
        int saved = 0;
        int stillToSave = 0;
        if (robots != null) {
            foreach (RobotStateController robot in robots) {
                if (robot == null || RobotAllegiance.IsPlayer(robot)) {
                    continue;
                }

                if (!robot.TryGetComponent(out RobotHeartNew heart) || !FactoryManager.IsSaveEligibleRole(heart.Role)) {
                    continue;
                }

                if (robot.IsSaved || RobotAllegiance.IsAlly(robot)) {
                    saved++;
                } else if (robot.CurrentState != RobotState.Dead) {
                    stillToSave++;
                }
            }
        }

        return AreAllFactoryRobotsSaved(saved, stillToSave);
    }

    /// <summary>Whether every robot of the current factory is saved (active robots of the loaded scenes).</summary>
    public static bool AreAllFactoryRobotsSaved() {
        Func<bool> provider = AllRobotsSavedOverride;
        if (provider != null) {
            return provider();
        }

        return AreAllFactoryRobotsSaved(
            UnityEngine.Object.FindObjectsByType<RobotStateController>(FindObjectsSortMode.None));
    }

    /// <summary>
    /// Once every factory robot is saved, drops the Boss if it is already fainted (it powered down
    /// standing) into ragdoll, and downs the Evil Boss whatever it is doing. Does nothing before that.
    /// </summary>
    public static void RefreshDownedBosses() {
        if (!CanGoRagdoll(AreAllFactoryRobotsSaved())) {
            return;
        }

        RobotStateController[] robots =
            UnityEngine.Object.FindObjectsByType<RobotStateController>(FindObjectsSortMode.None);
        for (int i = 0; i < robots.Length; i++) {
            RobotStateController robot = robots[i];
            if (robot == null || !IsBoss(robot)) {
                continue;
            }

            if (EvilBossRules.IsEvilBoss(robot)) {
                DownEvilBoss(robot);
                continue;
            }

            if (robot.CurrentState != RobotState.Faint) {
                continue;
            }

            robot.ReleaseBossIntoRagdoll();
        }
    }

    /// <summary>
    /// The Evil Boss is not stopped by switching the factory off: it powers down only once every factory
    /// robot is saved, and then falls over in ragdoll. Does nothing to a dead Evil Boss.
    /// </summary>
    public static void DownEvilBoss(RobotStateController evilBoss) {
        if (evilBoss == null || evilBoss.CurrentState == RobotState.Dead) {
            return;
        }

        // Nothing may wake it up again (an energy tick would put it back to Alive).
        if (evilBoss.TryGetComponent(out EnergyBot energy)) {
            energy.SetAutoRecharge(false);
        }

        if (evilBoss.CurrentState != RobotState.Faint) {
            evilBoss.UpdateState(RobotState.Faint);
        }

        evilBoss.ApplyEnemyFaintPose();
        evilBoss.ReleaseBossIntoRagdoll();
        if (evilBoss.TryGetComponent(out EvilBossMovementController evilMovement)) {
            evilMovement.ReleaseFaintRagdoll();
        }
    }

    /// <summary>Starts watching saves and deaths to release downed bosses. Called when the game starts.</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    public static void StartListening() {
        RobotStateController.OnAnyRobotSaved -= HandleRobotCountChanged;
        RobotStateController.OnAnyRobotSaved += HandleRobotCountChanged;
        RobotStateController.OnAnyRobotKilled -= HandleRobotCountChanged;
        RobotStateController.OnAnyRobotKilled += HandleRobotCountChanged;
        listening = true;
    }

    /// <summary>Stops watching saves and deaths. Used by tests.</summary>
    public static void StopListening() {
        RobotStateController.OnAnyRobotSaved -= HandleRobotCountChanged;
        RobotStateController.OnAnyRobotKilled -= HandleRobotCountChanged;
        listening = false;
    }

    /// <summary>Whether saves and deaths are being watched.</summary>
    public static bool IsListening => listening;

    private static void HandleRobotCountChanged(RobotStateController robot) {
        RefreshDownedBosses();
    }
}
