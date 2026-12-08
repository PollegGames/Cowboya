using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// A_Corriger lot C (#29-31): what the player's hand grabs, and the arms during a faint.
/// </summary>
public class GrabAndFaintFixesTests {
    private const string PlayerPrefabPath = "Assets/Resources/Prefabs/Robots/Player/Cowboy_Player.prefab";

    private readonly List<GameObject> created = new List<GameObject>();

    [TearDown]
    public void TearDown() {
        for (int i = created.Count - 1; i >= 0; i--) {
            if (created[i] != null) {
                Object.DestroyImmediate(created[i]);
            }
        }

        created.Clear();
    }

    // ---- #29: a grabbed object is held in the hand, not where it was caught ----

    [Test]
    public void Grab_CubeCaughtAtTheEdgeOfTheRadius_IsHeldExactlyInTheHand() {
        CowboyGrabController controller = CreateGrabber(new Vector2(180f, 0f), out Transform hand);
        CubePickup cube = CreateCube(hand.position + new Vector3(0.9f, 0.3f, 0f));
        InvokePrivate(cube, "Awake");
        Rigidbody2D body = cube.GetComponent<Rigidbody2D>();
        Physics2D.SyncTransforms();

        Assert.IsTrue(controller.TryGrab(CowboyArmSide.Left));

        Assert.AreSame(hand, cube.transform.parent);
        Assert.Less(Vector2.Distance(hand.position, cube.transform.position), 0.0001f, "The cube is in the hand.");
        Assert.AreEqual(RigidbodyType2D.Kinematic, body.bodyType, "No second motion driver: the hand alone moves it.");
        Assert.IsFalse(cube.GetComponent<TargetJoint2D>().enabled, "No spring pulling it behind the hand.");
        Assert.IsTrue(body.useFullKinematicContacts, "The held cube still triggers the machines it is brought to.");

        hand.position += new Vector3(1f, -0.5f, 0f);
        Assert.Less(Vector2.Distance(hand.position, cube.transform.position), 0.0001f, "It follows the hand.");

        controller.Release(CowboyArmSide.Left);

        Assert.IsNull(cube.transform.parent);
        Assert.AreEqual(RigidbodyType2D.Dynamic, body.bodyType);
        Assert.IsFalse(body.useFullKinematicContacts);
    }

    [Test]
    public void Grab_SecondHand_IgnoresTheCubeHeldByTheFirstHand_AndTakesTheOtherOne() {
        CowboyGrabController controller = CreateGrabber(new Vector2(185f, 0f), out Transform leftHand);
        Transform rightHand = new GameObject("RightHand").transform;
        rightHand.SetParent(controller.transform, false);
        SetPrivateField(controller, "rightHandGrabAnchor", rightHand);
        SetPrivateField(controller, "rightHandHoldParent", rightHand);

        CubePickup held = CreateCube(leftHand.position);
        InvokePrivate(held, "Awake");
        Physics2D.SyncTransforms();
        Assert.IsTrue(controller.TryGrab(CowboyArmSide.Left));

        // Both arms aim at the same point: the held cube is right under the free hand, the other one is farther.
        CubePickup other = CreateCube(rightHand.position + new Vector3(0.6f, 0f, 0f));
        InvokePrivate(other, "Awake");
        Physics2D.SyncTransforms();

        Assert.IsTrue(controller.TryGrab(CowboyArmSide.Right));
        Assert.AreSame(other, controller.GetHeldObject(CowboyArmSide.Right));
        Assert.AreSame(held, controller.GetHeldObject(CowboyArmSide.Left), "The first hand keeps its cube.");
    }

