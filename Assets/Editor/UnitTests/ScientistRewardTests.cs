using NUnit.Framework;
using UnityEngine;

public class ScientistRewardTests {
    [Test]
    public void FirstGift_Is60White30Colored10Cartridge() {
        ScientistRewardOdds.GetChances(0, true, out float white, out float colored, out float cartridge);

        Assert.AreEqual(0.6f, white, 1e-5f);
        Assert.AreEqual(0.3f, colored, 1e-5f);
        Assert.AreEqual(0.1f, cartridge, 1e-5f);
    }

    [Test]
    public void RepeatedGifts_LowerTheBestChances() {
        ScientistRewardOdds.GetChances(0, true, out _, out float firstColored, out float firstCartridge);
        ScientistRewardOdds.GetChances(5, true, out float laterWhite, out float laterColored, out float laterCartridge);

        Assert.Less(laterColored, firstColored);
        Assert.Less(laterCartridge, firstCartridge);
        Assert.AreEqual(1f, laterWhite + laterColored + laterCartridge, 1e-5f);
    }

    [Test]
    public void NoCartridgeLeft_GivesNoCartridge() {
        Assert.AreEqual(ScientistRewardKind.ColoredCube, ScientistRewardOdds.Pick(0, false, 0.99f));
        Assert.AreEqual(ScientistRewardKind.Cartridge, ScientistRewardOdds.Pick(0, true, 0.99f));
        Assert.AreEqual(ScientistRewardKind.WhiteCube, ScientistRewardOdds.Pick(0, true, 0.1f));
    }

    [Test]
    public void CartridgeReward_IsHeldNextVisitAndOwnedOnceTaken() {
        var progress = new LaboratoryProgress();
        progress.Reset();
        progress.RewardRoll = () => 0.99f;

        Assert.IsTrue(progress.TryBeginVisit(1));
        Assert.IsTrue(progress.TryAcceptJunk(JunkVariant.Junk1));
        Assert.IsTrue(progress.TryFinalizeVisit(out LaboratoryVisitOutcome outcome));
        Assert.AreEqual(LaboratoryVisitOutcome.BonusRewardScheduled, outcome);
        Assert.AreEqual(ScientistRewardKind.Cartridge, progress.PendingBonusRewardKind);
        Assert.AreEqual(1, progress.GetMissingCartridges().Count, "A promised cartridge is no longer placed in levels.");

        Assert.IsTrue(progress.TryBeginVisit(3));
        Assert.AreEqual(ScientistRewardKind.Cartridge, progress.AvailableBonusRewardKind);
        Assert.IsTrue(progress.TryClaimAvailableBonusReward());
        Assert.AreEqual(1, progress.GetOwnedCartridges().Length);
        Assert.AreEqual(1, progress.ScientistGiftCount);
    }

    [Test]
    public void ColoredReward_JoinsTheFreeCubes() {
        var progress = new LaboratoryProgress();
        progress.Reset();
        progress.RewardRoll = () => 0.7f; // colored, then the fourth color

        progress.TryBeginVisit(1);
        progress.TryAcceptJunk(JunkVariant.Junk2);
        progress.TryFinalizeVisit();
        progress.TryBeginVisit(3);

        Assert.AreEqual(ScientistRewardKind.ColoredCube, progress.AvailableBonusRewardKind);
        Assert.IsTrue(progress.TryClaimAvailableBonusReward());
        Assert.AreEqual(1, progress.GetLaboratoryFreeCubeCount(LaboratoryCubeType.EnergyRecharge));
    }

    [Test]
    public void CollectedJunk_ArrivesAtTheNextVisitAndGivingItUsesItUp() {
        var progress = new LaboratoryProgress();
        progress.Reset();
        progress.RewardRoll = () => 0f;

        Assert.IsTrue(progress.TryStoreIncomingJunk(JunkVariant.Junk4));
        Assert.AreEqual(0, progress.GetStoredJunkCount(JunkVariant.Junk4));
        progress.TryBeginVisit(1);
        Assert.AreEqual(1, progress.GetStoredJunkCount(JunkVariant.Junk4));

        progress.TryAcceptJunk(JunkVariant.Junk4);
        Assert.AreEqual(0, progress.GetStoredJunkCount(JunkVariant.Junk4));
    }

    [Test]
    public void OwnedCartridges_SurviveJsonAndResetOnNewRun() {
        var progress = new LaboratoryProgress();
        progress.Reset();
        Assert.IsTrue(progress.TryAddOwnedCartridge(ModificationId.Wheels));
        Assert.IsFalse(progress.TryAddOwnedCartridge(ModificationId.Wheels));
        Assert.IsFalse(progress.TryAddOwnedCartridge(ModificationId.Normal));

        var copy = new LaboratoryProgress();
        JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(progress), copy);
        Assert.IsTrue(copy.OwnsCartridge(ModificationId.Wheels));
        CollectionAssert.AreEqual(new[] { ModificationId.Boxing }, copy.GetMissingCartridges());

        copy.Reset();
        Assert.IsFalse(copy.OwnsCartridge(ModificationId.Wheels));
        Assert.AreEqual(0, copy.ScientistGiftCount);
    }

    [Test]
    public void CandidateRooms_AreSpawningSecurityAndBoss() {
        var go = new GameObject("room");
        try {
            RoomProperties properties = go.AddComponent<RoomProperties>();
            properties.poiType = POIType.Security;
            Assert.IsTrue(LevelCartridgePlacer.IsCandidateRoom(properties));
            properties.poiType = POIType.Spawning;
            Assert.IsTrue(LevelCartridgePlacer.IsCandidateRoom(properties));
            properties.poiType = POIType.None;
            properties.usageType = UsageType.End;
            Assert.IsTrue(LevelCartridgePlacer.IsCandidateRoom(properties));
            properties.usageType = UsageType.Work;
            Assert.IsFalse(LevelCartridgePlacer.IsCandidateRoom(properties));
        }
        finally {
            Object.DestroyImmediate(go);
        }
    }
}
