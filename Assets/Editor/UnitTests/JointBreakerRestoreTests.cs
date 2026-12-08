using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// A robot killed in one level goes back to the pool and can be reused (the Boss of the next level).
/// Its joints must come back: the JointBreaker sits on the puppet child, not on the robot root.
/// </summary>
public class JointBreakerRestoreTests {
    private readonly List<GameObject> createdObjects = new();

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
    public void FindOn_FindsTheBreakerOnThePuppetChild() {
        GameObject root = CreateRobotWithPuppetBreaker(out JointBreaker breaker, out _);

        Assert.AreSame(breaker, JointBreaker.FindOn(root));
    }

    [Test]
    public void FindOn_PrefersTheBreakerOnTheRoot() {
        GameObject root = CreateRobotWithPuppetBreaker(out _, out _);
        JointBreaker onRoot = root.AddComponent<JointBreaker>();

        Assert.AreSame(onRoot, JointBreaker.FindOn(root));
    }

    [Test]
    public void RestoreOn_ReattachesTheJointsOfADeadRobotReusedFromThePool() {
        GameObject root = CreateRobotWithPuppetBreaker(out JointBreaker breaker, out GameObject[] limbs);
        CallAwake(breaker);

        // Death: break force set to 0, then physics destroys the joints.
        breaker.BreakAll();
        foreach (GameObject limb in limbs) {
            Object.DestroyImmediate(limb.GetComponent<HingeJoint2D>());
        }
        Assert.AreEqual(0, root.GetComponentsInChildren<HingeJoint2D>(true).Length);

        JointBreaker.RestoreOn(root);

        foreach (GameObject limb in limbs) {
            HingeJoint2D joint = limb.GetComponent<HingeJoint2D>();
            Assert.IsNotNull(joint, $"{limb.name} must get its joint back.");
            Assert.IsTrue(float.IsPositiveInfinity(joint.breakForce), $"{limb.name} must not break again.");
            Assert.IsTrue(joint.enabled);
        }
    }

    private GameObject CreateRobotWithPuppetBreaker(out JointBreaker breaker, out GameObject[] limbs) {
        GameObject root = new GameObject("BossRoot");
        createdObjects.Add(root);
        GameObject puppet = new GameObject("Boss_Puppet");
        puppet.transform.SetParent(root.transform, false);

        GameObject body = CreateBody("Body", puppet.transform);
        GameObject leg = CreateBody("Leg", puppet.transform);
        GameObject arm = CreateBody("Arm", puppet.transform);
        AddHinge(leg, body);
        AddHinge(arm, body);

        breaker = puppet.AddComponent<JointBreaker>();
        limbs = new[] { leg, arm };
        return root;
    }

    private static GameObject CreateBody(string name, Transform parent) {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<Rigidbody2D>();
        return go;
    }

    private static void AddHinge(GameObject owner, GameObject connected) {
        HingeJoint2D joint = owner.AddComponent<HingeJoint2D>();
        joint.connectedBody = connected.GetComponent<Rigidbody2D>();
        joint.breakForce = Mathf.Infinity;
        joint.breakTorque = Mathf.Infinity;
    }

    private static void CallAwake(JointBreaker breaker) {
        MethodInfo awake = typeof(JointBreaker).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic);
        awake.Invoke(breaker, null);
    }
}
