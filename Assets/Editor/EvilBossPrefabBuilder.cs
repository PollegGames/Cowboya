using System;
using System.Collections.Generic;
using System.Linq;
using CowBoya.Robots;
using UnityEditor;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.U2D.Animation;

/// <summary>
/// Builds the Evil Boss prefab from a copy of the player's rig (Cowboy_Player.prefab is only read, never saved)
/// and the user's drawing EvilBoss.psd. The PSD is imported as a flat texture: this tool finds each drawn
/// body part (connected opaque pixels), names it after the matching cowboy layer and puts it on the matching
/// puppet bone. The player's input, brain and movement are replaced by the Evil Boss AI.
/// Menu: Tools/CowBoya/Build Evil Boss. Batch: -executeMethod EvilBossPrefabBuilder.Build
/// </summary>
public static class EvilBossPrefabBuilder {
    public const string PrefabPath = "Assets/Resources/Prefabs/Robots/EvilBoss/EvilBoss.prefab";
    public const string DrawingPath = "Assets/Resources/Prefabs/Robots/EvilBoss/EvilBoss.psd";
    public const string PlayerPrefabPath = "Assets/Resources/Prefabs/Robots/Player/Cowboy_Player.prefab";
    public const string BossPrefabPath = "Assets/Resources/Prefabs/Robots/Boss/BossMony.prefab";
    public const string EnemyManagerPath = "Assets/Resources/Prefabs/Map/EnemyManager.prefab";

    /// <summary>The Evil Boss body (solid colliders, rest pose) is this many times as tall as the Boss body.</summary>
    public const float HeightOverBoss = 1.15f;

    /// <summary>
    /// Highest the drawn Evil Boss may stand (world units, horns included), so it fits under a room's
    /// ceiling with margin: rooms are about 8.6 units from floor to ceiling.
    /// </summary>
    public const float MaxStandingHeight = 7.6f;

    /// <summary>Floor-to-ceiling height of a room (TestingSceneBot rooms), used to check the margin.</summary>
    public const float RoomHeight = 8.6f;

    /// <summary>Every body rigidbody mass is multiplied by this (heavier, harder to push).</summary>
    public const float MassMultiplier = 2f;

    /// <summary>Speed (world units/s) of the hand toward the aim: fast enough for the swing to arm the hitbox.</summary>
    public const float ArmFollowSpeed = 90f;

    /// <summary>Push given by one strike (the player's is 150, 200).</summary>
    public static readonly Vector2 StrikePushForce = new Vector2(400f, 350f);

    /// <summary>How far past the knee (bone units) the shin sprite goes, tucked under the thigh.</summary>
    public const float KneeOverlap = 0.12f;

    private const string EnemyTag = "Enemy";
    private const string EnemyLayerName = "Enemy";
    private const string PlayerTag = "Player";
    private const string PlayerLayerName = "Player";
    private const byte OpaqueAlpha = 128;
    private const int MinimumPartPixels = 120;
    private const int RectPadding = 2;

    /// <summary>
    /// One drawn piece and where it sits in the drawing (normalised figure position, x left to right as seen,
    /// y top to bottom) so it can be recognised. Left/Right are the sides of the drawing as seen.
    /// </summary>
    private readonly struct PartSpec {
        public readonly string SpriteName;
        public readonly Vector2 Expected;

        public PartSpec(string spriteName, float x, float y) {
            SpriteName = spriteName;
            Expected = new Vector2(x, y);
        }
    }

    /// <summary>
    /// A cowboy sprite slot: the cowboy sprite object, the puppet bone it rides and the drawn sprite put there.
    /// A limb slot names its two drawn candidates (left, right): the one on the bone's side is used, laid along
    /// the bone over its collider. A spine slot keeps the drawing's layout.
    /// </summary>
    private readonly struct SlotSpec {
        public readonly string CowboyObject;
        public readonly string Bone;
        public readonly string SpriteOrLeft;
        public readonly string Right;

        public SlotSpec(string cowboyObject, string bone, string spriteOrLeft, string right = null) {
            CowboyObject = cowboyObject;
            Bone = bone;
            SpriteOrLeft = spriteOrLeft;
            Right = right;
        }

        public bool IsLimb => Right != null;
    }

