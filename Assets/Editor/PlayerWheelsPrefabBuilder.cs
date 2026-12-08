using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.U2D;
using UnityEngine.U2D.Animation;

/// <summary>
/// Puts the wheel kit in Cowboy_Player: the player is drawn with PlayerWW.psd, the cowboy drawing with a wheel
/// under each foot. The PSD keeps the cowboy skeleton (copied from Cowboy.psd, see <see cref="CopyCowboyRig"/>);
/// each drawn wheel becomes a rigidbody held under its foot by a motorised <see cref="WheelJoint2D"/>, driven by
/// <see cref="RobotWheelDrive"/>, which can mount or remove the wheels at run time (modification machine).
/// Menu: Tools/CowBoya/Player Wheels. Batch: -executeMethod PlayerWheelsPrefabBuilder.Build
/// </summary>
public static class PlayerWheelsPrefabBuilder {
    public const string DrawingPath = "Assets/Resources/Prefabs/Robots/PlayerWithWeels/PlayerWW.psd";
    public const string PlayerPrefabPath = "Assets/Resources/Prefabs/Robots/Player/Cowboy_Player.prefab";
    public const string CowboyDrawingPath = "Assets/Resources/Prefabs/Robots/RobotPackage/RobotDrawings/Cowboy/Format PSD/Cowboy.psd";

    /// <summary>Name of the wheel layers in PlayerWW.psd.</summary>
    public const string WheelLayerName = "Calque 17";

    /// <summary>Mass of one wheel (a foot is about 0.62).</summary>
    public const float WheelMass = 0.35f;

    /// <summary>Wheel suspension: spring frequency (Hz) and damping. Stiff, so the robot barely bounces.</summary>
    public const float SuspensionFrequency = 12f;
    public const float SuspensionDamping = 0.9f;

    private const byte OpaqueAlpha = 128;
    private const int MinimumRowPixels = 10;

