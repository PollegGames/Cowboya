using System.Linq;
using System.Reflection;
using CowBoya.Robots;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.U2D;

/// <summary>
/// The wheel kit of Cowboy_Player (PlayerWheelsPrefabBuilder): wheel speed ramp, prefab wiring, mounting and
/// removing the wheels, and a short physics run in a preview scene (2D physics stepped by hand, the puppet binder and the
/// wheel drive ticked by reflection since MonoBehaviours do not run there).
/// </summary>
public class PlayerWheelsTests {
    private const string PlayerPath = PlayerWheelsPrefabBuilder.PlayerPrefabPath;

    [Test]
    public void StepWheelSpeed_SpeedsUpWithAcceleration() {
        Assert.AreEqual(9f, RobotWheelDrive.StepWheelSpeed(0f, 360f, 900f, 1800f, 0.01f), 0.001f);
        Assert.AreEqual(-9f, RobotWheelDrive.StepWheelSpeed(0f, -360f, 900f, 1800f, 0.01f), 0.001f);
    }

    [Test]
    public void StepWheelSpeed_SlowsDownAndReversesWithDeceleration() {
        Assert.AreEqual(182f, RobotWheelDrive.StepWheelSpeed(200f, 0f, 900f, 1800f, 0.01f), 0.001f);
        Assert.AreEqual(182f, RobotWheelDrive.StepWheelSpeed(200f, -360f, 900f, 1800f, 0.01f), 0.001f);
        Assert.AreEqual(0f, RobotWheelDrive.StepWheelSpeed(5f, 0f, 900f, 1800f, 0.01f), 0.001f);
    }

    [Test]
    public void TargetBend_GrowsWithSpeedAndFollowsTheDirection() {
        Assert.AreEqual(0f, WheelKneeBend.TargetBend(0f, 3600f, 25f, 0.5f), 0.001f);
        Assert.AreEqual(12.5f, WheelKneeBend.TargetBend(900f, 3600f, 25f, 0.5f), 0.001f);
        Assert.AreEqual(25f, WheelKneeBend.TargetBend(3600f, 3600f, 25f, 0.5f), 0.001f);
        Assert.AreEqual(-25f, WheelKneeBend.TargetBend(-2000f, 3600f, 25f, 0.5f), 0.001f);
        Assert.AreEqual(0f, WheelKneeBend.TargetBend(500f, 0f, 25f, 0.5f), 0.001f);
    }

    [Test]
    public void Player_HasTwoMotorisedWheelsUnderTheFeet_Mounted() {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPath);
        Assert.IsNotNull(prefab, "Cowboy_Player not found");

        RobotWheelDrive drive = prefab.GetComponent<RobotWheelDrive>();
        Assert.IsNotNull(drive);
        Assert.AreEqual(2, drive.Wheels.Length);
        var locomotion = new SerializedObject(prefab.GetComponent<RobotLocomotionController>());
        Assert.AreEqual(drive, locomotion.FindProperty("wheelDrive").objectReferenceValue);

