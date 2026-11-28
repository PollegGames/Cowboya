using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public class ForearmFeedbackVisualTests {
    private const string PlayerPrefabPath = "Assets/Resources/Prefabs/Robots/Player/Cowboy_Player.prefab";

    private readonly List<Object> created = new List<Object>();

    private GrabHandAttractor grab;
    private AttackHitbox attack;
    private SpriteRenderer forearm;
    private ForearmFeedbackVisual visual;

    [SetUp]
    public void SetUp() {
        var bone = Track(new GameObject("Hand_Bone"));
        var grabObject = new GameObject("GrabBox");
        grabObject.transform.SetParent(bone.transform, false);
        grab = grabObject.AddComponent<GrabHandAttractor>();

        var hitObject = new GameObject("HitBox");
        hitObject.transform.SetParent(bone.transform, false);
        attack = hitObject.AddComponent<AttackHitbox>();

        var forearmObject = Track(new GameObject("Forearm"));
        forearm = forearmObject.AddComponent<SpriteRenderer>();
        forearm.sortingOrder = 12;

        visual = bone.AddComponent<ForearmFeedbackVisual>();
        visual.Configure(grab, attack, new[] { forearm });
    }

    [TearDown]
    public void TearDown() {
        foreach (Object item in created) {
            if (item != null) {
                Object.DestroyImmediate(item);
            }
        }

        created.Clear();
    }

    private T Track<T>(T item) where T : Object {
        created.Add(item);
        return item;
    }

    [Test]
    public void Pincers_AreHiddenAtRest() {
        visual.Tick(0.5f);

        Assert.IsNotNull(visual.UpperPincer);
        Assert.IsNotNull(visual.LowerPincer);
        Assert.AreEqual(0f, visual.PincerDeploy);
        Assert.IsFalse(visual.UpperPincer.enabled);
        Assert.IsFalse(visual.LowerPincer.enabled);
    }

    [Test]
    public void Pincers_SlideOutWhileGrabbing() {
        visual.Tick(0f);
        Vector3 retracted = visual.UpperPincer.transform.localPosition;

        grab.Activate();
        visual.Tick(0.05f);
        Assert.Greater(visual.PincerDeploy, 0f);
        Assert.Less(visual.PincerDeploy, 1f, "the pincers animate out instead of popping");

        visual.Tick(0.5f);
        Assert.AreEqual(1f, visual.PincerDeploy);
        Assert.IsTrue(visual.UpperPincer.enabled);
        Assert.IsTrue(visual.LowerPincer.enabled);
        Assert.Greater(visual.UpperPincer.transform.localPosition.y, retracted.y, "upper pincer moves out of the forearm side");
        Assert.Less(visual.LowerPincer.transform.localPosition.y, -retracted.y, "lower pincer moves out of the other side");
        Assert.Greater(visual.UpperPincer.transform.localEulerAngles.z, 1f, "upper pincer opens");
    }

    [Test]
    public void Pincers_RetractWhenGrabReleased() {
        grab.Activate();
        visual.Tick(0.5f);

        grab.Deactivate();
        visual.Tick(0.03f);
        Assert.Less(visual.PincerDeploy, 1f);
        Assert.IsTrue(visual.UpperPincer.enabled, "still visible while sliding back in");

        visual.Tick(0.5f);
        Assert.AreEqual(0f, visual.PincerDeploy);
        Assert.IsFalse(visual.UpperPincer.enabled);
        Assert.IsFalse(visual.LowerPincer.enabled);
    }

    [Test]
    public void Pincers_DrawJustBehindTheForearm() {
        visual.Tick(0f);

        Assert.AreEqual(forearm.sortingOrder - 1, visual.UpperPincer.sortingOrder);
        Assert.AreEqual(visual.transform, visual.UpperPincer.transform.parent);
    }

    [Test]
    public void Pincers_AreMeshesMirroredOnEachSide() {
        grab.Activate();
        visual.Tick(0.5f);

        MeshFilter upperMesh = visual.UpperPincer.GetComponent<MeshFilter>();
        MeshFilter lowerMesh = visual.LowerPincer.GetComponent<MeshFilter>();
        Assert.IsNotNull(upperMesh.sharedMesh, "placeholder pincer is a mesh");
        Assert.Greater(upperMesh.sharedMesh.triangles.Length, 0);
        Assert.AreSame(upperMesh.sharedMesh, lowerMesh.sharedMesh);
        Assert.Greater(visual.UpperPincer.transform.localScale.y, 0f);
        Assert.Less(visual.LowerPincer.transform.localScale.y, 0f, "lower pincer is the mirror image");
    }

    [Test]
    public void PlaceholderPincerMesh_UvsCoverItsBoundingBox() {
        Mesh mesh = Track(ForearmFeedbackVisual.BuildPlaceholderPincerMesh(Color.gray));
        Vector2 min = Vector2.one;
        Vector2 max = Vector2.zero;
        foreach (Vector2 uv in mesh.uv) {
            min = Vector2.Min(min, uv);
            max = Vector2.Max(max, uv);
        }

        Assert.AreEqual(0f, min.x, 0.0001f);
        Assert.AreEqual(0f, min.y, 0.0001f);
        Assert.AreEqual(1f, max.x, 0.0001f);
        Assert.AreEqual(1f, max.y, 0.0001f);
        Assert.Less(mesh.bounds.size.x, 1f, "the pincers stay small");
    }

    [Test]
    public void Forearm_GlowsBrighterDuringAttack() {
        visual.Tick(0.1f);
        Assert.AreEqual(Color.white, ForearmFeedbackVisual.ReadAppliedTint(forearm));

        attack.Activate();
        visual.Tick(0.1f);

        Assert.AreEqual(1f, visual.GlowAmount);
        Color tint = ForearmFeedbackVisual.ReadAppliedTint(forearm);
        Assert.Greater(tint.r, 1f, "the glow pushes the tint above white (brighter)");
        Assert.Greater(tint.maxColorComponent, 1f);
    }

    [Test]
    public void Forearm_GlowFadesBackToWhiteAfterAttack() {
        attack.Activate();
        visual.Tick(0.1f);

        attack.Deactivate();
        visual.Tick(0.05f);
        Assert.Greater(visual.GlowAmount, 0f, "the glow fades instead of cutting");

        visual.Tick(1f);
        Assert.AreEqual(0f, visual.GlowAmount);
        Color tint = ForearmFeedbackVisual.ReadAppliedTint(forearm);
        Assert.AreEqual(1f, tint.r, 0.0001f);
        Assert.AreEqual(1f, tint.g, 0.0001f);
        Assert.AreEqual(1f, tint.b, 0.0001f);
    }

    [Test]
    public void Forearm_StrikeStartFlashesAboveSteadyGlow() {
        attack.Activate();
        visual.Tick(0.04f);
        float flashRed = visual.CurrentGlowTint.r;

        visual.Tick(0.2f);
        float steadyRed = visual.CurrentGlowTint.r;

        Assert.Greater(flashRed, steadyRed);
    }

    [Test]
    public void Indicators_CanBeHidden() {
        var indicator = Track(new GameObject("Indicator")).AddComponent<SpriteRenderer>();
        var hitbox = Track(new GameObject("Hitbox")).AddComponent<AttackHitbox>();
        var serialized = new SerializedObject(hitbox);
        serialized.FindProperty("hitboxIndicator").objectReferenceValue = indicator;
        serialized.FindProperty("showIndicator").boolValue = false;
        serialized.ApplyModifiedPropertiesWithoutUndo();

        hitbox.Activate();

        Assert.IsTrue(hitbox.IsActive);
        Assert.IsFalse(indicator.enabled);
    }

    [Test]
    public void GrabAttractor_ExposesActiveState() {
        Assert.IsFalse(grab.IsActive);
        grab.Activate();
        Assert.IsTrue(grab.IsActive);
        grab.Deactivate();
        Assert.IsFalse(grab.IsActive);
    }

    [Test]
    public void PlayerPrefab_UsesForearmVisualsInsteadOfRectangles() {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        Assert.IsNotNull(prefab, PlayerPrefabPath);

        ForearmFeedbackVisual[] visuals = prefab.GetComponentsInChildren<ForearmFeedbackVisual>(true);
        Assert.AreEqual(2, visuals.Length, "one forearm visual per arm");
        foreach (ForearmFeedbackVisual forearmVisual in visuals) {
            var serialized = new SerializedObject(forearmVisual);
            Assert.IsNotNull(serialized.FindProperty("grabSource").objectReferenceValue, forearmVisual.name + " grab source");
            Assert.IsNotNull(serialized.FindProperty("attackSource").objectReferenceValue, forearmVisual.name + " attack source");
            Assert.IsNotNull(serialized.FindProperty("pincerMaterial").objectReferenceValue, forearmVisual.name + " pincer material");
            SerializedProperty forearms = serialized.FindProperty("forearmRenderers");
            Assert.AreEqual(1, forearms.arraySize, forearmVisual.name + " forearm renderer");
            Assert.IsNotNull(forearms.GetArrayElementAtIndex(0).objectReferenceValue, forearmVisual.name + " forearm renderer");
        }

        foreach (GrabHandAttractor attractor in prefab.GetComponentsInChildren<GrabHandAttractor>(true)) {
            Assert.IsFalse(new SerializedObject(attractor).FindProperty("showIndicator").boolValue, attractor.name + " green rectangle");
        }

        foreach (AttackHitbox hitbox in prefab.GetComponentsInChildren<AttackHitbox>(true)) {
            Assert.IsFalse(new SerializedObject(hitbox).FindProperty("showIndicator").boolValue, hitbox.name + " red rectangle");
        }
    }
}