    /// <summary>
    /// Copies the cowboy skeleton (bones, sprite meshes and weights) from Cowboy.psd to PlayerWW.psd, layer by
    /// layer (same name, same rank among layers of that name). The wheel layers keep no bones.
    /// </summary>
    [MenuItem("Tools/CowBoya/Player Wheels/1. Copy Cowboy Rig To PlayerWW.psd")]
    public static void CopyCowboyRig() {
        var srcImporter = AssetImporter.GetAtPath(CowboyDrawingPath);
        var dstImporter = AssetImporter.GetAtPath(DrawingPath);
        if (srcImporter == null || dstImporter == null) {
            Debug.LogError("[PlayerWheels] Cowboy.psd or PlayerWW.psd not found.");
            return;
        }

        if (dstImporter.GetType() != srcImporter.GetType()) {
            Debug.LogError("[PlayerWheels] PlayerWW.psd must use the PSD Importer (Inspector > Importer), like Cowboy.psd.");
            return;
        }

        var src = new SerializedObject(srcImporter);
        var dst = new SerializedObject(dstImporter);
        SerializedProperty srcSprites = src.FindProperty("m_LayeredSpriteImportData");
        SerializedProperty dstSprites = dst.FindProperty("m_LayeredSpriteImportData");

        var srcByKey = new Dictionary<string, int>();
        for (int i = 0; i < srcSprites.arraySize; i++)
            srcByKey[LayerKey(srcSprites, i)] = i;

        var idMap = new Dictionary<string, string>();
        var log = new StringBuilder("[PlayerWheels] Rig copied:");
        for (int i = 0; i < dstSprites.arraySize; i++) {
            string key = LayerKey(dstSprites, i);
            if (!srcByKey.TryGetValue(key, out int srcIndex)) {
                log.Append(" (no bones: ").Append(key).Append(')');
                continue;
            }

            SerializedProperty s = srcSprites.GetArrayElementAtIndex(srcIndex);
            SerializedProperty d = dstSprites.GetArrayElementAtIndex(i);
            foreach (string field in new[] { "spriteBone", "vertices", "indices", "edges" })
                CopyArray(s.FindPropertyRelative(field), d.FindPropertyRelative(field));
            idMap[s.FindPropertyRelative("m_SpriteID").stringValue] = d.FindPropertyRelative("m_SpriteID").stringValue;
            log.Append(' ').Append(key);
        }

        SerializedProperty srcCharacter = src.FindProperty("m_CharacterData");
        SerializedProperty dstCharacter = dst.FindProperty("m_CharacterData");
        CopyArray(srcCharacter.FindPropertyRelative("bones"), dstCharacter.FindPropertyRelative("bones"));
        dstCharacter.FindPropertyRelative("pivot").vector2Value = srcCharacter.FindPropertyRelative("pivot").vector2Value;
        dstCharacter.FindPropertyRelative("dimension").vector2IntValue = srcCharacter.FindPropertyRelative("dimension").vector2IntValue;
        SerializedProperty srcParts = srcCharacter.FindPropertyRelative("parts");
        SerializedProperty dstParts = dstCharacter.FindPropertyRelative("parts");
        dstParts.arraySize = srcParts.arraySize;
        for (int i = 0; i < srcParts.arraySize; i++) {
            SerializedProperty sp = srcParts.GetArrayElementAtIndex(i);
            SerializedProperty dp = dstParts.GetArrayElementAtIndex(i);
            dp.FindPropertyRelative("spritePosition").rectIntValue = sp.FindPropertyRelative("spritePosition").rectIntValue;
            CopyArray(sp.FindPropertyRelative("bones"), dp.FindPropertyRelative("bones"));
            dp.FindPropertyRelative("parentGroup").intValue = sp.FindPropertyRelative("parentGroup").intValue;
            dp.FindPropertyRelative("m_Order").intValue = sp.FindPropertyRelative("m_Order").intValue;
            string srcId = sp.FindPropertyRelative("spriteId").stringValue;
            dp.FindPropertyRelative("spriteId").stringValue = idMap.TryGetValue(srcId, out string dstId) ? dstId : srcId;
        }

        dst.ApplyModifiedPropertiesWithoutUndo();
        dstImporter.SaveAndReimport();
        Debug.Log(log.ToString());
    }

