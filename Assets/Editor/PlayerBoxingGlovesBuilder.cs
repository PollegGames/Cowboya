using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.U2D;
using UnityEngine.U2D.Animation;

/// <summary>
/// Puts the boxing glove kit in Cowboy_Player: the user's BoxingHand.png drawn over each hand, on the hand bone
/// of the physics puppet (next to the punch hitbox), and the <see cref="RobotBoxingGloves"/> that puts the
/// gloves on or takes them off at run time (Boxing cartridge of the modification machine). Off by default.
/// Menu: Tools/CowBoya/Player Boxing Gloves. Batch: -executeMethod PlayerBoxingGlovesBuilder.Build
/// </summary>
public static class PlayerBoxingGlovesBuilder {
    public const string GloveDrawingPath = "Assets/Resources/Furnitures/BoxingHand.png";
    public const string PlayerPrefabPath = PlayerWheelsPrefabBuilder.PlayerPrefabPath;

    /// <summary>Glove height over the drawn hand height: a glove is a bit bigger than a bare hand.</summary>
    public const float GloveSizeOverHand = 1.1f;

    /// <summary>Gloved hitbox size over the glove drawing (the drawing has a thin outline around it).</summary>
    public const float HitboxOverGlove = 0.95f;

    /// <summary>How much closer to the camera than its forearm a glove is (same sorting order: drawn in front).</summary>
    public const float GloveDepthInFront = 0.01f;

