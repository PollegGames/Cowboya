using NUnit.Framework;
using UnityEngine;

public class SandboxLaboratoryTests
{
    private GameObject host;

    [SetUp]
    public void SetUp()
    {
        host = new GameObject("RunProgressManagerTest");
    }

    [TearDown]
    public void TearDown()
    {
        Object.DestroyImmediate(host);
    }

    [Test]
    public void PrepareSandboxLaboratory_IsALaboratoryStepOutsideTheRun()
    {
        RunProgressManager manager = host.AddComponent<RunProgressManager>();

        manager.PrepareSandboxLaboratory();

        Assert.IsTrue(manager.IsSandboxRun);
        Assert.IsTrue(manager.IsSandboxLaboratory);
        Assert.AreEqual(RunStepKind.Laboratory, manager.CurrentStepKind);
        Assert.AreEqual(SceneSetupMode.Laboratory, manager.GetSetupModeForActiveScene(SceneSetupMode.StaticLevel));

        // The laboratory scene must not take the context of a laboratory step of the normal run.
        manager.EnsureRunContextForActiveScene("Level_Laboratory");
        Assert.AreEqual(-1, manager.CurrentRunStepIndex);
        Assert.IsTrue(manager.IsSandboxLaboratory);
    }

    [Test]
    public void PrepareSandboxLaboratory_UnlocksEveryRoomAndSkipsTheFirstVisit()
    {
        RunProgressManager manager = host.AddComponent<RunProgressManager>();

        manager.PrepareSandboxLaboratory();

        LaboratoryProgress progress = manager.LaboratoryProgress;
        Assert.IsTrue(progress.AllRoomsUnlocked);
        Assert.IsTrue(progress.IsRoomUnlocked(LaboratoryRoomId.ColorCubes));
        Assert.IsTrue(progress.IsRoomUnlocked(LaboratoryRoomId.Stats));
        Assert.IsTrue(progress.IsRoomUnlocked(LaboratoryRoomId.Upgrades));
        Assert.IsTrue(progress.HasVisitedLaboratory);
        Assert.IsFalse(progress.HasActiveVisit);
    }

    [Test]
    public void PrepareSandboxLaboratory_StartsFromScratchEachLaunch()
    {
        RunProgressManager manager = host.AddComponent<RunProgressManager>();

        manager.PrepareSandboxLaboratory();
        string firstLaunch = JsonUtility.ToJson(manager.LaboratoryProgress);

        // A launch where the player owned a cartridge and played a visit.
        manager.LaboratoryProgress.TryAddOwnedCartridge(ModificationId.Wheels);
        manager.LaboratoryProgress.TryBeginVisit(0);

        manager.PrepareSandboxLaboratory();

        Assert.AreEqual(firstLaunch, JsonUtility.ToJson(manager.LaboratoryProgress));
        Assert.IsFalse(manager.LaboratoryProgress.OwnsCartridge(ModificationId.Wheels));
    }
}