    /// <summary>
    /// Adds (or rebuilds) the wheel kit in Cowboy_Player: PlayerWW.psd sprites, a wheel under each foot and the
    /// <see cref="RobotWheelDrive"/>, mounted (the player rolls). Any previous kit is removed first.
    /// </summary>
    [MenuItem("Tools/CowBoya/Player Wheels/2. Add Wheel Kit To Cowboy_Player")]
    public static void Build() {
        GameObject drawing = AssetDatabase.LoadAssetAtPath<GameObject>(DrawingPath);
        if (drawing == null) {
            Debug.LogError("[PlayerWheels] PlayerWW.psd (PSD Importer, character mode) not found.");
            return;
        }

        Sprite[] drawnSprites = AssetDatabase.LoadAllAssetsAtPath(DrawingPath).OfType<Sprite>().ToArray();
        Sprite[] wheelSprites = drawnSprites.Where(s => s.name == WheelLayerName).ToArray();
        if (wheelSprites.Length != 2) {
            Debug.LogError($"[PlayerWheels] Expected 2 wheel layers named '{WheelLayerName}' in PlayerWW.psd, found {wheelSprites.Length}.");
            return;
        }

        GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
        try {
            var log = new StringBuilder("[PlayerWheels] Wheel kit in " + PlayerPrefabPath + ":");
            RemoveWheelKit(root);
            int swapped = SwapSprites(root, drawnSprites);
            log.Append(" sprites swapped=").Append(swapped);

            Transform puppet = root.transform.Find("Cowboy_Puppet");
            var joints = new List<WheelJoint2D>();
            foreach (SpriteRenderer drawnWheel in drawing.GetComponentsInChildren<SpriteRenderer>(true)) {
                if (drawnWheel.sprite == null || drawnWheel.sprite.name != WheelLayerName)
                    continue;
                WheelJoint2D joint = AddWheel(puppet, drawing, drawnWheel, log);
                if (joint != null)
                    joints.Add(joint);
            }

            ApplyDrawingOrder(root, drawing);

            RobotWheelDrive drive = root.AddComponent<RobotWheelDrive>();
            var driveSo = new SerializedObject(drive);
            SerializedProperty wheelsProp = driveSo.FindProperty("wheels");
            wheelsProp.arraySize = joints.Count;
            for (int i = 0; i < joints.Count; i++)
                wheelsProp.GetArrayElementAtIndex(i).objectReferenceValue = joints[i];
            driveSo.FindProperty("wheelsOn").boolValue = false;
            driveSo.FindProperty("robotState").objectReferenceValue = root.GetComponent<RobotStateController>();
            driveSo.FindProperty("locomotion").objectReferenceValue = root.GetComponent<RobotLocomotionController>();
            driveSo.ApplyModifiedPropertiesWithoutUndo();

            SetLocomotionWheelDrive(root, drive);
            AddKneeBend(root, drive, log);
            PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath, out bool saved);
            log.Append(" wheels=").Append(joints.Count).Append(saved ? " saved" : " NOT SAVED");
            Debug.Log(log.ToString());
        } finally {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    /// <summary>
    /// Removes the wheel kit from a robot built from Cowboy_Player (the wheels, their joints and the drive).
    /// Used before adding the kit again, and by robots copied from the player that must walk (Evil Boss).
    /// </summary>
    public static void RemoveWheelKit(GameObject root) {
        foreach (WheelKneeBend knees in root.GetComponentsInChildren<WheelKneeBend>(true))
            Object.DestroyImmediate(knees);
        foreach (RobotWheelDrive drive in root.GetComponentsInChildren<RobotWheelDrive>(true))
            Object.DestroyImmediate(drive);
        foreach (WheelJoint2D joint in root.GetComponentsInChildren<WheelJoint2D>(true)) {
            if (joint.connectedBody != null)
                Object.DestroyImmediate(joint.connectedBody.gameObject);
            Object.DestroyImmediate(joint);
        }

        Transform puppet = root.transform.Find("Cowboy_Puppet");
        foreach (string name in new[] { "RWheel", "LWheel" }) {
            Transform leftover = puppet != null ? puppet.Find(name) : null;
            if (leftover != null)
                Object.DestroyImmediate(leftover.gameObject);
        }

        SetLocomotionWheelDrive(root, null);
    }

    /// <summary>Adds the knee bend on the master legs (thigh and shin of each side).</summary>
    private static void AddKneeBend(GameObject root, RobotWheelDrive drive, StringBuilder log) {
        Transform masterHips = root.GetComponentsInChildren<Transform>(true)
            .FirstOrDefault(t => t.name == "Hips_Bone" && t.parent != null && t.parent.name == "Cowboy_Master");
        if (masterHips == null) {
            Debug.LogError("[PlayerWheels] Cowboy_Master/Hips_Bone not found: no knee bend.");
            return;
        }

        var knees = root.AddComponent<WheelKneeBend>();
        var so = new SerializedObject(knees);
        so.FindProperty("wheelDrive").objectReferenceValue = drive;
        so.FindProperty("robotState").objectReferenceValue = root.GetComponent<RobotStateController>();
        SerializedProperty legs = so.FindProperty("legs");
        string[] sides = { "R", "L" };
        legs.arraySize = sides.Length;
        for (int i = 0; i < sides.Length; i++) {
            Transform thigh = masterHips.Find(sides[i] + "UpLeg_Bone");
            SerializedProperty leg = legs.GetArrayElementAtIndex(i);
            leg.FindPropertyRelative("Thigh").objectReferenceValue = thigh;
            leg.FindPropertyRelative("Shin").objectReferenceValue = thigh != null ? thigh.Find(sides[i] + "Foot_Bone") : null;
        }

        so.ApplyModifiedPropertiesWithoutUndo();
        log.Append(" knee bend added");
    }

    private static void SetLocomotionWheelDrive(GameObject root, RobotWheelDrive drive) {
        RobotLocomotionController locomotion = root.GetComponent<RobotLocomotionController>();
        if (locomotion == null)
            return;
        var so = new SerializedObject(locomotion);
        so.FindProperty("wheelDrive").objectReferenceValue = drive;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    /// <summary>
    /// Replaces every Cowboy.psd sprite of the player by the PlayerWW.psd sprite of the same layer (same name,
    /// same first bone). Returns the number of renderers changed.
    /// </summary>
    public static int SwapSprites(GameObject root, Sprite[] drawnSprites) {
        var byKey = new Dictionary<string, Sprite>();
        foreach (Sprite sprite in drawnSprites)
            byKey[SpriteKey(sprite)] = sprite;

        int swapped = 0;
        foreach (SpriteRenderer renderer in root.GetComponentsInChildren<SpriteRenderer>(true)) {
            if (renderer.sprite == null || AssetDatabase.GetAssetPath(renderer.sprite) != CowboyDrawingPath)
                continue;
            if (!byKey.TryGetValue(SpriteKey(renderer.sprite), out Sprite replacement)) {
                Debug.LogWarning($"[PlayerWheels] No PlayerWW sprite for {renderer.name} ({renderer.sprite.name}).", renderer);
                continue;
            }

            renderer.sprite = replacement;
            swapped++;
        }

        return swapped;
    }

    /// <summary>
    /// Gives every drawn part the sorting order of its layer in PlayerWW.psd, which leaves a slot for each wheel
    /// between the feet (the cowboy drawing has no such slot).
    /// </summary>
    public static void ApplyDrawingOrder(GameObject root, GameObject drawing) {
        var orders = new Dictionary<Sprite, int>();
        foreach (SpriteRenderer drawn in drawing.GetComponentsInChildren<SpriteRenderer>(true)) {
            if (drawn.sprite != null)
                orders[drawn.sprite] = drawn.sortingOrder;
        }

        foreach (SpriteRenderer renderer in root.GetComponentsInChildren<SpriteRenderer>(true)) {
            if (renderer.sprite != null && orders.TryGetValue(renderer.sprite, out int order))
                renderer.sortingOrder = order;
        }
    }

    /// <summary>
    /// Adds one wheel under the foot it is drawn on: a rigidbody with a circle collider at the drawn wheel
    /// centre, its sprite, and a motorised wheel joint on the foot.
    /// </summary>
    private static WheelJoint2D AddWheel(Transform puppet, GameObject drawing, SpriteRenderer drawnWheel, StringBuilder log) {
        // The foot the wheel is drawn on: the closest foot layer of the drawing.
        SpriteSkin footSkin = null;
        SpriteRenderer drawnFoot = null;
        float best = float.MaxValue;
        Vector2 wheelCircleOffset = OpaqueCircle(drawnWheel.sprite, out float wheelRadius);
        Vector2 wheelDoc = (Vector2)drawnWheel.transform.position + wheelCircleOffset;
        foreach (SpriteSkin skin in puppet.Find("Sprites").GetComponentsInChildren<SpriteSkin>(true)) {
            if (!skin.name.EndsWith("Foot"))
                continue;
            SpriteRenderer drawn = drawing.GetComponentsInChildren<SpriteRenderer>(true)
                .FirstOrDefault(r => r.sprite == skin.GetComponent<SpriteRenderer>().sprite);
            if (drawn == null)
                continue;
            float distance = Vector2.Distance(drawn.transform.position, wheelDoc);
            if (distance < best) {
                best = distance;
                footSkin = skin;
                drawnFoot = drawn;
            }
        }

        if (footSkin == null || footSkin.boneTransforms == null || footSkin.boneTransforms.Length == 0) {
            Debug.LogError("[PlayerWheels] No skinned foot found for a wheel.");
            return null;
        }

        // Drawing position -> foot sprite space -> foot bone space (bind pose) -> world, in the player's pose.
        Transform footBone = footSkin.boneTransforms[0];
        Sprite footSprite = footSkin.GetComponent<SpriteRenderer>().sprite;
        Matrix4x4 bindPose = footSprite.GetBindPoses()[0];
        Vector2 inFootSprite = wheelDoc - (Vector2)drawnFoot.transform.position;
        Vector3 world = footBone.TransformPoint(bindPose.MultiplyPoint3x4(inFootSprite));

        Rigidbody2D footBody = footBone.GetComponent<Rigidbody2D>();
        Collider2D footCollider = footBone.GetComponent<Collider2D>();
        SpriteRenderer footRenderer = footSkin.GetComponent<SpriteRenderer>();
        string side = footSkin.name.Substring(0, 1);

        Transform old = puppet.Find(side + "Wheel");
        if (old != null)
            Object.DestroyImmediate(old.gameObject);

        var wheel = new GameObject(side + "Wheel");
        wheel.layer = footBone.gameObject.layer;
        wheel.tag = footBone.tag;
        wheel.transform.SetParent(puppet, false);
        wheel.transform.position = new Vector3(world.x, world.y, footBone.position.z);

        var body = wheel.AddComponent<Rigidbody2D>();
        body.mass = WheelMass;
        body.gravityScale = footBody.gravityScale;
        body.linearDamping = 0f;
        body.angularDamping = 0.05f;
        body.interpolation = footBody.interpolation;
        body.collisionDetectionMode = footBody.collisionDetectionMode;

        var circle = wheel.AddComponent<CircleCollider2D>();
        // The wheel sits under the puppet, so it inherits the player's scale like the drawing does.
        circle.radius = wheelRadius;
        circle.sharedMaterial = footCollider != null ? footCollider.sharedMaterial : null;

        var art = new GameObject("Sprite");
        art.layer = wheel.layer;
        art.transform.SetParent(wheel.transform, false);
        art.transform.localPosition = -wheelCircleOffset;
        var renderer = art.AddComponent<SpriteRenderer>();
        renderer.sprite = drawnWheel.sprite;
        renderer.sharedMaterial = footRenderer.sharedMaterial;
        renderer.color = footRenderer.color;
        renderer.sortingLayerID = footRenderer.sortingLayerID;
        // As drawn: the wheel just behind its foot (see ApplyDrawingOrder).
        renderer.sortingOrder = drawnWheel.sortingOrder;

        var joint = footBody.gameObject.AddComponent<WheelJoint2D>();
        joint.connectedBody = body;
        joint.enableCollision = false;
        joint.autoConfigureConnectedAnchor = false;
        joint.anchor = footBone.InverseTransformPoint(wheel.transform.position);
        joint.connectedAnchor = Vector2.zero;
        JointSuspension2D suspension = joint.suspension;
        // The suspension angle is measured from the foot (turned about 90 degrees): give it the angle that is
        // vertical in the world in the standing pose, so the wheel can only move up and down, never sideways.
        suspension.angle = VerticalSuspensionAngle(footBone.eulerAngles.z);
        suspension.frequency = SuspensionFrequency;
        suspension.dampingRatio = SuspensionDamping;
        joint.suspension = suspension;
        joint.useMotor = false;

        log.Append($" {wheel.name}(foot={footSkin.name}, radius={circle.radius:F2}, order={renderer.sortingOrder})");
        return joint;
    }

    /// <summary>
    /// Suspension angle (relative to the foot body) that points straight up in the world for a foot turned by
    /// <paramref name="footWorldAngle"/> degrees. Returned in [0, 360).
    /// </summary>
    public static float VerticalSuspensionAngle(float footWorldAngle) {
        return Mathf.Repeat(90f - footWorldAngle, 360f);
    }

    /// <summary>
    /// Centre (sprite space, from the pivot, world units) and radius of the round opaque part of a sprite.
    /// Rows with only a few opaque pixels (stray dots) are ignored.
    /// </summary>
    public static Vector2 OpaqueCircle(Sprite sprite, out float radius) {
        Texture2D texture = sprite.texture;
        RenderTexture target = RenderTexture.GetTemporary(texture.width, texture.height, 0, RenderTextureFormat.ARGB32);
        RenderTexture previous = RenderTexture.active;
        Graphics.Blit(texture, target);
        RenderTexture.active = target;
        Rect rect = sprite.textureRect;
        var readable = new Texture2D((int)rect.width, (int)rect.height, TextureFormat.RGBA32, false);
        readable.ReadPixels(new Rect(rect.x, rect.y, rect.width, rect.height), 0, 0);
        readable.Apply();
        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(target);

        Color32[] pixels = readable.GetPixels32();
        Object.DestroyImmediate(readable);
        int width = (int)rect.width;
        int height = (int)rect.height;
        int minX = width, maxX = -1, minY = height, maxY = -1;
        for (int y = 0; y < height; y++) {
            int count = 0, rowMin = width, rowMax = -1;
            for (int x = 0; x < width; x++) {
                if (pixels[y * width + x].a < OpaqueAlpha)
                    continue;
                count++;
                rowMin = Mathf.Min(rowMin, x);
                rowMax = Mathf.Max(rowMax, x);
            }

            if (count < MinimumRowPixels)
                continue;
            minY = Mathf.Min(minY, y);
            maxY = Mathf.Max(maxY, y);
            minX = Mathf.Min(minX, rowMin);
            maxX = Mathf.Max(maxX, rowMax);
        }

        float ppu = sprite.pixelsPerUnit;
        radius = 0.25f * ((maxX - minX + 1) + (maxY - minY + 1)) / ppu;
        Vector2 centrePixels = new Vector2((minX + maxX + 1) * 0.5f, (minY + maxY + 1) * 0.5f);
        return (centrePixels - (sprite.pivot - sprite.textureRectOffset)) / ppu;
    }

    private static string SpriteKey(Sprite sprite) {
        var bones = sprite.GetBones();
        return sprite.name + "|" + (bones.Length > 0 ? bones[0].name : "-");
    }

    private static string LayerKey(SerializedProperty layers, int index) {
        string name = layers.GetArrayElementAtIndex(index).FindPropertyRelative("m_Name").stringValue;
        int rank = 0;
        for (int j = 0; j < index; j++) {
            if (layers.GetArrayElementAtIndex(j).FindPropertyRelative("m_Name").stringValue == name)
                rank++;
        }

        return name + "#" + rank;
    }

    private static void CopyArray(SerializedProperty source, SerializedProperty destination) {
        destination.arraySize = source.arraySize;
        for (int i = 0; i < source.arraySize; i++)
            CopyValue(source.GetArrayElementAtIndex(i), destination.GetArrayElementAtIndex(i));
    }

    private static void CopyValue(SerializedProperty source, SerializedProperty destination) {
        if (source.isArray && source.propertyType != SerializedPropertyType.String) {
            CopyArray(source, destination);
            return;
        }

        switch (source.propertyType) {
            case SerializedPropertyType.Generic: {
                SerializedProperty child = source.Copy();
                SerializedProperty end = source.GetEndProperty();
                if (!child.Next(true))
                    return;
                while (!SerializedProperty.EqualContents(child, end)) {
                    CopyValue(child, destination.FindPropertyRelative(child.name));
                    if (!child.Next(false))
                        break;
                }

                return;
            }
            case SerializedPropertyType.Integer: destination.longValue = source.longValue; return;
            case SerializedPropertyType.Boolean: destination.boolValue = source.boolValue; return;
            case SerializedPropertyType.Float: destination.doubleValue = source.doubleValue; return;
            case SerializedPropertyType.String: destination.stringValue = source.stringValue; return;
            case SerializedPropertyType.Enum: destination.enumValueIndex = source.enumValueIndex; return;
            default: destination.boxedValue = source.boxedValue; return;
        }
    }
}