    /// <summary>Adds (or rebuilds) the glove kit in Cowboy_Player, gloves off. Any previous kit is removed first.</summary>
    [MenuItem("Tools/CowBoya/Player Boxing Gloves/Add Glove Kit To Cowboy_Player")]
    public static void Build() {
        Sprite gloveSprite = AssetDatabase.LoadAllAssetsAtPath(GloveDrawingPath).OfType<Sprite>().FirstOrDefault();
        if (gloveSprite == null) {
            Debug.LogError("[BoxingGloves] No sprite in " + GloveDrawingPath + ".");
            return;
        }

        GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
        try {
            var log = new StringBuilder("[BoxingGloves] Glove kit in " + PlayerPrefabPath + ":");
            RemoveGloveKit(root);

            Transform puppet = root.transform.Find("Cowboy_Puppet");
            Transform puppetSprites = puppet != null ? puppet.Find("Sprites") : null;
            if (puppetSprites == null) {
                Debug.LogError("[BoxingGloves] Cowboy_Puppet/Sprites not found.");
                return;
            }

            var gloves = new List<RobotBoxingGloves.Glove>();
            foreach (AttackHitbox hitbox in puppet.GetComponentsInChildren<AttackHitbox>(true)) {
                if (hitbox.transform.parent == null || !hitbox.transform.parent.name.EndsWith("Hand_Bone")) {
                    continue;
                }

                if (TryAddGlove(hitbox, puppetSprites, gloveSprite, log, out RobotBoxingGloves.Glove glove)) {
                    gloves.Add(glove);
                }
            }

            if (gloves.Count != 2) {
                Debug.LogError($"[BoxingGloves] Expected 2 hand hitboxes with their drawn hand, found {gloves.Count}: prefab not saved.");
                return;
            }

            RobotBoxingGloves kit = root.AddComponent<RobotBoxingGloves>();
            var so = new SerializedObject(kit);
            SerializedProperty list = so.FindProperty("gloves");
            list.arraySize = gloves.Count;
            for (int i = 0; i < gloves.Count; i++) {
                SerializedProperty item = list.GetArrayElementAtIndex(i);
                item.FindPropertyRelative("Art").objectReferenceValue = gloves[i].Art;
                item.FindPropertyRelative("Hand").objectReferenceValue = gloves[i].Hand;
                item.FindPropertyRelative("Hitbox").objectReferenceValue = gloves[i].Hitbox;
                item.FindPropertyRelative("BoxOffset").vector2Value = gloves[i].BoxOffset;
                item.FindPropertyRelative("BoxSize").vector2Value = gloves[i].BoxSize;
            }

            so.FindProperty("glovesOn").boolValue = false;
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath, out bool saved);
            log.Append(saved ? " saved" : " NOT SAVED");
            Debug.Log(log.ToString());
        } finally {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    /// <summary>
    /// Removes the glove kit from a robot built from Cowboy_Player (the gloves and their component). Used before
    /// adding the kit again, and by robots copied from the player that fight bare-handed (Evil Boss).
    /// </summary>
    public static void RemoveGloveKit(GameObject root) {
        foreach (RobotBoxingGloves kit in root.GetComponentsInChildren<RobotBoxingGloves>(true)) {
            Object.DestroyImmediate(kit);
        }

        foreach (Transform t in root.GetComponentsInChildren<Transform>(true).ToArray()) {
            if (t != null && t.name.EndsWith("Glove") && t.parent != null && t.parent.name.EndsWith("Hand_Bone")) {
                Object.DestroyImmediate(t.gameObject);
            }
        }
    }

    /// <summary>
    /// Adds a glove on the drawn forearm skinned to the hitbox's hand bone (the "hand" drawing is the whole forearm
    /// rectangle): turned like it (the glove is drawn upright like the forearm, fist down), its cuff on the middle
    /// of the forearm so the upper half of the forearm stays visible, drawn at the forearm's sorting order just in
    /// front of it.
    /// </summary>
    private static bool TryAddGlove(AttackHitbox hitbox, Transform puppetSprites, Sprite gloveSprite, StringBuilder log,
                                    out RobotBoxingGloves.Glove glove) {
        glove = default;
        Transform bone = hitbox.transform.parent;
        SpriteSkin handSkin = puppetSprites.GetComponentsInChildren<SpriteSkin>(true)
            .FirstOrDefault(s => s.name.EndsWith("Hand") && s.boneTransforms != null && s.boneTransforms.Length > 0 && s.boneTransforms[0] == bone);
        if (handSkin == null) {
            Debug.LogError($"[BoxingGloves] No drawn hand skinned to {bone.name}.");
            return false;
        }

        SpriteRenderer hand = handSkin.GetComponent<SpriteRenderer>();
        Sprite handSprite = hand.sprite;
        Matrix4x4 bindPose = handSprite.GetBindPoses()[0];

        Vector3 centre = bindPose.MultiplyPoint3x4(handSprite.bounds.center);
        Vector3 xAxis = bindPose.MultiplyVector(Vector3.right);
        float angle = Mathf.Atan2(xAxis.y, xAxis.x) * Mathf.Rad2Deg;
        float scale = GloveScale(handSprite.bounds.size.y * xAxis.magnitude, gloveSprite.bounds.size.y);
        // Down the drawn forearm (towards the fist), in the bone's frame.
        Vector2 down = ((Vector2)bindPose.MultiplyVector(Vector3.down)).normalized;
        Vector2 gloveCentre = CuffOnMiddle(centre, down, gloveSprite.bounds.size.y * scale);

        string side = hitbox.name.Substring(0, 1);
        var art = new GameObject(side + "Glove");
        art.layer = bone.gameObject.layer;
        art.transform.SetParent(bone, false);
        // Same sorting order as the forearm, a bit closer to the camera: drawn over it.
        art.transform.localPosition = new Vector3(gloveCentre.x, gloveCentre.y, -GloveDepthInFront);
        art.transform.localRotation = Quaternion.Euler(0f, 0f, angle);
        art.transform.localScale = new Vector3(scale, scale, 1f);

        var renderer = art.AddComponent<SpriteRenderer>();
        renderer.sprite = gloveSprite;
        renderer.sharedMaterial = hand.sharedMaterial;
        renderer.color = hand.color;
        renderer.sortingLayerID = hand.sortingLayerID;
        renderer.sortingOrder = hand.sortingOrder;
        // The thumb is drawn on the right of the glove: mirror the glove whose thumb would point away from the body.
        Transform hips = bone.root.Find("Cowboy_Puppet/Hips_Bone");
        renderer.flipX = hips != null && ThumbPointsOutward(art.transform.right, art.transform.position - hips.position);
        art.SetActive(false);

        glove = new RobotBoxingGloves.Glove {
            Art = art,
            Hand = hand,
            Hitbox = hitbox,
            BoxOffset = (Vector2)gloveSprite.bounds.center * scale,
            BoxSize = (Vector2)gloveSprite.bounds.size * (scale * HitboxOverGlove),
        };

        log.Append($" {art.name}(bone={bone.name}, hand={hand.name}, scale={scale:F2}, order={renderer.sortingOrder})");
        return true;
    }

    /// <summary>
    /// True when the glove's drawn thumb (its right side, <paramref name="gloveRight"/>) points away from the body,
    /// <paramref name="fromBody"/> going from the hips to the glove (only the horizontal part counts).
    /// </summary>
    public static bool ThumbPointsOutward(Vector2 gloveRight, Vector2 fromBody) {
        return gloveRight.x * fromBody.x > 0f;
    }

    /// <summary>
    /// Centre of a glove of length <paramref name="gloveLength"/> whose cuff (top of the drawing) sits on
    /// <paramref name="forearmMiddle"/>: the glove hangs down the forearm along <paramref name="down"/>.
    /// </summary>
    public static Vector2 CuffOnMiddle(Vector2 forearmMiddle, Vector2 down, float gloveLength) {
        return forearmMiddle + down.normalized * (gloveLength * 0.5f);
    }

    /// <summary>Scale that gives the glove drawing <see cref="GloveSizeOverHand"/> times the drawn hand height.</summary>
    public static float GloveScale(float handHeight, float gloveHeight) {
        return gloveHeight > 0f ? GloveSizeOverHand * handHeight / gloveHeight : 1f;
    }
}