        foreach (WheelJoint2D joint in drive.Wheels) {
            Assert.IsNotNull(joint);
            StringAssert.EndsWith("Foot_Bone", joint.name, "the joint sits on a foot");
            Rigidbody2D wheel = joint.connectedBody;
            Assert.IsNotNull(wheel);
            var circle = wheel.GetComponent<CircleCollider2D>();
            Assert.IsNotNull(circle);
            Assert.Greater(circle.radius, 0.4f);
            Assert.AreEqual(joint.gameObject.layer, wheel.gameObject.layer);
            Collider2D foot = joint.GetComponent<Collider2D>();
            Assert.Less(circle.bounds.min.y, foot.bounds.min.y - 0.1f, "the wheel touches the ground before the foot");
            Assert.IsNotNull(wheel.GetComponentInChildren<SpriteRenderer>().sprite);
            float worldAxis = joint.suspension.angle + joint.transform.eulerAngles.z;
            Assert.AreEqual(0f, Mathf.DeltaAngle(worldAxis, 90f), 1f,
                "the suspension moves the wheel up and down only (a sideways axis lets the wheels drift apart)");
        }
    }

    [Test]
    public void Player_IsDrawnWithPlayerWWOnly_AndKeepsTheSkeleton() {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPath);
        Assert.IsNotNull(prefab);
        foreach (SpriteRenderer renderer in prefab.GetComponentsInChildren<SpriteRenderer>(true)) {
            if (renderer.sprite == null)
                continue;
            Assert.AreNotEqual(PlayerWheelsPrefabBuilder.CowboyDrawingPath, AssetDatabase.GetAssetPath(renderer.sprite), renderer.name);
        }

        foreach (var skin in prefab.GetComponentsInChildren<UnityEngine.U2D.Animation.SpriteSkin>(true)) {
            Sprite sprite = skin.GetComponent<SpriteRenderer>().sprite;
            Assert.AreEqual(PlayerWheelsPrefabBuilder.DrawingPath, AssetDatabase.GetAssetPath(sprite), skin.name);
            Assert.AreEqual(skin.boneTransforms.Length, sprite.GetBones().Length, skin.name + " keeps its bones");
        }
    }

    [Test]
    public void Player_StandsAndRollsBothWays() {
        Scene scene = EditorSceneManager.NewPreviewScene();
        try {
            var player = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPath), scene);
            RobotWheelDrive drive = player.GetComponent<RobotWheelDrive>();
            float groundTop = drive.Wheels.Min(j => j.connectedBody.GetComponent<Collider2D>().bounds.min.y) - 0.01f;
            var ground = new GameObject("Ground");
            SceneManager.MoveGameObjectToScene(ground, scene);
            ground.AddComponent<BoxCollider2D>().size = new Vector2(400f, 1f);
            ground.transform.position = new Vector3(0f, groundTop - 0.5f, 0f);

            Invoke(drive, "Awake");
            drive.SetWheelsOn(true); // As the Wheels cartridge does.
            Invoke(player.GetComponentInChildren<IgnoreCollision>(), "Start");
            WheelKneeBend knees = player.GetComponent<WheelKneeBend>();
            Assert.IsNotNull(knees);
            var kneesSo = new SerializedObject(knees);
            kneesSo.FindProperty("bendTime").floatValue = 0f; // Time.deltaTime does not follow the hand-made steps.
            kneesSo.ApplyModifiedPropertiesWithoutUndo();
            Invoke(knees, "Awake");
            Rigidbody2D body = new SerializedObject(player.GetComponent<PlayerMovementController>())
                .FindProperty("bodyReference").objectReferenceValue as Rigidbody2D;
            Transform head = body.transform.Find("Head_Bone");
            Transform hips = player.transform.Find("Cowboy_Puppet/Hips_Bone");
            Transform knee = hips.Find("RUpLeg_Bone/RFoot_Bone");
            float startHeadY = head.position.y;

            Run(scene, player, drive, 0f, 1f);
            float restX = body.position.x;
            float restKnee = knee.position.x - hips.position.x;
            Assert.AreEqual(startHeadY, head.position.y, 0.3f, "stands on its wheels");
            Assert.IsTrue(drive.IsGrounded());

            Run(scene, player, drive, 1f, 2f);
            Assert.Greater(body.position.x, restX + 2f, "rolls right");
            Assert.AreEqual(startHeadY, head.position.y, 0.3f, "stays upright while rolling");
            Assert.Greater(knee.position.x - hips.position.x, restKnee + 0.2f, "knees bend toward the right");

            Run(scene, player, drive, 0f, 3f);
            Assert.AreEqual(0f, body.linearVelocity.x, 0.5f, "brakes when released");
            Assert.AreEqual(restKnee, knee.position.x - hips.position.x, 0.1f, "legs straighten when stopped");
            float stopX = body.position.x;

            Run(scene, player, drive, -1f, 2f);
            Assert.Less(body.position.x, stopX - 2f, "rolls left");
            Assert.Less(knee.position.x - hips.position.x, restKnee - 0.2f, "knees bend toward the left");
        } finally {
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    [Test]
    public void SetWheelsOn_RemovesAndMountsTheWheels() {
        Scene scene = EditorSceneManager.NewPreviewScene();
        try {
            var player = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPath), scene);
            RobotWheelDrive drive = player.GetComponent<RobotWheelDrive>();
            Invoke(drive, "Awake");
            Assert.IsFalse(drive.WheelsOn, "the player walks until the Wheels cartridge is installed");
            foreach (WheelJoint2D joint in drive.Wheels)
                Assert.IsFalse(joint.connectedBody.gameObject.activeSelf, "no wheels before the cartridge");

            drive.SetWheelsOn(true);
            drive.SetWheelsOn(false);
            Assert.IsFalse(drive.WheelsOn);
            foreach (WheelJoint2D joint in drive.Wheels) {
                Assert.IsFalse(joint.enabled);
                Assert.IsFalse(joint.connectedBody.gameObject.activeSelf, "removed wheels are hidden");
            }

            // A joint restore turns every joint on: the removed wheels stay off.
            drive.Wheels[0].enabled = true;
            Invoke(drive, "FixedUpdate");
            Assert.IsFalse(drive.Wheels[0].enabled);

            drive.SetWheelsOn(true);
            foreach (WheelJoint2D joint in drive.Wheels) {
                Assert.IsTrue(joint.enabled);
                Assert.IsTrue(joint.connectedBody.gameObject.activeSelf);
                Vector2 axle = joint.transform.TransformPoint(joint.anchor);
                Assert.AreEqual(0f, Vector2.Distance(axle, joint.connectedBody.transform.position), 0.01f, "mounted back under its foot");
            }
        } finally {
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    [Test]
    public void WheelsCartridge_IsBakedFromItsDrawing_RoomOnlyHoldsTheSample() {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ModificationMachinePrefabBaker.WheelsCartridgePrefabPath);
        Assert.IsNotNull(prefab, "WheelsModification.prefab not baked");
        Assert.AreEqual(ModificationId.Wheels, prefab.GetComponent<ModificationCartridge>().Modification);
        Sprite sprite = prefab.GetComponentInChildren<SpriteRenderer>().sprite;
        Assert.AreEqual(ModificationMachinePrefabBaker.ArtFolder + "WheelsModification.png", AssetDatabase.GetAssetPath(sprite));

        GameObject sample = AssetDatabase.LoadAssetAtPath<GameObject>(ModificationMachinePrefabBaker.CartridgePrefabPath);
        Assert.AreEqual(sample.transform.localScale.x, prefab.transform.localScale.x, 0.001f, "same size as the Sample cartridge");
        Assert.AreEqual(ModificationId.Normal, sample.GetComponent<ModificationCartridge>().Modification,
            "the SampleModification cartridge is the Normal one: it takes the wheels off");

        GameObject room = AssetDatabase.LoadAssetAtPath<GameObject>(ModificationMachinePrefabBaker.RoomPath);
        var kinds = room.GetComponentsInChildren<ModificationCartridge>(true).Select(c => c.Modification).ToList();
        CollectionAssert.AreEqual(new[] { ModificationId.Normal }, kinds,
            "the room only holds the Sample cartridge: LaboratoryTestCubeSeeder adds Wheels and Boxing");
    }

    [Test]
    public void LabTestSeeder_PutsWheelsAndBoxingNextToTheSampleCartridge_Once() {
        Scene scene = EditorSceneManager.NewPreviewScene();
        var seederObject = new GameObject("Seeder");
        try {
            var room = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ModificationMachinePrefabBaker.RoomPath), scene);
            SceneManager.MoveGameObjectToScene(seederObject, scene);
            LaboratoryTestCubeSeeder seeder = seederObject.AddComponent<LaboratoryTestCubeSeeder>();
            ModificationCartridge sampleCartridge = room.GetComponentsInChildren<ModificationCartridge>(true)
                .Single(c => c.Modification == ModificationId.Normal);

            Assert.AreEqual(2, seeder.SpawnTestCartridgesNextTo(sampleCartridge));
            Assert.AreEqual(0, seeder.SpawnTestCartridgesNextTo(sampleCartridge), "already there");

            ModificationCartridge[] cartridges = room.GetComponentsInChildren<ModificationCartridge>(true);
            CollectionAssert.AreEquivalent(new[] { ModificationId.Normal, ModificationId.Wheels, ModificationId.Boxing },
                cartridges.Select(c => c.Modification).ToArray());
            Transform sample = sampleCartridge.transform;
            foreach (ModificationCartridge cartridge in cartridges) {
                Assert.AreEqual(sample.parent, cartridge.transform.parent, "in the same room");
                Assert.AreEqual(sample.localPosition.y, cartridge.transform.localPosition.y, 0.001f);
                Assert.AreEqual(sample.localPosition.z, cartridge.transform.localPosition.z, 0.001f, "on the same floor");
                Assert.LessOrEqual(cartridge.transform.localPosition.x, sample.localPosition.x, "left of the Sample cartridge");
            }
        } finally {
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    [Test]
    public void ApplyBody_WheelsMountsThem_NormalRemovesThem_SampleChangesNothing() {
        Scene scene = EditorSceneManager.NewPreviewScene();
        try {
            var player = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPath), scene);
            RobotWheelDrive drive = player.GetComponent<RobotWheelDrive>();
            Invoke(drive, "Awake");

            Assert.IsFalse(RobotModifications.ApplyBody(ModificationId.Normal, player), "already walking");
            Assert.IsTrue(RobotModifications.ApplyBody(ModificationId.Wheels, player));
            Assert.IsTrue(drive.WheelsOn);
            Assert.IsFalse(RobotModifications.ApplyBody(ModificationId.Wheels, player), "already on wheels");
            Assert.IsFalse(RobotModifications.ApplyBody(ModificationId.Sample, player));
            Assert.IsTrue(drive.WheelsOn, "the Sample cartridge keeps the wheels");
            Assert.IsTrue(RobotModifications.ApplyBody(ModificationId.Normal, player));
            Assert.IsFalse(drive.WheelsOn);
        } finally {
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    [Test]
    public void RunStats_RemembersTheBodyModifications_UntilTheRunIsReset() {
        var stats = ScriptableObject.CreateInstance<PlayerRunStats>();
        try {
            RobotModifications.Record(stats.BodyModifications, ModificationId.Wheels);
            RobotModifications.Record(stats.BodyModifications, ModificationId.Boxing);
            stats.BeginLevel();
            CollectionAssert.AreEquivalent(new[] { ModificationId.Wheels, ModificationId.Boxing }, stats.BodyModifications, "kept from one level to the next");
            stats.Reset();
            CollectionAssert.IsEmpty(stats.BodyModifications);
        } finally {
            Object.DestroyImmediate(stats);
        }
    }

    private static void Run(Scene scene, GameObject player, RobotWheelDrive drive, float input, float seconds) {
        Animator animator = player.GetComponentInChildren<Animator>();
        SimplePuppetBinder binder = player.GetComponent<SimplePuppetBinder>();
        WheelKneeBend knees = player.GetComponent<WheelKneeBend>();
        PhysicsScene2D physics = scene.GetPhysicsScene2D();
        float dt = Time.fixedDeltaTime;
        int steps = Mathf.RoundToInt(seconds / dt);
        for (int i = 0; i < steps; i++) {
            animator.Update(dt);
            if (knees != null)
                Invoke(knees, "LateUpdate");
            Invoke(binder, "LateUpdate");
            Invoke(binder, "FixedUpdate");
            drive.Drive(input);
            Invoke(drive, "FixedUpdate");
            physics.Simulate(dt);
        }
    }

    private static void Invoke(object target, string method) {
        target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
            .Invoke(target, null);
    }
}
