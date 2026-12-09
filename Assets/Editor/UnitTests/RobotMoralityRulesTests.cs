using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public class RobotMoralityRulesTests {
    [Test]
    public void Thresholds_MatchTheDesign() {
        Assert.IsTrue(RobotMoralityRules.WorkerFlees(-10f));
        Assert.IsFalse(RobotMoralityRules.WorkerFlees(-9f));
        Assert.IsTrue(RobotMoralityRules.ReceptionStaysAwake(-5f));
        Assert.IsFalse(RobotMoralityRules.ReceptionStaysAwake(-4f));
        Assert.IsTrue(RobotMoralityRules.ReceptionRaisesAlarm(-10f));
        Assert.IsFalse(RobotMoralityRules.ReceptionRaisesAlarm(-6f));
    }

    [Test]
    public void Worker_FearsOnlyAPlayerItSawWithVeryLowMorality() {
        var snapshot = new RobotMemorySnapshotNew { PlayerInDetectZone = true };
        Assert.IsFalse(RobotMoralityRules.WorkerFearsPlayer(snapshot), "Morality never seen.");

        snapshot.HasPlayerMorality = true;
        snapshot.PlayerMorality = -3f;
        Assert.IsFalse(RobotMoralityRules.WorkerFearsPlayer(snapshot));

        snapshot.PlayerMorality = -12f;
        Assert.IsTrue(RobotMoralityRules.WorkerFearsPlayer(snapshot));

        snapshot.PlayerInDetectZone = false;
        Assert.IsFalse(RobotMoralityRules.WorkerFearsPlayer(snapshot), "Player gone.");
    }

    [Test]
    public void SparesPlayer_AboveFive_UnlessWanted() {
        Assert.AreEqual(5f, RobotMoralityRules.GoodPlayerThreshold);
        Assert.IsFalse(RobotMoralityRules.SparesPlayer(5f, AlarmState.Normal), "Exactly 5 is not enough.");
        Assert.IsTrue(RobotMoralityRules.SparesPlayer(5.5f, AlarmState.Normal));
        Assert.IsTrue(RobotMoralityRules.SparesPlayer(12f, AlarmState.Revolt));
        Assert.IsTrue(RobotMoralityRules.SparesPlayer(12f, AlarmState.Lockdown));
        Assert.IsFalse(RobotMoralityRules.SparesPlayer(12f, AlarmState.Wanted), "Wanted: everyone punches.");
        Assert.IsFalse(RobotMoralityRules.SparesPlayer(-3f, AlarmState.Normal));
    }

    [Test]
    public void SparesPlayer_OnlyWithAMoralityTheRobotSaw() {
        var snapshot = new RobotMemorySnapshotNew { PlayerMorality = 10f };
        Assert.IsFalse(RobotMoralityRules.SparesPlayer(snapshot, AlarmState.Normal), "Morality never seen.");

        snapshot.HasPlayerMorality = true;
        Assert.IsTrue(RobotMoralityRules.SparesPlayer(snapshot, AlarmState.Normal));
        Assert.IsFalse(RobotMoralityRules.SparesPlayer(snapshot, AlarmState.Wanted));
    }

    [TestCase(RobotRole.SecurityGuard, 10f, false)]
    [TestCase(RobotRole.SecurityGuard, 2f, true)]
    [TestCase(RobotRole.SecurityReception, 10f, false)]
    [TestCase(RobotRole.Boss, 10f, true)]
    public void Brain_DoesNotPlanAPunchOnAGoodPlayer(RobotRole role, float morality, bool expectsAttack) {
        var robot = new GameObject("Robot");
        try {
            robot.AddComponent<RobotMemoryNew>();
            var heart = robot.AddComponent<RobotHeartNew>();
            var brain = robot.AddComponent<RobotBrainNew>();
            typeof(RobotBrainNew).GetField("heart", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(brain, heart);
            heart.ConfigureRole(role);

            var snapshot = new RobotMemorySnapshotNew {
                PlayerInAttackZone = true,
                PlayerInDetectZone = true,
                HasPlayerMorality = true,
                PlayerMorality = morality
            };
            var options = (BrainOption)typeof(RobotBrainNew)
                .GetMethod("BuildOptions", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(brain, new object[] { snapshot });

            Assert.AreEqual(expectsAttack, options.HasFlag(BrainOption.CanAttack));
        } finally {
            Object.DestroyImmediate(robot);
        }
    }

    [Test]
    public void Memory_KeepsTheMoralityItSaw() {
        var state = new RobotMemoryStateNew();
        state.RememberPlayerMorality(-7f);

        Assert.IsTrue(state.Snapshot.HasPlayerMorality);
        Assert.AreEqual(-7f, state.Snapshot.PlayerMorality);
    }
}
