using NUnit.Framework;
using UnityEngine;

public class RunContinueTests
{
    private GameObject host;
    private PlayerRunStats runStats;

    [SetUp]
    public void SetUp()
    {
        host = new GameObject("RunProgressManagerTest");
        runStats = ScriptableObject.CreateInstance<PlayerRunStats>();
    }

    [TearDown]
    public void TearDown()
    {
        Object.DestroyImmediate(host);
        Object.DestroyImmediate(runStats);
        RobotAllyRunRoster.Clear();
    }

    [TestCase(1, 2)]
    [TestCase(2, 3)]
    [TestCase(5, 6)]
    [TestCase(6, 6)]
    [TestCase(9, 6)]
    public void ResolveContinueLevel_AddsOneLevelUpToSix(int diedAt, int expected)
    {
        Assert.AreEqual(expected, RunProgressManager.ResolveContinueLevel(diedAt));
    }

    [Test]
    public void FindContinueStep_IsTheLaboratoryBeforeTheLevel()
    {
        RunProgressManager manager = host.AddComponent<RunProgressManager>();

        // Default itinerary: L1, Lab, L2, Lab, L3, Lab, Gen(4), then Lab/Gen alternating.
        Assert.AreEqual(1, manager.FindContinueStepForLevel(2));
        Assert.AreEqual(5, manager.FindContinueStepForLevel(4));
        Assert.AreEqual(9, manager.FindContinueStepForLevel(6));
    }

    [Test]
    public void RunStatsSnapshot_RoundTripsAndRefillsForNewLife()
    {
        runStats.Reset();
        runStats.MaxHealth = 100f;
        runStats.MaxHealthBonus = 20f;
        runStats.MaxEnergy = 80f;
        runStats.CurrentHealth = 0f;
        runStats.Morality = -7f;
        runStats.AddGears(4);
        runStats.BodyModifications.Add(ModificationId.Wheels);

        PlayerRunStatsSnapshot snapshot = runStats.CreateSnapshot();
        string json = JsonUtility.ToJson(snapshot);
        PlayerRunStats restored = ScriptableObject.CreateInstance<PlayerRunStats>();
        try
        {
            restored.Reset();
            restored.RestoreSnapshot(JsonUtility.FromJson<PlayerRunStatsSnapshot>(json));
            restored.RefillForNewLife();

            Assert.AreEqual(120f, restored.CurrentHealth);
            Assert.AreEqual(80f, restored.CurrentEnergy);
            Assert.AreEqual(-7f, restored.Morality);
            Assert.AreEqual(4, restored.Gears);
            CollectionAssert.AreEqual(new[] { ModificationId.Wheels }, restored.BodyModifications);
        }
        finally
        {
            Object.DestroyImmediate(restored);
        }
    }

    [Test]
    public void LaboratoryProgress_SurvivesJsonAndClosesVisitAfterDeath()
    {
        var progress = new LaboratoryProgress();
        progress.Reset();
        Assert.IsTrue(progress.TryBeginVisit(1));
        progress.TryStoreIncomingCube(LaboratoryCubeType.White, 2);

        Assert.IsTrue(progress.CloseVisitAfterPlayerDeath());
        Assert.IsFalse(progress.HasActiveVisit);

        var copy = new LaboratoryProgress();
        JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(progress), copy);
        Assert.AreEqual(2, copy.GetIncomingCubeCount(LaboratoryCubeType.White));
        Assert.IsTrue(copy.TryBeginVisit(3));
    }

    [Test]
    public void RunSaveData_ReadsVersionOneCheckpoints()
    {
        RunSaveData data = JsonUtility.FromJson<RunSaveData>(
            "{\"SaveVersion\":1,\"ReachedStepIndex\":2,\"ReachedLevelIndex\":2}");

        Assert.IsTrue(data.IsValid());
        Assert.IsFalse(data.HasRunSnapshot);
    }
}
