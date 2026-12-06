using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Builds the gear economy assets: the gear pickup and the robot loot settings (the battery machine has
/// its own baker, <see cref="BatteryMachinePrefabBaker"/>).
/// Run from the menu (Cowboya/Economy/Bake Economy Assets) or in batch mode with
/// -executeMethod EconomyPrefabBaker.BakeAll. Re-running overwrites both assets.
/// The gear uses the user's gear drawing.
/// </summary>
public static class EconomyPrefabBaker {
    public const string GearPrefabPath = "Assets/Resources/Prefabs/IntereableObjects/Gear.prefab";
    public const string LootSettingsPath = "Assets/Resources/Gameplay/RobotLootSettings.asset";
    public const string DroppedBatteryPrefabPath = "Assets/Resources/Prefabs/IntereableObjects/Battery+10.prefab";

    // The user's gear drawing, on a room canvas; its importer slices the gear into one sprite.
    private const string GearTexturePath = "Assets/Resources/Furnitures/GearValueCollectible.png";

    private const float GearWorldSize = 0.8f; // A_Corriger 32: bigger gears (was 0.45).
    private const float GearColliderRadius = 0.32f;
    private const int MachineSortingOrder = 5;

    [MenuItem("Cowboya/Economy/Bake Economy Assets")]
    public static void BakeAll() {
        GearPickup gear = BakeGearPrefab();
        BakeLootSettings(gear);
        AssetDatabase.SaveAssets();
        Debug.Log($"[{nameof(EconomyPrefabBaker)}] Economy assets baked.");
    }

    private static GearPickup BakeGearPrefab() {
        var root = new GameObject("Gear");
        try {
            int layer = LayerMask.NameToLayer("Battery");
            root.layer = layer >= 0 ? layer : 0;

            var art = new GameObject("Art");
            art.layer = root.layer;
            art.transform.SetParent(root.transform, false);
            SpriteRenderer renderer = art.AddComponent<SpriteRenderer>();
            renderer.sprite = LoadSprite(GearTexturePath);
            renderer.sortingOrder = MachineSortingOrder;
            ScaleToWidth(art.transform, renderer.sprite, GearWorldSize);

            Rigidbody2D body = root.AddComponent<Rigidbody2D>();
            body.bodyType = RigidbodyType2D.Dynamic;
            body.mass = 0.2f;
            body.gravityScale = 1f;
            body.linearDamping = 0.5f;
            body.angularDamping = 0.5f;

            CircleCollider2D collider = root.AddComponent<CircleCollider2D>();
            collider.radius = GearColliderRadius;

            GearPickup pickup = root.AddComponent<GearPickup>();
            pickup.Configure(1, 2.5f, 0.35f, 9f, 0.4f);

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, GearPrefabPath);
            return saved.GetComponent<GearPickup>();
        } finally {
            Object.DestroyImmediate(root);
        }
    }

    private static void BakeLootSettings(GearPickup gear) {
        RobotLootSettings settings = AssetDatabase.LoadAssetAtPath<RobotLootSettings>(LootSettingsPath);
        if (settings == null) {
            settings = ScriptableObject.CreateInstance<RobotLootSettings>();
            AssetDatabase.CreateAsset(settings, LootSettingsPath);
        }

        BatteryPickup battery = AssetDatabase.LoadAssetAtPath<BatteryPickup>(DroppedBatteryPrefabPath);
        settings.Configure(
            gear,
            battery,
            RobotLootSettings.DefaultMinGears,
            RobotLootSettings.DefaultMaxGears,
            RobotLootSettings.DefaultBossGearMultiplier,
            RobotLootSettings.DefaultBatteryDropChance);
        EditorUtility.SetDirty(settings);
    }

    private static Sprite LoadSprite(string texturePath) {
        Sprite sprite = AssetDatabase.LoadAllAssetsAtPath(texturePath).OfType<Sprite>().FirstOrDefault();
        if (sprite == null)
            Debug.LogWarning($"[{nameof(EconomyPrefabBaker)}] No sprite in '{texturePath}'.");
        return sprite;
    }

    private static void ScaleToWidth(Transform target, Sprite sprite, float worldWidth) {
        if (sprite == null || sprite.bounds.size.x <= 0f)
            return;

        float scale = worldWidth / sprite.bounds.size.x;
        target.localScale = new Vector3(scale, scale, 1f);
    }
}
