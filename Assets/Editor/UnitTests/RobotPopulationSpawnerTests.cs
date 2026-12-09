using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// The level's <see cref="EnemiesSpawner"/> owns the <see cref="RobotPopulation"/> and its spawns go through it.
/// </summary>
public class RobotPopulationSpawnerTests {
    private readonly List<Object> created = new List<Object>();
    private EnemiesSpawner spawner;

    [SetUp]
    public void SetUp() {
        GameObject spawnerObject = Track(new GameObject("Spawner"));
        spawner = spawnerObject.AddComponent<EnemiesSpawner>();
        GameObject workerTemplate = Track(new GameObject("Worker template"));
        workerTemplate.AddComponent<RobotMemoryNew>();
        workerTemplate.AddComponent<RobotHeartNew>();
        workerTemplate.AddComponent<RobotStateController>();
        typeof(EnemiesSpawner)
            .GetField("workerPrefab", BindingFlags.NonPublic | BindingFlags.Instance)
            .SetValue(spawner, workerTemplate);
    }

    [TearDown]
    public void TearDown() {
        if (spawner != null && spawner.Population != null)
            RobotPopulation.ClearCurrent(spawner.Population);
        foreach (Object item in created) {
            if (item != null)
                Object.DestroyImmediate(item);
        }

        created.Clear();
    }

    [Test]
    public void Initialize_MakesTheSpawnerPopulationTheLevelPopulation() {
        Assert.IsNull(spawner.Population);

        spawner.Initialize(null, null, null, null, null, null, null, null);

        Assert.IsNotNull(spawner.Population);
        Assert.AreSame(spawner.Population, RobotPopulation.Current);
    }

    [Test]
    public void SpawnAlly_GoesThroughThePopulationAsAnAlly() {
        spawner.Initialize(null, null, null, null, null, null, null, null);

        GameObject ally = Track(spawner.SpawnAlly(RobotRole.Worker, new Vector3(3f, 0f, 0f)));

        Assert.IsNotNull(ally);
        Assert.IsTrue(spawner.Population.TryGetEntry(ally, out RobotPopulation.Entry entry));
        Assert.AreEqual(RobotSide.Ally, entry.Side);
        Assert.AreEqual(RobotRole.Worker, entry.Role);
        Assert.AreEqual(RobotSpawnReason.AllyRestored, entry.SpawnReason);
        Assert.AreEqual(1, spawner.Population.CountOf(RobotSide.Ally));
    }

    [Test]
    public void SpawnAlly_WithoutPopulation_StillBuildsTheRobot() {
        GameObject ally = Track(spawner.SpawnAlly(RobotRole.Worker, Vector3.zero));

        Assert.IsNotNull(ally);
        Assert.IsNull(spawner.Population);
    }

    private GameObject Track(GameObject gameObject) {
        if (gameObject != null)
            created.Add(gameObject);
        return gameObject;
    }
}
