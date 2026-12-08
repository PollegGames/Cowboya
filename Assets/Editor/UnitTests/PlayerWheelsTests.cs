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
/// The rolling player (Cowboy_Player_Wheels, built by PlayerWheelsPrefabBuilder): wheel speed ramp, prefab
/// wiring, and a short physics run in a preview scene (2D physics stepped by hand, the puppet binder and the
/// wheel drive ticked by reflection since MonoBehaviours do not run there).
/// </summary>
public class PlayerWheelsTests {
    private const string VariantPath = PlayerWheelsPrefabBuilder.VariantPath;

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
    public void Variant_IsCowboyPlayerWithTwoMotorisedWheelsUnderTheFeet() {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(VariantPath);
        Assert.IsNotNull(prefab, "Run Tools/CowBoya/Player Wheels/2. Build Cowboy_Player_Wheels");
        Assert.AreEqual(PlayerWheelsPrefabBuilder.PlayerPrefabPath,
            AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromSource(prefab)), "must stay a variant of the player");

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
        }
    }

    [Test]
    public void Variant_IsDrawnWithPlayerWWOnly_AndKeepsTheSkeleton() {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(VariantPath);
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
    public void Variant_StandsAndRollsBothWays() {
        Scene scene = EditorSceneManager.NewPreviewScene();
        try {
            var player = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(VariantPath), scene);
            RobotWheelDrive drive = player.GetComponent<RobotWheelDrive>();
            float groundTop = drive.Wheels.Min(j => j.connectedBody.GetComponent<Collider2D>().bounds.min.y) - 0.01f;
            var ground = new GameObject("Ground");
            SceneManager.MoveGameObjectToScene(ground, scene);
            ground.AddComponent<BoxCollider2D>().size = new Vector2(400f, 1f);
            ground.transform.position = new Vector3(0f, groundTop - 0.5f, 0f);

            Invoke(drive, "Awake");
            Invoke(player.GetComponentInChildren<IgnoreCollision>(), "Start");
            Rigidbody2D body = new SerializedObject(player.GetComponent<PlayerMovementController>())
                .FindProperty("bodyReference").objectReferenceValue as Rigidbody2D;
            Transform head = body.transform.Find("Head_Bone");
            float startHeadY = head.position.y;

            Run(scene, player, drive, 0f, 1f);
            float restX = body.position.x;
            Assert.AreEqual(startHeadY, head.position.y, 0.3f, "stands on its wheels");
            Assert.IsTrue(drive.IsGrounded());

            Run(scene, player, drive, 1f, 2f);
            Assert.Greater(body.position.x, restX + 2f, "rolls right");
            Assert.AreEqual(startHeadY, head.position.y, 0.3f, "stays upright while rolling");

            Run(scene, player, drive, 0f, 1f);
            Assert.AreEqual(0f, body.linearVelocity.x, 0.5f, "brakes when released");
            float stopX = body.position.x;

            Run(scene, player, drive, -1f, 2f);
            Assert.Less(body.position.x, stopX - 2f, "rolls left");
        } finally {
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    private static void Run(Scene scene, GameObject player, RobotWheelDrive drive, float input, float seconds) {
        Animator animator = player.GetComponentInChildren<Animator>();
        SimplePuppetBinder binder = player.GetComponent<SimplePuppetBinder>();
        PhysicsScene2D physics = scene.GetPhysicsScene2D();
        float dt = Time.fixedDeltaTime;
        int steps = Mathf.RoundToInt(seconds / dt);
        for (int i = 0; i < steps; i++) {
            animator.Update(dt);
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
