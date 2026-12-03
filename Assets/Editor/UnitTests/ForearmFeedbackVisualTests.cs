using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public class ForearmFeedbackVisualTests {
    private const string PlayerPrefabPath = "Assets/Resources/Prefabs/Robots/Player/Cowboy_Player.prefab";
    private const string GlowShaderPath = "Assets/Materials and Shaders/Shaders/SpriteLitForearmGlow.shader";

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
        if (visual != null && visual.GlowMaterialInstance != null) {
            Object.DestroyImmediate(visual.GlowMaterialInstance);
        }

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
    public void Pincers_DrawJustOverTheForearm() {
        visual.Tick(0f);

        Assert.AreEqual(forearm.sortingOrder + 1, visual.UpperPincer.sortingOrder, "never hidden by the forearm sprite");
        Assert.AreEqual(forearm.sortingOrder + 1, visual.LowerPincer.sortingOrder);
        Assert.AreEqual(visual.transform, visual.UpperPincer.transform.parent);
    }

    [Test]
    public void Pincers_StickOutPastTheForearmSidesWhenOut() {
        var outline = visual.gameObject.AddComponent<BoxCollider2D>();
        outline.size = new Vector2(1.6f, 0.9f);
        outline.offset = new Vector2(0.75f, 0f);

        grab.Activate();
        visual.Tick(0.5f);

        float halfWidth = outline.size.y * 0.5f;
        float tipX = outline.offset.x + outline.size.x * 0.5f;
        Transform upper = visual.UpperPincer.transform;
        Transform lower = visual.LowerPincer.transform;
        Assert.Greater(upper.localPosition.y, halfWidth, "upper pincer base is past the upper side");
        Assert.Less(lower.localPosition.y, -halfWidth, "lower pincer base is past the lower side");
        Assert.Less(upper.localPosition.x, tipX, "pincers come out of the sides, not past the tip");
        Assert.Greater(upper.localPosition.x, outline.offset.x, "near the hand end of the forearm");

        // Whole upper pincer (mesh bounds, scaled and rotated) mostly outside the forearm outline.
        Bounds meshBounds = visual.UpperPincer.GetComponent<MeshFilter>().sharedMesh.bounds;
        Vector3 worldTop = upper.TransformPoint(new Vector3(meshBounds.center.x, meshBounds.max.y, 0f));
        Vector3 localTop = visual.transform.InverseTransformPoint(worldTop);
        Assert.Greater(localTop.y, halfWidth + 0.05f, "visible part sticks out of the forearm");

        float length = meshBounds.size.x * Mathf.Abs(upper.localScale.x);
        Assert.Less(length, 0.6f, "pincers stay small");
        Assert.Greater(length, 0.25f, "pincers are big enough to see");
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
    public void GlowShader_ImportsWithoutErrorsAndReadsTheGlowProperties() {
        Shader shader = Shader.Find(ForearmFeedbackVisual.GlowShaderName);
        Assert.IsNotNull(shader, ForearmFeedbackVisual.GlowShaderName);
        Assert.IsFalse(ShaderUtil.ShaderHasError(shader), "glow shader compiles");
        Assert.GreaterOrEqual(shader.FindPropertyIndex("_GlowAmount"), 0);
        Assert.GreaterOrEqual(shader.FindPropertyIndex("_GlowColor"), 0);
        Assert.GreaterOrEqual(shader.FindPropertyIndex("_MainTex"), 0, "still a sprite shader");

        string source = File.ReadAllText(GlowShaderPath);
        StringAssert.Contains("CBUFFER_START(UnityPerMaterial)", source);
        StringAssert.Contains("ApplyForearmGlow(color.rgb, _GlowColor.rgb, _GlowAmount)", source,
            "the fragment really uses the glow properties");
        StringAssert.Contains("\"LightMode\" = \"Universal2D\"", source, "drawn by the URP 2D renderer");
        StringAssert.Contains("SKINNED_SPRITE", source, "follows the skinned forearm sprites");
    }

    [Test]
    public void Forearm_UsesNormalMaterialAtRest() {
        Material original = forearm.sharedMaterial;
        visual.Tick(0.5f);

        Assert.AreSame(original, forearm.sharedMaterial);
        Assert.AreEqual(0f, ForearmFeedbackVisual.ReadRenderedGlowAmount(forearm));
    }

    [Test]
    public void Forearm_RenderedColourIsClearlyBrighterDuringAttack() {
        attack.Activate();
        visual.Tick(0.5f);

        Material rendered = forearm.sharedMaterial;
        Assert.IsNotNull(rendered);
        Assert.AreEqual(ForearmFeedbackVisual.GlowShaderName, rendered.shader.name, "forearm drawn with the glow shader");
        float amount = ForearmFeedbackVisual.ReadRenderedGlowAmount(forearm);
        Assert.GreaterOrEqual(amount, 0.5f, "steady glow is strong");

        Color glowColor = rendered.GetColor(ForearmFeedbackVisual.GlowColorPropertyId);
        Assert.Greater(glowColor.grayscale, 0.7f, "glow colour is light");

        // Typical forearm pixels once lit: dark, mid grey and already pale.
        foreach (float grey in new[] { 0.15f, 0.5f, 0.85f }) {
            Color pixel = new Color(grey, grey, grey, 1f);
            Color lifted = ForearmFeedbackVisual.ApplyGlowToColor(pixel, glowColor, amount);
            Assert.Greater(lifted.grayscale - pixel.grayscale, (1f - grey) * 0.4f, "pixel " + grey + " is clearly brighter");
            Assert.LessOrEqual(lifted.maxColorComponent, 1f, "no value above 1 needed");
        }
    }

    [Test]
    public void Forearm_GlowFadesAndOriginalMaterialComesBack() {
        Material original = forearm.sharedMaterial;
        attack.Activate();
        visual.Tick(0.5f);

        attack.Deactivate();
        visual.Tick(0.05f);
        Assert.Greater(ForearmFeedbackVisual.ReadRenderedGlowAmount(forearm), 0f, "the glow fades instead of cutting");
        Assert.Less(ForearmFeedbackVisual.ReadRenderedGlowAmount(forearm), visual.AppliedGlowAmount + 0.0001f);

        visual.Tick(1f);
        Assert.AreEqual(0f, visual.GlowAmount);
        Assert.AreSame(original, forearm.sharedMaterial, "normal sprite material is back");
        Assert.AreEqual(0f, ForearmFeedbackVisual.ReadRenderedGlowAmount(forearm));
    }

    [Test]
    public void Forearm_StrikeThatLandsAtOnceStillGlows() {
        attack.Activate();
        visual.Tick(0.016f);
        attack.Deactivate(); // the hitbox switches off as soon as it hits something
        visual.Tick(0.1f);

        Assert.GreaterOrEqual(ForearmFeedbackVisual.ReadRenderedGlowAmount(forearm), 0.5f,
            "glow is held a minimum time after the strike starts");
    }

    [Test]
    public void Forearm_StrikeStartFlashesAboveSteadyGlow() {
        attack.Activate();
        visual.Tick(0.03f);
        float flash = ForearmFeedbackVisual.ReadRenderedGlowAmount(forearm);

        visual.Tick(0.3f);
        float steady = ForearmFeedbackVisual.ReadRenderedGlowAmount(forearm);

        Assert.Greater(flash, steady + 0.1f);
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
    public void PlayerPrefab_EachVisualDrivesTheSpritesOfItsOwnArm() {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        Assert.IsNotNull(prefab, PlayerPrefabPath);

        ForearmFeedbackVisual[] visuals = prefab.GetComponentsInChildren<ForearmFeedbackVisual>(true);
        Assert.AreEqual(2, visuals.Length);
        foreach (ForearmFeedbackVisual forearmVisual in visuals) {
            Transform bone = forearmVisual.transform;
            var serialized = new SerializedObject(forearmVisual);
            var hitbox = (AttackHitbox)serialized.FindProperty("attackSource").objectReferenceValue;
            var attractor = (GrabHandAttractor)serialized.FindProperty("grabSource").objectReferenceValue;
            Assert.IsTrue(hitbox.transform.IsChildOf(bone), bone.name + " glows for its own hitbox");
            Assert.IsTrue(attractor.transform.IsChildOf(bone), bone.name + " shows pincers for its own grab box");

            SerializedProperty forearms = serialized.FindProperty("forearmRenderers");
            for (int i = 0; i < forearms.arraySize; i++) {
                var sprite = (SpriteRenderer)forearms.GetArrayElementAtIndex(i).objectReferenceValue;
                List<Transform> skinBones = ReadSkinBones(sprite.gameObject);
                Assert.IsNotEmpty(skinBones, sprite.name + " is a skinned sprite");
                Assert.IsTrue(skinBones.Exists(skinBone => skinBone == bone || skinBone.IsChildOf(bone)),
                    bone.name + " must light the sprite deformed by this bone, not '" + sprite.name + "' (bones: "
                    + string.Join(", ", skinBones.ConvertAll(skinBone => skinBone.name)) + ")");
            }
        }
    }

    private static List<Transform> ReadSkinBones(GameObject spriteObject) {
        var bones = new List<Transform>();
        foreach (Component component in spriteObject.GetComponents<Component>()) {
            if (component == null) {
                continue;
            }

            SerializedProperty boneList = new SerializedObject(component).FindProperty("m_BoneTransforms");
            if (boneList == null || !boneList.isArray) {
                continue;
            }

            for (int i = 0; i < boneList.arraySize; i++) {
                if (boneList.GetArrayElementAtIndex(i).objectReferenceValue is Transform skinBone) {
                    bones.Add(skinBone);
                }
            }
        }

        return bones;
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
            var glow = serialized.FindProperty("glowMaterial").objectReferenceValue as Material;
            Assert.IsNotNull(glow, forearmVisual.name + " glow material");
            Assert.AreEqual(ForearmFeedbackVisual.GlowShaderName, glow.shader.name, forearmVisual.name + " glow shader");
            Assert.GreaterOrEqual(serialized.FindProperty("glowStrength").floatValue, 0.4f, forearmVisual.name + " glow strength");
            Color tone = serialized.FindProperty("glowColor").colorValue;
            Assert.Greater(tone.r - tone.g, 0.12f, forearmVisual.name + " glow leans slightly red");
            Assert.Greater(tone.g, 0.7f, forearmVisual.name + " glow stays light, not plain red");
            float perceived = tone.grayscale * serialized.FindProperty("glowStrength").floatValue;
            Assert.AreEqual(0.55f, perceived, 0.03f, forearmVisual.name + " same perceived glow strength as before");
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
