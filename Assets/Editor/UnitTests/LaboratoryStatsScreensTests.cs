using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public class LaboratoryStatsScreensTests {
    private readonly List<Object> created = new List<Object>();

    [TearDown]
    public void TearDown() {
        foreach (Object item in created) {
            if (item != null) {
                Object.DestroyImmediate(item);
            }
        }

        created.Clear();
    }

    [Test]
    public void RunStats_CountsSavedKilledAndBossesSeparately() {
        PlayerRunStats stats = NewStats();

        stats.RecordRobotSaved();
        stats.RecordRobotSaved();
        stats.RecordRobotKilled(false);
        stats.RecordRobotKilled(true);

        Assert.AreEqual(2, stats.RobotsSaved);
        Assert.AreEqual(1, stats.RobotsKilled);
        Assert.AreEqual(1, stats.BossesKilled);

        stats.Reset();
        Assert.AreEqual(0, stats.RobotsSaved + stats.RobotsKilled + stats.BossesKilled);
    }

    [Test]
    public void GetValue_AddsUpgradeBonusesAndRounds() {
        PlayerRunStats stats = NewStats();
        stats.MaxHealth = 100f;
        stats.MaxHealthBonus = 10f;
        stats.MaxEnergy = 100f;
        stats.MaxEnergyBonus = 20f;
        stats.EnergyRechargeRate = 4.6f;
        stats.EnergyRechargeBonus = 5f;
        stats.AttackDamage = 5;
        stats.AttackDamageBonus = 5;
        stats.Morality = -3.4f;

        Assert.AreEqual(110, LaboratoryStatsScreens.GetValue(stats, LaboratoryScreenStat.MaxHealth));
        Assert.AreEqual(120, LaboratoryStatsScreens.GetValue(stats, LaboratoryScreenStat.MaxEnergy));
        Assert.AreEqual(10, LaboratoryStatsScreens.GetValue(stats, LaboratoryScreenStat.EnergyRecharge));
        Assert.AreEqual(10, LaboratoryStatsScreens.GetValue(stats, LaboratoryScreenStat.AttackDamage));
        Assert.AreEqual(-3, LaboratoryStatsScreens.GetValue(stats, LaboratoryScreenStat.Morality));
        Assert.AreEqual(0, LaboratoryStatsScreens.GetValue(null, LaboratoryScreenStat.MaxHealth));
    }

    [Test]
    public void NumberDisplay_ShowsThreeDigitsAndMinusSign() {
        GameObject go = new GameObject("Number");
        created.Add(go);
        ScreenNumberDisplay display = go.AddComponent<ScreenNumberDisplay>();

        display.SetValue(110);
        Assert.AreEqual(3, display.VisibleDigitCount);
        Assert.IsFalse(display.IsNegativeShown);

        display.SetValue(-7);
        Assert.AreEqual(1, display.VisibleDigitCount);
        Assert.IsTrue(display.IsNegativeShown);

        display.SetValue(5000);
        Assert.AreEqual(ScreenNumberDisplay.MaxValue, display.Value);
    }

    [Test]
    public void StatsScreensPrefab_HasOneGluedCounterPerStat() {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(StatsScreensPrefabBaker.PrefabPath);
        Assert.IsNotNull(prefab);
        LaboratoryStatsScreens wall = prefab.GetComponent<LaboratoryStatsScreens>();
        Assert.IsNotNull(wall, "Run Cowboya/Laboratory/Bake Stats Screens.");

        var stats = new HashSet<LaboratoryScreenStat>();
        foreach (LaboratoryStatsScreens.StatScreen screen in wall.Screens) {
            Assert.IsNotNull(screen.Display, $"{screen.Stat} has no display.");
            Assert.IsNotNull(screen.Display.GetComponent<WarpSurfaceFollower>(), $"{screen.Stat} is not glued to the wall.");
            stats.Add(screen.Stat);
        }

        Assert.AreEqual(System.Enum.GetValues(typeof(LaboratoryScreenStat)).Length, stats.Count);
    }

    private PlayerRunStats NewStats() {
        PlayerRunStats stats = ScriptableObject.CreateInstance<PlayerRunStats>();
        created.Add(stats);
        return stats;
    }
}