    public const string HornsSprite = "EvilBoss_Horns";

    private static readonly PartSpec[] Parts = {
        new PartSpec("EvilBoss_Head", 0.51f, 0.11f),
        new PartSpec("EvilBoss_Chest", 0.515f, 0.23f),
        new PartSpec("EvilBoss_UpperArm_Left", 0.12f, 0.29f),
        new PartSpec("EvilBoss_UpperArm_Right", 0.91f, 0.31f),
        new PartSpec("EvilBoss_Belly", 0.52f, 0.35f),
        new PartSpec("EvilBoss_Waist", 0.52f, 0.45f),
        new PartSpec("EvilBoss_Forearm_Left", 0.09f, 0.49f),
        new PartSpec("EvilBoss_Forearm_Right", 0.91f, 0.51f),
        new PartSpec("EvilBoss_Hips", 0.50f, 0.555f),
        new PartSpec("EvilBoss_Thigh_Left", 0.40f, 0.69f),
        new PartSpec("EvilBoss_Thigh_Right", 0.64f, 0.70f),
        new PartSpec("EvilBoss_Shin_Left", 0.36f, 0.91f),
        new PartSpec("EvilBoss_Shin_Right", 0.645f, 0.90f),
    };

    /// <summary>The two horns are drawn apart; they become one sprite in the cowboy hat's slot.</summary>
    private static readonly PartSpec HornLeft = new PartSpec(HornsSprite, 0.44f, 0.025f);
    private static readonly PartSpec HornRight = new PartSpec(HornsSprite, 0.59f, 0.025f);

    private static readonly SlotSpec[] Slots = {
        new SlotSpec("Hat", "Head_Bone", HornsSprite),
        new SlotSpec("Head", "Head_Bone", "EvilBoss_Head"),
        new SlotSpec("BodyUp", "Body_Bone", "EvilBoss_Chest"),
        new SlotSpec("BodyLow ", "BodyLow_Bone", "EvilBoss_Belly"),
        new SlotSpec("Torso", "Torso_Bone", "EvilBoss_Waist"),
        new SlotSpec("Hips", "Hips_Bone", "EvilBoss_Hips"),
        new SlotSpec("RArm ", "RArm_Bone", "EvilBoss_UpperArm_Left", "EvilBoss_UpperArm_Right"),
        new SlotSpec("RHand", "RHand_Bone", "EvilBoss_Forearm_Left", "EvilBoss_Forearm_Right"),
        new SlotSpec("LUpArm", "LArm_Bone", "EvilBoss_UpperArm_Left", "EvilBoss_UpperArm_Right"),
        new SlotSpec("LHand", "LHand_Bone", "EvilBoss_Forearm_Left", "EvilBoss_Forearm_Right"),
        new SlotSpec("RUpLeg", "RUpLeg_Bone", "EvilBoss_Thigh_Left", "EvilBoss_Thigh_Right"),
        new SlotSpec("RFoot", "RFoot_Bone", "EvilBoss_Shin_Left", "EvilBoss_Shin_Right"),
        new SlotSpec("LUpLeg", "LUpLeg_Bone", "EvilBoss_Thigh_Left", "EvilBoss_Thigh_Right"),
        new SlotSpec("LFoot", "LFoot_Bone", "EvilBoss_Shin_Left", "EvilBoss_Shin_Right"),
    };

    private sealed class Component2D {
        public int MinX = int.MaxValue;
        public int MinY = int.MaxValue;
        public int MaxX = int.MinValue;
        public int MaxY = int.MinValue;
        public int Pixels;

        public Vector2 Center => new Vector2((MinX + MaxX + 1) * 0.5f, (MinY + MaxY + 1) * 0.5f);
    }