    [Test]
    public void Grab_Junk_IsHeldExactlyInTheHand_AndFreedOnRelease() {
        CowboyGrabController controller = CreateGrabber(new Vector2(190f, 0f), out Transform hand);
        var junkObject = new GameObject("Junk");
        created.Add(junkObject);
        junkObject.transform.position = hand.position + new Vector3(-0.8f, 0.2f, 0f);
        junkObject.AddComponent<BoxCollider2D>().size = new Vector2(0.2f, 0.2f);
        JunkPickup junk = junkObject.AddComponent<JunkPickup>();
        InvokePrivate(junk, "Awake");
        Rigidbody2D body = junk.GetComponent<Rigidbody2D>();
        Physics2D.SyncTransforms();

        Assert.IsTrue(controller.TryGrab(CowboyArmSide.Left));

        Assert.Less(Vector2.Distance(hand.position, junk.transform.position), 0.0001f);
        Assert.AreEqual(RigidbodyType2D.Kinematic, body.bodyType);

        controller.Release(CowboyArmSide.Left);

        Assert.IsFalse(junk.IsHeld);
        Assert.AreEqual(RigidbodyType2D.Dynamic, body.bodyType);
    }

    // ---- #30: the machine switch wins over a cube left next to it ----

    [Test]
    public void Grab_MachineLeverNearTheHand_WinsOverACloserCube() {
        CowboyGrabController controller = CreateGrabber(new Vector2(200f, 0f), out Transform hand);
        CubePickup cube = CreateCube(hand.position + new Vector3(0.1f, 0f, 0f));
        MachinePowerLever lever = CreateLever(hand.position + new Vector3(0f, 0.45f, 0f));

        IGrabbable detected = Detect(controller, hand.position);

        Assert.AreSame(lever, detected, "The cube on the conveyor must not be taken when the hand is on the switch.");
        Assert.IsNotNull(cube);
    }

    [Test]
    public void Grab_MachineLeverOutsideThePriorityRadius_LeavesTheCubeGrabbable() {
        CowboyGrabController controller = CreateGrabber(new Vector2(220f, 0f), out Transform hand);
        CubePickup cube = CreateCube(hand.position + new Vector3(0.1f, 0f, 0f));
        CreateLever(hand.position + new Vector3(0f, 1.1f, 0f));

        IGrabbable detected = Detect(controller, hand.position);

        Assert.AreSame(cube, detected);
    }

    [Test]
    public void MachineSwitches_ArePriorityGrabTargets() {
        Assert.IsTrue(typeof(IPriorityGrabTarget).IsAssignableFrom(typeof(MachinePowerLever)));
        Assert.IsTrue(typeof(IPriorityGrabTarget).IsAssignableFrom(typeof(MachinePowerPlug)));
        Assert.IsFalse(typeof(IPriorityGrabTarget).IsAssignableFrom(typeof(CubePickup)));
    }

    // ---- #31: the arms go limp in a faint and get their control back on waking up ----

    [Test]
    public void PlayerPrefab_FaintReleasesBothArms() {
        GameObject player = InstantiatePlayer();
        List<Rigidbody2D> faintBodies = GetFaintBodies(player);

        foreach (Rigidbody2D armBody in GetArmBodies(player)) {
            Assert.Contains(armBody, faintBodies, $"{armBody.name} must go limp in a faint.");
        }
    }

