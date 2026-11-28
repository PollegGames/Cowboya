using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public class WhiteCubeMachineTests {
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

    // ---- Screens ----

    [Test]
    public void Build_CreatesCountersPreviewStatusAndGlow() {
        WhiteCubeMachine machine = CreateMachine();

        Assert.IsTrue(machine.TryBuild());

        Assert.IsNotNull(machine.DepositedCounter);
        Assert.IsNotNull(machine.RequiredCounter);
        Assert.IsNotNull(machine.RemainingCounter);
        Assert.IsNotNull(machine.PreviewRenderer);
        Assert.IsNotNull(machine.StatusRenderer);
        Assert.IsNotNull(machine.GlowRenderer, "Resources/Menu/Screen/CollectingCubeWhite is the collect glow.");
        Assert.IsNotNull(machine.DepositedCounter.GetComponent<WarpSurfaceFollower>(), "Screens follow the room warp.");
    }

    [Test]
    public void Screens_ShowStoredNeededAndLeftCubesWithColorRoomPreview() {
        WhiteCubeMachine machine = CreateMachine();
        LaboratoryProgress progress = VisitedProgressWithWhiteCubes(3);
        Assert.IsTrue(machine.TryBuild());
        machine.UseProgress(progress);

        Assert.AreEqual(0, machine.DepositedCounter.Value);
        Assert.AreEqual(1, machine.RequiredCounter.Value);
        Assert.AreEqual(3, machine.RemainingCounter.Value);
        Assert.IsTrue(machine.TryGetPreviewRoom(out LaboratoryRoomId room));
        Assert.AreEqual(LaboratoryRoomId.ColorCubes, room);
        Assert.IsNotNull(machine.PreviewRenderer.sprite);
        Assert.IsFalse(machine.StatusRenderer.enabled, "No check before the goal is reached.");

        Assert.IsTrue(progress.TryDepositWhiteCube());
        machine.RefreshScreens();

        Assert.AreEqual(1, machine.DepositedCounter.Value);
        Assert.AreEqual(2, machine.RemainingCounter.Value);
        Assert.IsTrue(machine.StatusRenderer.enabled, "Green check once the room is paid.");
    }

    [Test]
    public void Screens_PreviewTheStatsRoomOnceTheColorRoomIsUnlocked() {
        WhiteCubeMachine machine = CreateMachine();
        LaboratoryProgress progress = VisitedProgressWithWhiteCubes(0);
        progress.TryFinalizeVisit();
        progress.ForceUnlockRoomForTesting(LaboratoryRoomId.ColorCubes);
        Assert.IsTrue(progress.TryBeginVisit(2));
        Assert.IsTrue(machine.TryBuild());
        machine.UseProgress(progress);

        Assert.IsTrue(machine.TryGetPreviewRoom(out LaboratoryRoomId room));
        Assert.AreEqual(LaboratoryRoomId.Stats, room);
        Assert.AreEqual(2, machine.RequiredCounter.Value);
        Assert.IsNotNull(machine.PreviewRenderer.sprite);
    }

    [Test]
    public void Screens_ShowTheLockedIconOnTheFirstVisit() {
        WhiteCubeMachine machine = CreateMachine();
        var progress = new LaboratoryProgress();
        Assert.IsTrue(progress.TryBeginVisit(1));
        Assert.IsTrue(machine.TryBuild());
        machine.UseProgress(progress);

        Assert.IsFalse(progress.HasVisitedLaboratory);
        Assert.IsTrue(machine.StatusRenderer.enabled, "Red cross: the machine works from the second visit.");
        Assert.AreNotEqual(0f, machine.StatusRenderer.color.a);
    }

    [Test]
    public void Glow_FadesOutWhenNothingIsAbsorbed() {
        WhiteCubeMachine machine = CreateMachine();
        Assert.IsTrue(machine.TryBuild());

        machine.UpdateGlow(10f);

        Assert.AreEqual(0f, machine.GlowAlpha);
        Assert.IsFalse(machine.GlowRenderer.enabled);
    }

    // ---- Test seeder ----

    [Test]
    public void Seeder_AddsWhiteCubesAndMakesTheWhiteMachineWork() {
        var go = new GameObject("LabTestCubeSeeder");
        created.Add(go);
        LaboratoryTestCubeSeeder seeder = go.AddComponent<LaboratoryTestCubeSeeder>();
        var progress = new LaboratoryProgress();

        Assert.IsTrue(seeder.Seed(progress));
        Assert.IsTrue(progress.TryBeginVisit(1));

        Assert.AreEqual(3, progress.GetLaboratoryFreeCubeCount(LaboratoryCubeType.White));
        Assert.IsTrue(progress.HasVisitedLaboratory);
        Assert.IsTrue(progress.TryDepositWhiteCube(), "The white-cube machine works on the first test visit.");
    }

    [Test]
    public void Seeder_CanUnlockTheStatsRoom() {
        var go = new GameObject("LabTestCubeSeeder");
        created.Add(go);
        LaboratoryTestCubeSeeder seeder = go.AddComponent<LaboratoryTestCubeSeeder>();
        seeder.Configure(colorRoom: false, statsRoom: true, visited: true, cubesPerColor: 0, white: 0);
        var progress = new LaboratoryProgress();

        Assert.IsTrue(seeder.Seed(progress));

        Assert.IsTrue(progress.IsRoomUnlocked(LaboratoryRoomId.ColorCubes));
        Assert.IsTrue(progress.IsRoomUnlocked(LaboratoryRoomId.Stats));
        Assert.IsFalse(progress.IsRoomUnlocked(LaboratoryRoomId.Upgrades));
        Assert.IsTrue(progress.TryGetNextRoomToUnlock(out LaboratoryRoomId next, out _));
        Assert.AreEqual(LaboratoryRoomId.Upgrades, next);
    }

    // ---- Helpers ----

    private static LaboratoryProgress VisitedProgressWithWhiteCubes(int whiteCubes) {
        var progress = new LaboratoryProgress();
        progress.ForceVisitedForTesting();
        if (whiteCubes > 0) {
            Assert.IsTrue(progress.TryStoreIncomingCube(LaboratoryCubeType.White, whiteCubes));
        }

        Assert.IsTrue(progress.TryBeginVisit(1));
        return progress;
    }

    /// <summary>Machine body: a 23.6 x 16.4 quad showing the whole room canvas (UV 0..1).</summary>
    private WhiteCubeMachine CreateMachine() {
        var body = new GameObject("MachineBuilder");
        created.Add(body);

        var mesh = new Mesh {
            vertices = new[] {
                new Vector3(-11.8f, -8.2f, 0f), new Vector3(11.8f, -8.2f, 0f),
                new Vector3(11.8f, 8.2f, 0f), new Vector3(-11.8f, 8.2f, 0f)
            },
            uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) },
            triangles = new[] { 0, 2, 1, 0, 3, 2 }
        };
        created.Add(mesh);
        body.AddComponent<MeshFilter>().sharedMesh = mesh;

        var material = new Material(Shader.Find("Sprites/Default"));
        created.Add(material);
        body.AddComponent<MeshRenderer>().sharedMaterial = material;

        return body.AddComponent<WhiteCubeMachine>();
    }
}