    /// <summary>Slices the drawing, builds the prefab and assigns it to the enemy manager.</summary>
    [MenuItem("Tools/CowBoya/Build Evil Boss")]
    public static void Build() {
        Dictionary<string, RectInt> rects = FindDrawnParts(out int textureHeight);
        GameObject player = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
        try {
            // The Evil Boss walks: no wheel kit from the player.
            PlayerWheelsPrefabBuilder.RemoveWheelKit(player);
            // Nor the boxing gloves.
            PlayerBoxingGlovesBuilder.RemoveGloveKit(player);
            // The cowboy's body is where its bone colliders are (its sprites sit in PSD canvas space and are
            // moved onto the bones by skinning). The drawn body without the horns is fitted onto it.
            Rect cowboyFigure = MeasureCowboyBody(player.transform);
            RectInt evilFigure = Union(rects.Where(pair => pair.Key != HornLeft.SpriteName).Select(pair => pair.Value));
            float worldPerPixel = cowboyFigure.height / evilFigure.height;
            float rootScale = player.transform.localScale.y;
            ApplySlices(rects, rootScale / worldPerPixel);
            Dictionary<string, Sprite> sprites = LoadSprites();
            BuildFromPlayer(player, rects, sprites, cowboyFigure, evilFigure, worldPerPixel);
            PrefabUtility.SaveAsPrefabAsset(player, PrefabPath);
        } finally {
            PrefabUtility.UnloadPrefabContents(player);
        }

        AssignToEnemyManager();
        AssetDatabase.SaveAssets();
        Debug.Log($"[EvilBossPrefabBuilder] Built {PrefabPath}.");
    }

    /// <summary>Rest-pose height of the Boss body (solid colliders), in world units.</summary>
    public static float BossBodyHeight() {
        GameObject boss = AssetDatabase.LoadAssetAtPath<GameObject>(BossPrefabPath);
        return boss != null ? EvilBossBodyMetrics.ColliderHeight(boss) : 6f;
    }

    /// <summary>
    /// Root scale that makes the robot's body <see cref="HeightOverBoss"/> times the Boss's, but never taller
    /// than <see cref="MaxStandingHeight"/> once drawn.
    /// </summary>
    private static float ComputeTargetScale(GameObject root) {
        float scale = root.transform.localScale.y;
        float bodyHeight = EvilBossBodyMetrics.ColliderHeight(root);
        float drawnHeight = EvilBossBodyMetrics.SpriteHeight(root, "EvilBoss_");
        float ratio = BossBodyHeight() * HeightOverBoss / bodyHeight;
        if (drawnHeight > 0f) {
            ratio = Mathf.Min(ratio, MaxStandingHeight / drawnHeight);
        }

        return scale * ratio;
    }

    private static Dictionary<string, RectInt> FindDrawnParts(out int textureHeight) {
        var importer = (TextureImporter)AssetImporter.GetAtPath(DrawingPath);
        if (importer == null) {
            throw new InvalidOperationException($"Missing drawing '{DrawingPath}'.");
        }

        importer.isReadable = true;
        importer.maxTextureSize = 4096;
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Multiple;
        importer.alphaIsTransparency = true;
        importer.SaveAndReimport();

        var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(DrawingPath);
        Color32[] pixels = texture.GetPixels32();
        int width = texture.width;
        int height = texture.height;
        textureHeight = height;
        List<Component2D> components = FindComponents(pixels, width, height)
            .Where(c => c.Pixels >= MinimumPartPixels)
            .ToList();
        if (components.Count < Parts.Length + 1) {
            throw new InvalidOperationException(
                $"Expected at least {Parts.Length + 1} drawn parts in '{DrawingPath}', found {components.Count}: "
                + Describe(components));
        }

        int minX = components.Min(c => c.MinX);
        int maxX = components.Max(c => c.MaxX);
        int minY = components.Min(c => c.MinY);
        int maxY = components.Max(c => c.MaxY);
        Vector2 Normalise(Component2D c) => new Vector2(
            (c.Center.x - minX) / Mathf.Max(1, maxX - minX),
            1f - (c.Center.y - minY) / Mathf.Max(1, maxY - minY));

        var specs = new List<PartSpec>(Parts) { HornLeft, HornRight };
        var pairs = new List<(float Distance, int Spec, int Component)>();
        for (int s = 0; s < specs.Count; s++) {
            for (int c = 0; c < components.Count; c++) {
                pairs.Add((Vector2.Distance(specs[s].Expected, Normalise(components[c])), s, c));
            }
        }

        var specToComponent = new Dictionary<int, int>();
        var usedComponents = new HashSet<int>();
        foreach (var pair in pairs.OrderBy(p => p.Distance)) {
            if (specToComponent.ContainsKey(pair.Spec) || usedComponents.Contains(pair.Component)) {
                continue;
            }

            specToComponent[pair.Spec] = pair.Component;
            usedComponents.Add(pair.Component);
        }

        var rects = new Dictionary<string, RectInt>();
        for (int s = 0; s < specs.Count; s++) {
            Component2D c = components[specToComponent[s]];
            var rect = new RectInt(
                Mathf.Max(0, c.MinX - RectPadding),
                Mathf.Max(0, c.MinY - RectPadding),
                0,
                0);
            rect.xMax = Mathf.Min(width, c.MaxX + 1 + RectPadding);
            rect.yMax = Mathf.Min(height, c.MaxY + 1 + RectPadding);
            rects[specs[s].SpriteName] = rects.TryGetValue(specs[s].SpriteName, out RectInt existing)
                ? UnionPair(existing, rect)
                : rect;
        }

        if (usedComponents.Count != components.Count) {
            Debug.LogWarning("[EvilBossPrefabBuilder] Unused drawn pieces (ignored): "
                + Describe(components.Where((c, i) => !usedComponents.Contains(i))));
        }

        return rects;
    }