    [Test]
    public void PlayerFaint_UnfreezesTheArms_AndWakingUpRestoresThem() {
        GameObject player = InstantiatePlayer();
        PlayerMovementController movement = player.GetComponentInChildren<PlayerMovementController>(true);
        List<Rigidbody2D> arms = GetArmBodies(player);
        foreach (Rigidbody2D arm in arms) {
            Assert.IsTrue(arm.freezeRotation, $"{arm.name}: driven by the puppet binder while awake.");
        }

        movement.Faint();
        foreach (Rigidbody2D arm in arms) {
            Assert.IsFalse(arm.freezeRotation, $"{arm.name}: limp during the faint.");
        }

        MethodInfo handleState = typeof(PlayerMovementController).GetMethod(
            "HandleStateChange", BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.IsNotNull(handleState);
        handleState.Invoke(movement, new object[] { RobotState.Alive });

        foreach (Rigidbody2D arm in arms) {
            Assert.IsTrue(arm.freezeRotation, $"{arm.name}: back under control after waking up.");
        }
    }

    // ---- helpers ----

    private GameObject InstantiatePlayer() {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        Assert.IsNotNull(prefab);
        GameObject player = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        created.Add(player);
        return player;
    }

    private static List<Rigidbody2D> GetFaintBodies(GameObject player) {
        PlayerMovementController movement = player.GetComponentInChildren<PlayerMovementController>(true);
        Assert.IsNotNull(movement);
        var serialized = new SerializedObject(movement);
        SerializedProperty list = serialized.FindProperty("faintRigidbodies2D");
        var bodies = new List<Rigidbody2D>();
        for (int i = 0; i < list.arraySize; i++) {
            bodies.Add(list.GetArrayElementAtIndex(i).objectReferenceValue as Rigidbody2D);
        }

        return bodies;
    }

    /// <summary>Forearm and upper arm bodies of both hands (the grab anchors sit on the forearm).</summary>
    private static List<Rigidbody2D> GetArmBodies(GameObject player) {
        CowboyGrabController grab = player.GetComponentInChildren<CowboyGrabController>(true);
        Assert.IsNotNull(grab);
        var serialized = new SerializedObject(grab);
        var arms = new List<Rigidbody2D>();
        foreach (string anchorName in new[] { "leftHandGrabAnchor", "rightHandGrabAnchor" }) {
            var anchor = serialized.FindProperty(anchorName).objectReferenceValue as Transform;
            Assert.IsNotNull(anchor, anchorName);
            Rigidbody2D forearm = anchor.GetComponentInParent<Rigidbody2D>();
            Assert.IsNotNull(forearm, $"{anchorName}: forearm body");
            Rigidbody2D upperArm = forearm.transform.parent.GetComponentInParent<Rigidbody2D>();
            Assert.IsNotNull(upperArm, $"{anchorName}: upper arm body");
            StringAssert.Contains("Arm", upperArm.name);
            arms.Add(forearm);
            arms.Add(upperArm);
        }

        return arms;
    }

    private CowboyGrabController CreateGrabber(Vector2 position, out Transform hand) {
        var player = new GameObject("Grabber");
        created.Add(player);
        player.transform.position = position;
        player.AddComponent<Inventory>();
        var controller = player.AddComponent<CowboyGrabController>();
        hand = new GameObject("Hand").transform;
        hand.SetParent(player.transform, false);
        SetPrivateField(controller, "leftHandGrabAnchor", hand);
        SetPrivateField(controller, "leftHandHoldParent", hand);
        SetPrivateField(controller, "grabRadius", 1.25f);
        return controller;
    }

    private CubePickup CreateCube(Vector3 position) {
        var cube = new GameObject("BeltCube");
        created.Add(cube);
        cube.transform.position = position;
        cube.AddComponent<BoxCollider2D>().size = new Vector2(0.2f, 0.2f);
        return cube.AddComponent<CubePickup>();
    }

    private MachinePowerLever CreateLever(Vector3 position) {
        var leverObject = new GameObject("PowerLever");
        created.Add(leverObject);
        leverObject.transform.position = position;
        var zone = leverObject.AddComponent<BoxCollider2D>();
        zone.isTrigger = true;
        zone.size = new Vector2(0.1f, 0.1f);
        return leverObject.AddComponent<MachinePowerLever>();
    }

    private static IGrabbable Detect(CowboyGrabController controller, Vector3 position) {
        Physics2D.SyncTransforms();
        MethodInfo method = typeof(CowboyGrabController).GetMethod(
            "DetectGrabbable", BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.IsNotNull(method);
        object detection = method.Invoke(controller, new object[] { position, controller.GetComponent<Inventory>() });
        FieldInfo field = detection.GetType().GetField("Grabbable", BindingFlags.Public | BindingFlags.Instance);
        return (IGrabbable)field.GetValue(detection);
    }

    private static void InvokePrivate(MonoBehaviour target, string methodName) {
        MethodInfo method = target.GetType().GetMethod(methodName, BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.IsNotNull(method, methodName);
        method.Invoke(target, null);
    }

    private static void SetPrivateField(object target, string fieldName, object value) {
        FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.IsNotNull(field, fieldName);
        field.SetValue(target, value);
    }
}
