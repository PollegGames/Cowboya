using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public class LaboratoryFallNetTests {
    private readonly List<GameObject> createdObjects = new List<GameObject>();

    [TearDown]
    public void TearDown() {
        for (int i = createdObjects.Count - 1; i >= 0; i--) {
            if (createdObjects[i] != null) {
                Object.DestroyImmediate(createdObjects[i]);
            }
        }

        createdObjects.Clear();
    }

    [Test]
    public void FallenCube_RespawnsAtChuteWithoutDuplicateOrProgressChange() {
        LaboratoryProgress progress = new LaboratoryProgress();
        Assert.IsTrue(progress.TryStoreIncomingCube(LaboratoryCubeType.White));
        Assert.IsTrue(progress.TryBeginVisit(3));
        int[] freeCountsBefore = progress.GetLaboratoryFreeCubeSnapshot();

        Transform origin = CreateObject("Drop origin").transform;
        origin.position = new Vector3(10f, 4f, 0f);
        Transform output = CreateObject("Spawned cubes").transform;
        LaboratoryCollectedCubeSpawner spawner = CreateSpawner("Spawner", origin, output, CreateCube("White"), 3f, 0.125f);

        Assert.IsTrue(spawner.InitializeForVisit(progress, 3));
        Assert.IsTrue(InvokeTrySpawnNextCube(spawner));
        CubePickup cube = output.GetComponentInChildren<CubePickup>();
        Assert.IsNotNull(cube);
        int cubesInSceneBefore = CountCubesInScene();

        Rigidbody2D body = cube.GetComponent<Rigidbody2D>();
        cube.transform.position = new Vector3(40f, -100f, 0.125f);
        body.position = cube.transform.position;
        body.linearVelocity = new Vector2(3f, -40f);
        body.angularVelocity = 90f;
        LaboratoryFallNet net = CreateNet(new Vector2(0f, -80f), new Vector2(600f, 40f));

        Assert.IsTrue(net.TryCatch(cube));

        Assert.IsTrue(cube != null, "The same cube object must survive the respawn.");
        Assert.AreEqual(new Vector3(10f, 7f, 0.125f), cube.transform.position);
        Assert.AreEqual(Vector2.zero, body.linearVelocity);
        Assert.AreEqual(0f, body.angularVelocity);
        Assert.AreEqual(RigidbodyType2D.Dynamic, body.bodyType);
        Assert.AreEqual(1, output.childCount);
        Assert.AreEqual(cubesInSceneBefore, CountCubesInScene(), "No cube may be created or destroyed.");
        Assert.AreEqual(1, net.RespawnedCubeCount);

        // The chute does not drop a replacement and the laboratory counts are untouched.
        Assert.IsFalse(InvokeTrySpawnNextCube(spawner));
        Assert.AreEqual(1L, spawner.SpawnedCubeCount);
        Assert.AreEqual(0L, spawner.RemainingCubeCount);
        CollectionAssert.AreEqual(freeCountsBefore, progress.GetLaboratoryFreeCubeSnapshot());
    }

    [Test]
    public void CatchCubesBelowNet_OnlyCatchesLooseCubesBelowTheNet() {
        Transform origin = CreateObject("Drop origin").transform;
        origin.position = new Vector3(0f, 2f, 0f);
        CreateSpawner("Spawner", origin, null, null, 0f, 0.01f);

        CubePickup fallen = CreateLooseCube("Fallen", new Vector3(5f, -90f, 0f));
        CubePickup inRoom = CreateLooseCube("InRoom", new Vector3(5f, 1f, 0f));
        CubePickup held = CreateLooseCube("Held", new Vector3(6f, -95f, 0f));
        held.GetComponent<TargetJoint2D>().enabled = true;
        LaboratoryFallNet net = CreateNet(new Vector2(0f, -80f), new Vector2(600f, 40f));
        Assert.AreEqual(-60f, net.TopY, 1e-4f);

        Assert.AreEqual(1, net.CatchCubesBelowNet());

        Assert.AreEqual(new Vector3(0f, 2f, 0.01f), fallen.transform.position);
        Assert.AreEqual(new Vector3(5f, 1f, 0f), inRoom.transform.position);
        Assert.AreEqual(new Vector3(6f, -95f, 0f), held.transform.position, "A held cube is left to its holder.");
    }

    [Test]
    public void ColoredCube_GoesBackToColorRoomChute_WhiteCubeToSpawnRoomChute() {
        Transform spawnRoomOrigin = CreateObject("Spawn room origin").transform;
        spawnRoomOrigin.position = new Vector3(0f, 0f, 0f);
        Transform colorRoomOrigin = CreateObject("Color room origin").transform;
        colorRoomOrigin.position = new Vector3(90f, 7f, 0f);
        CreateSpawner("Spawn room chute", spawnRoomOrigin, null, null, 0f, 0.01f);
        LaboratoryCollectedCubeSpawner colorChute = CreateSpawner("Color room chute", colorRoomOrigin, null, null, 0f, 0.01f);
        colorChute.SetRole(LaboratoryCubeSpawnerRole.ColorRoom);

        CubePickup colored = CreateLooseCube("Health cube", new Vector3(50f, -100f, 0f));
        CubeUpgrade upgrade = colored.gameObject.AddComponent<CubeUpgrade>();
        SerializedObject serializedUpgrade = new SerializedObject(upgrade);
        serializedUpgrade.FindProperty("upgradeType").enumValueIndex = (int)CubeUpgradeType.MaxHealth;
        serializedUpgrade.ApplyModifiedPropertiesWithoutUndo();
        CubePickup white = CreateLooseCube("White cube", new Vector3(60f, -100f, 0f));
        LaboratoryFallNet net = CreateNet(new Vector2(0f, -80f), new Vector2(600f, 40f));

        Assert.IsTrue(LaboratoryCollectedCubeSpawner.TryResolveCubeType(colored, out LaboratoryCubeType coloredType));
        Assert.AreEqual(LaboratoryCubeType.MaxHealth, coloredType);
        Assert.IsTrue(net.TryCatch(colored));
        Assert.IsTrue(net.TryCatch(white));

        Assert.AreEqual(new Vector3(90f, 7f, 0.01f), colored.transform.position);
        Assert.AreEqual(new Vector3(0f, 0f, 0.01f), white.transform.position);
    }

    [Test]
    public void TryCatch_WithoutActiveChute_LeavesCubeAndWarnsOnce() {
        CubePickup cube = CreateLooseCube("Lost", new Vector3(0f, -100f, 0f));
        LaboratoryFallNet net = CreateNet(new Vector2(0f, -80f), new Vector2(600f, 40f));

        LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("no cube chute is active"));
        Assert.IsFalse(net.TryCatch(cube));
        Assert.IsFalse(net.TryCatch(cube));

        Assert.AreEqual(new Vector3(0f, -100f, 0f), cube.transform.position);
        Assert.AreEqual(0, net.RespawnedCubeCount);
    }

    [Test]
    public void LaboratoryScene_HasTriggerNetBelowEveryRoom() {
        const string ScenePath = "Assets/Scenes/Level_Laboratory.unity";
        Scene scene = SceneManager.GetSceneByPath(ScenePath);
        bool sceneWasAlreadyLoaded = scene.IsValid() && scene.isLoaded;
        if (!sceneWasAlreadyLoaded) {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
        }

        try {
            LaboratoryFallNet net = null;
            Transform safePerimeter = null;
            foreach (GameObject root in scene.GetRootGameObjects()) {
                if (net == null) {
                    net = root.GetComponentInChildren<LaboratoryFallNet>(true);
                }

                if (root.name == "Safe perimeter") {
                    safePerimeter = root.transform;
                }
            }

            Assert.IsNotNull(net, "Level_Laboratory needs a LaboratoryFallNet.");
            BoxCollider2D area = net.GetComponent<BoxCollider2D>();
            Assert.IsNotNull(area);
            Assert.IsTrue(area.isTrigger);
            float topY = net.TopY;

            foreach (GameObject root in scene.GetRootGameObjects()) {
                if (root.transform == safePerimeter || root == net.gameObject) {
                    continue;
                }

                foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true)) {
                    Assert.Greater(
                        renderer.bounds.min.y,
                        topY,
                        $"'{renderer.name}' under '{root.name}' reaches into the fall net.");
                }

                foreach (LaboratoryCollectedCubeSpawner chute in root.GetComponentsInChildren<LaboratoryCollectedCubeSpawner>(true)) {
                    Assert.Greater(chute.transform.position.y, topY);
                }
            }

            if (safePerimeter != null) {
                Assert.Greater(topY, safePerimeter.position.y, "The net must catch cubes before the safety floor.");
            }
        }
        finally {
            if (!sceneWasAlreadyLoaded && scene.IsValid() && scene.isLoaded) {
                EditorSceneManager.CloseScene(scene, removeScene: true);
            }
        }
    }

    private LaboratoryCollectedCubeSpawner CreateSpawner(
        string objectName,
        Transform origin,
        Transform output,
        CubePickup whitePrefab,
        float height,
        float depth) {
        LaboratoryCollectedCubeSpawner spawner = CreateObject(objectName).AddComponent<LaboratoryCollectedCubeSpawner>();
        spawner.enabled = false;
        spawner.Configure(origin, output, whitePrefab, null, null, null, null, 0f, height, 0f, depth);
        return spawner;
    }

    private LaboratoryFallNet CreateNet(Vector2 position, Vector2 size) {
        GameObject netObject = CreateObject("Fall net");
        netObject.transform.position = position;
        // Adding the net in the editor runs its Reset (default size), so size the box afterwards.
        LaboratoryFallNet net = netObject.AddComponent<LaboratoryFallNet>();
        BoxCollider2D box = netObject.GetComponent<BoxCollider2D>();
        box.isTrigger = true;
        box.size = size;
        return net;
    }

    private CubePickup CreateCube(string objectName) {
        GameObject cubeObject = CreateObject(objectName);
        cubeObject.transform.position = new Vector3(0f, 50f, 0f);
        cubeObject.AddComponent<BoxCollider2D>();
        CubePickup cube = cubeObject.AddComponent<CubePickup>();
        Rigidbody2D body = cube.GetComponent<Rigidbody2D>();
        body.bodyType = RigidbodyType2D.Kinematic;
        body.simulated = false;
        cube.GetComponent<TargetJoint2D>().enabled = true;
        return cube;
    }

    private CubePickup CreateLooseCube(string objectName, Vector3 position) {
        GameObject cubeObject = CreateObject(objectName);
        cubeObject.transform.position = position;
        cubeObject.AddComponent<BoxCollider2D>();
        CubePickup cube = cubeObject.AddComponent<CubePickup>();
        Rigidbody2D body = cube.GetComponent<Rigidbody2D>();
        body.bodyType = RigidbodyType2D.Dynamic;
        body.simulated = true;
        cube.GetComponent<TargetJoint2D>().enabled = false;
        return cube;
    }

    private GameObject CreateObject(string objectName) {
        GameObject created = new GameObject(objectName);
        createdObjects.Add(created);
        return created;
    }

    private static int CountCubesInScene() {
        return Object.FindObjectsByType<CubePickup>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
    }

    private static bool InvokeTrySpawnNextCube(LaboratoryCollectedCubeSpawner spawner) {
        MethodInfo method = typeof(LaboratoryCollectedCubeSpawner).GetMethod(
            "TrySpawnNextCube",
            BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(method);
        return (bool)method.Invoke(spawner, null);
    }
}