    private static List<Component2D> FindComponents(Color32[] pixels, int width, int height) {
        var labels = new bool[pixels.Length];
        var components = new List<Component2D>();
        var stack = new Stack<int>();
        for (int start = 0; start < pixels.Length; start++) {
            if (labels[start] || pixels[start].a < OpaqueAlpha) {
                continue;
            }

            var component = new Component2D();
            labels[start] = true;
            stack.Push(start);
            while (stack.Count > 0) {
                int index = stack.Pop();
                int x = index % width;
                int y = index / width;
                component.Pixels++;
                component.MinX = Mathf.Min(component.MinX, x);
                component.MaxX = Mathf.Max(component.MaxX, x);
                component.MinY = Mathf.Min(component.MinY, y);
                component.MaxY = Mathf.Max(component.MaxY, y);
                TryPush(x - 1, y);
                TryPush(x + 1, y);
                TryPush(x, y - 1);
                TryPush(x, y + 1);
            }

            components.Add(component);
        }

        return components;

        void TryPush(int x, int y) {
            if (x < 0 || y < 0 || x >= width || y >= height) {
                return;
            }

            int index = y * width + x;
            if (labels[index] || pixels[index].a < OpaqueAlpha) {
                return;
            }

            labels[index] = true;
            stack.Push(index);
        }
    }

    private static void ApplySlices(Dictionary<string, RectInt> rects, float pixelsPerUnit) {
        var importer = (TextureImporter)AssetImporter.GetAtPath(DrawingPath);
        importer.spritePixelsPerUnit = pixelsPerUnit;

        var factory = new SpriteDataProviderFactories();
        factory.Init();
        ISpriteEditorDataProvider provider = factory.GetSpriteEditorDataProviderFromObject(importer);
        provider.InitSpriteEditorDataProvider();
        Dictionary<string, GUID> existingIds = provider.GetSpriteRects()
            .GroupBy(r => r.name)
            .ToDictionary(g => g.Key, g => g.First().spriteID);

        SpriteRect[] spriteRects = rects
            .OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => new SpriteRect {
                name = pair.Key,
                rect = new Rect(pair.Value.x, pair.Value.y, pair.Value.width, pair.Value.height),
                alignment = SpriteAlignment.Center,
                pivot = new Vector2(0.5f, 0.5f),
                spriteID = existingIds.TryGetValue(pair.Key, out GUID id) ? id : GUID.Generate()
            })
            .ToArray();
        provider.SetSpriteRects(spriteRects);

        var nameIds = provider.GetDataProvider<ISpriteNameFileIdDataProvider>();
        nameIds?.SetNameFileIdPairs(spriteRects.Select(r => new SpriteNameFileIdPair(r.name, r.spriteID)));
        provider.Apply();

