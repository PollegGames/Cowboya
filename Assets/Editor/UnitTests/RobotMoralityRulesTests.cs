using NUnit.Framework;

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
    public void Memory_KeepsTheMoralityItSaw() {
        var state = new RobotMemoryStateNew();
        state.RememberPlayerMorality(-7f);

        Assert.IsTrue(state.Snapshot.HasPlayerMorality);
        Assert.AreEqual(-7f, state.Snapshot.PlayerMorality);
    }
}