        importer.isReadable = false;
        importer.SaveAndReimport();
    }

    private static Dictionary<string, Sprite> LoadSprites() {
        var sprites = AssetDatabase.LoadAllAssetsAtPath(DrawingPath)
            .OfType<Sprite>()
            .ToDictionary(s => s.name, s => s);
        foreach (PartSpec spec in Parts.Append(HornLeft)) {
            if (!sprites.ContainsKey(spec.SpriteName)) {
                throw new InvalidOperationException($"Sprite '{spec.SpriteName}' was not created in '{DrawingPath}'.");
            }
        }

        return sprites;
    }

    private static Rect MeasureCowboyBody(Transform root) {
        Transform puppet = Find(root, "Cowboy_Puppet");
        bool any = false;
        Rect figure = default;
        foreach (BoxCollider2D box in puppet.GetComponentsInChildren<BoxCollider2D>(true)) {
            if (box.isTrigger || box.GetComponent<Rigidbody2D>() == null || HasAncestor(box.transform, "Cowboy_Master", root)) {
                continue;
            }

            Rect bounds = WorldRect(box.transform, new Bounds(box.offset, box.size));
            figure = any ? Rect.MinMaxRect(
                Mathf.Min(figure.xMin, bounds.xMin), Mathf.Min(figure.yMin, bounds.yMin),
                Mathf.Max(figure.xMax, bounds.xMax), Mathf.Max(figure.yMax, bounds.yMax)) : bounds;
            any = true;
        }

        if (!any) {
            throw new InvalidOperationException("The player puppet has no body colliders to measure.");
        }

        return figure;
    }

    private static void BuildFromPlayer(
        GameObject root,
        Dictionary<string, RectInt> rects,
        Dictionary<string, Sprite> sprites,
        Rect cowboyFigure,
        RectInt evilFigure,
        float worldPerPixel) {
        int enemyLayer = LayerMask.NameToLayer(EnemyLayerName);
        int playerLayer = LayerMask.NameToLayer(PlayerLayerName);
        if (enemyLayer < 0) {
            throw new InvalidOperationException($"Layer '{EnemyLayerName}' does not exist.");
        }

        root.name = "EvilBoss";
        Transform puppet = Find(root.transform, "Cowboy_Puppet");
        Transform spritesRoot = Find(puppet, "Sprites");

        // 1. The user's drawing on the puppet bones (rigid sprites: the drawing has no skin weights).
        Transform hipsBone = FindDeep(puppet, "Hips_Bone", exclude: "Cowboy_Master");
        Vector2 hipsCenter = ColliderCenter(hipsBone);
        RectInt hipsRect = rects["EvilBoss_Hips"];
        float drawingHipsX = hipsRect.x + hipsRect.width * 0.5f;
        foreach (SlotSpec slot in Slots) {
            Transform part = Find(spritesRoot, slot.CowboyObject);
            Transform bone = FindDeep(puppet, slot.Bone, exclude: "Cowboy_Master");
            var renderer = part.GetComponent<SpriteRenderer>();
            SpriteSkin skin = part.GetComponent<SpriteSkin>();
            if (skin != null) {
                UnityEngine.Object.DestroyImmediate(skin);
            }

            float z = part.position.z;
            string spriteName;
            Vector3 world;
            Quaternion rotation;
            if (slot.IsLimb) {
                // Limb: the drawn piece on the bone's side, centred on the bone collider and laid along the
                // bone (the drawing hangs down: its downward axis follows the bone from joint to tip).
                Vector2 boneCenter = ColliderCenter(bone);
                spriteName = boneCenter.x >= hipsCenter.x ? slot.Right : slot.SpriteOrLeft;
                world = new Vector3(boneCenter.x, boneCenter.y, z);
                rotation = Quaternion.Euler(0f, 0f, bone.eulerAngles.z + 90f);
            } else {
                // Spine and head: the drawing's own layout, scaled onto the body and centred on the hips.
                spriteName = slot.SpriteOrLeft;
                RectInt rect = rects[spriteName];
                Vector2 centerPx = new Vector2(rect.x + rect.width * 0.5f, rect.y + rect.height * 0.5f);
                world = new Vector3(
                    hipsCenter.x + (centerPx.x - drawingHipsX) * worldPerPixel,
                    cowboyFigure.yMin + (centerPx.y - evilFigure.y) * worldPerPixel,
                    z);
                rotation = Quaternion.identity;
            }

            renderer.sprite = sprites[spriteName];
            renderer.color = Color.white;
            part.SetParent(bone, false);
            part.position = world;
            part.rotation = rotation;
            part.localScale = Vector3.one;
            part.name = spriteName + "_" + slot.CowboyObject.Trim();
            if (IsShinBone(slot.Bone)) {
                ExtendShinToKnee(part, bone);
            }
        }

        UnityEngine.Object.DestroyImmediate(spritesRoot.gameObject);
        Transform master = FindDeep(puppet, "Cowboy_Master");
        Transform masterSprites = master.Find("Sprites");
        if (masterSprites != null) {
            // Invisible copy of the cowboy drawing skinned to the master bones: not needed.
            UnityEngine.Object.DestroyImmediate(masterSprites.gameObject);
        }

        // 2. Read what the player's components knew before removing them.
        var playerMovement = root.GetComponent<PlayerMovementController>();
        var playerMovementSo = new SerializedObject(playerMovement);
        var bodyReference = (Rigidbody2D)playerMovementSo.FindProperty("bodyReference").objectReferenceValue;
        var faintBodies = new List<Rigidbody2D>();
        SerializedProperty faintList = playerMovementSo.FindProperty("faintRigidbodies2D");
        for (int i = 0; i < faintList.arraySize; i++) {
            if (faintList.GetArrayElementAtIndex(i).objectReferenceValue is Rigidbody2D body) {
                faintBodies.Add(body);
            }
        }

        DestroyComponent<PlayerBrain>(root);
        DestroyComponent<WalkDiagnostics>(root);
        DestroyComponent<PlayerMovementController>(root);
        DestroyComponent<PlayerInputReader>(root);

        // 3. Evil Boss AI on the same rig.
        var input = root.AddComponent<EvilBossInput>();
        var movement = root.AddComponent<EvilBossMovementController>();
        var brain = root.AddComponent<EvilBossBrain>();
        var grabbable = root.AddComponent<EnemyGrabbable>();
        root.AddComponent<PooledEnemy>();

        float targetScale = ComputeTargetScale(root);
        float sizeRatio = targetScale / root.transform.localScale.y;

        var locomotion = root.GetComponent<RobotLocomotionController>();
        var state = root.GetComponent<RobotStateController>();
        var inventory = root.GetComponent<Inventory>();
        var binder = root.GetComponent<SimplePuppetBinder>();
        var arms = root.GetComponent<ArmTargetController>();
        var grab = puppet.GetComponent<CowboyGrabController>();
        var aim = root.GetComponentInChildren<ArcTargetFollower>(true);

        Set(movement, so => {
            so.FindProperty("locomotion").objectReferenceValue = locomotion;
            so.FindProperty("stateController").objectReferenceValue = state;
            so.FindProperty("input").objectReferenceValue = input;
            so.FindProperty("inventory").objectReferenceValue = inventory;
            so.FindProperty("puppetBinder").objectReferenceValue = binder;
            so.FindProperty("bodyReference").objectReferenceValue = bodyReference;
            SerializedProperty list = so.FindProperty("faintRigidbodies2D");
            list.arraySize = faintBodies.Count;
            for (int i = 0; i < faintBodies.Count; i++) {
                list.GetArrayElementAtIndex(i).objectReferenceValue = faintBodies[i];
            }
        });

        Set(locomotion, so => {
            SerializedProperty grounding = so.FindProperty("groundingBody");
            if (grounding.objectReferenceValue == null) {
                grounding.objectReferenceValue = bodyReference;
            }

            so.FindProperty("isPlayerControlled").boolValue = false;
        });

        Set(arms, so => {
            so.FindProperty("inputSource").objectReferenceValue = input;
            so.FindProperty("followSpeed").floatValue = ArmFollowSpeed;
        });

        SerializedObject aimSo = new SerializedObject(aim);
        aimSo.FindProperty("inputSource").objectReferenceValue = input;
        aimSo.FindProperty("radius").floatValue *= sizeRatio;
        aimSo.FindProperty("minReach").floatValue *= sizeRatio;
        aimSo.ApplyModifiedPropertiesWithoutUndo();
        float reach = aim.radius;
        Transform aimOrigin = (Transform)aimSo.FindProperty("reachOrigin").objectReferenceValue;
        if (aimOrigin == null) {
            aimOrigin = aim.circleCenter;
        }

        var aimSprite = aim.GetComponent<SpriteRenderer>();
        if (aimSprite != null) {
            // The player's aim cross is a player-only cue.
            aimSprite.enabled = false;
        }

        Set(grab, so => {
            so.FindProperty("grabRadius").floatValue *= sizeRatio;
            so.FindProperty("throwStrength").floatValue = 14f;
            so.FindProperty("grabbableLayers").intValue = ~(1 << enemyLayer);
        });

        foreach (ToggleBox toggle in root.GetComponentsInChildren<ToggleBox>(true)) {
            // The Evil Boss does not press the factory buttons.
            UnityEngine.Object.DestroyImmediate(toggle.gameObject);
        }

        AttackHitbox[] hitboxes = root.GetComponentsInChildren<AttackHitbox>(true);
        foreach (AttackHitbox hitbox in hitboxes) {
            Set(hitbox, so => {
                so.FindProperty("damage").intValue = EvilBossBrain.DefaultAttackDamage;
                so.FindProperty("pushForce").vector2Value = StrikePushForce;
            });
        }

        Set(brain, so => {
            so.FindProperty("input").objectReferenceValue = input;
            so.FindProperty("movement").objectReferenceValue = movement;
            so.FindProperty("stateController").objectReferenceValue = state;
            so.FindProperty("grabController").objectReferenceValue = grab;
            so.FindProperty("aimOrigin").objectReferenceValue = aimOrigin;
            SerializedProperty list = so.FindProperty("attackHitboxes");
            list.arraySize = hitboxes.Length;
            for (int i = 0; i < hitboxes.Length; i++) {
                list.GetArrayElementAtIndex(i).objectReferenceValue = hitboxes[i];
            }

            so.FindProperty("attackRange").floatValue = reach * 0.9f;
            so.FindProperty("engageDistance").floatValue = reach * 0.6f;
        });

        Set(grabbable, so => {
            so.FindProperty("resistanceType").intValue = (int)EnemyGrabResistanceType.EvilBoss;
        });
        grabbable.ConfigureExtraBehaviours(brain, movement, arms, input);

        var energy = root.GetComponent<EnergyBot>();
        Set(energy, so => so.FindProperty("consumeEnergy").boolValue = false);

        // 4. Bigger, heavier, and an enemy.
        foreach (Rigidbody2D body in root.GetComponentsInChildren<Rigidbody2D>(true)) {
            body.mass *= MassMultiplier;
        }

        foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) {
            if (t.CompareTag(PlayerTag)) {
                t.tag = EnemyTag;
            }

            if (t.gameObject.layer == playerLayer) {
                t.gameObject.layer = enemyLayer;
            }
        }

        root.transform.localScale = new Vector3(targetScale, targetScale, 1f);
    }

    private static bool IsShinBone(string boneName) {
        return boneName == "LFoot_Bone" || boneName == "RFoot_Bone";
    }

    /// <summary>
    /// Stretches every shin sprite of <paramref name="root"/> up to its knee (see <see cref="ExtendShinToKnee"/>).
    /// Safe to run again: the result only depends on the sprite and the bone collider.
    /// </summary>
    public static void ExtendShinsToKnees(GameObject root) {
        foreach (SpriteRenderer renderer in root.GetComponentsInChildren<SpriteRenderer>(true)) {
            Transform bone = renderer.transform.parent;
            if (bone != null && IsShinBone(bone.name) && renderer.sprite != null
                && renderer.sprite.name.StartsWith("EvilBoss_Shin")) {
                ExtendShinToKnee(renderer.transform, bone);
            }
        }
    }

    /// <summary>
    /// The drawn shin is shorter than the shin bone: centred on it, it leaves a gap under the thigh. Its foot
    /// end stays where centring put it and its top is stretched up to the knee (the bone's origin), a little
    /// past it (<see cref="KneeOverlap"/>) so it tucks under the thigh even when the knee bends.
    /// </summary>
    private static void ExtendShinToKnee(Transform part, Transform bone) {
        var renderer = part.GetComponent<SpriteRenderer>();
        BoxCollider2D box = bone.GetComponents<BoxCollider2D>().FirstOrDefault(b => !b.isTrigger);
        if (renderer == null || renderer.sprite == null || box == null) {
            return;
        }

        float length = renderer.sprite.bounds.size.y;
        Vector2 up = part.localRotation * Vector2.up;
        if (Vector2.Dot(-box.offset, up) < 0f) {
            // The drawing's top must point to the knee: never stretch toward the foot.
            return;
        }

        Vector2 foot = box.offset - up * (length * 0.5f);
        float reach = Vector2.Dot(-foot, up) + KneeOverlap;
        Vector2 center = foot + up * (reach * 0.5f);
        part.localPosition = new Vector3(center.x, center.y, part.localPosition.z);
        part.localScale = new Vector3(1f, reach / length, 1f);
    }

    private static void AssignToEnemyManager() {
        GameObject manager = PrefabUtility.LoadPrefabContents(EnemyManagerPath);
        try {
            var spawner = manager.GetComponentInChildren<EnemiesSpawner>(true);
            if (spawner == null) {
                throw new InvalidOperationException($"No EnemiesSpawner in '{EnemyManagerPath}'.");
            }

            Set(spawner, so => so.FindProperty("evilBossPrefab").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
            PrefabUtility.SaveAsPrefabAsset(manager, EnemyManagerPath);
        } finally {
            PrefabUtility.UnloadPrefabContents(manager);
        }
    }

    private static void Set(UnityEngine.Object target, Action<SerializedObject> edit) {
        if (target == null) {
            throw new InvalidOperationException("Missing component while building the Evil Boss.");
        }

        var so = new SerializedObject(target);
        edit(so);
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void DestroyComponent<T>(GameObject go) where T : UnityEngine.Component {
        T component = go.GetComponent<T>();
        if (component != null) {
            UnityEngine.Object.DestroyImmediate(component, true);
        }
    }

    private static Transform Find(Transform root, string path) {
        Transform found = root.Find(path);
        if (found == null) {
            throw new InvalidOperationException($"'{path}' not found under '{root.name}'.");
        }

        return found;
    }

    private static Transform FindDeep(Transform root, string name, string exclude = null) {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) {
            if (t.name != name) {
                continue;
            }

            if (exclude != null && HasAncestor(t, exclude, root)) {
                continue;
            }

            return t;
        }

        throw new InvalidOperationException($"'{name}' not found under '{root.name}'.");
    }

    private static bool HasAncestor(Transform t, string name, Transform stop) {
        for (Transform p = t.parent; p != null && p != stop; p = p.parent) {
            if (p.name == name) {
                return true;
            }
        }

        return false;
    }

    private static Vector2 ColliderCenter(Transform bone) {
        BoxCollider2D box = bone.GetComponents<BoxCollider2D>().FirstOrDefault(b => !b.isTrigger);
        return box != null ? (Vector2)bone.TransformPoint(box.offset) : (Vector2)bone.position;
    }

    private static Rect WorldRect(Transform t, Bounds local) {
        Vector3[] corners = {
            t.TransformPoint(new Vector3(local.min.x, local.min.y, 0f)),
            t.TransformPoint(new Vector3(local.min.x, local.max.y, 0f)),
            t.TransformPoint(new Vector3(local.max.x, local.min.y, 0f)),
            t.TransformPoint(new Vector3(local.max.x, local.max.y, 0f))
        };
        return Rect.MinMaxRect(
            corners.Min(c => c.x), corners.Min(c => c.y), corners.Max(c => c.x), corners.Max(c => c.y));
    }

    private static RectInt Union(IEnumerable<RectInt> rects) {
        RectInt? result = null;
        foreach (RectInt r in rects) {
            result = result.HasValue ? UnionPair(result.Value, r) : r;
        }

        return result ?? default;
    }

    private static RectInt UnionPair(RectInt a, RectInt b) {
        int xMin = Mathf.Min(a.xMin, b.xMin);
        int yMin = Mathf.Min(a.yMin, b.yMin);
        int xMax = Mathf.Max(a.xMax, b.xMax);
        int yMax = Mathf.Max(a.yMax, b.yMax);
        return new RectInt(xMin, yMin, xMax - xMin, yMax - yMin);
    }

    private static string Describe(IEnumerable<Component2D> components) {
        return string.Join("; ", components.Select(c => $"({c.MinX},{c.MinY})-({c.MaxX},{c.MaxY}) px={c.Pixels}"));
    }
}
