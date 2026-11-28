using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Builds the gear economy assets: the gear pickup, the robot loot settings and the battery machine.
/// Run from the menu (Cowboya/Economy/Bake Economy Assets) or in batch mode with
/// -executeMethod EconomyPrefabBaker.BakeAll. Re-running overwrites the three assets.
/// The battery machine art is a placeholder (battery icon body + battery sprites as buttons).
/// </summary>
public static class EconomyPrefabBaker {
    public const string GearPrefabPath = "Assets/Resources/Prefabs/IntereableObjects/Gear.prefab";
    public const string LootSettingsPath = "Assets/Resources/Gameplay/RobotLootSettings.asset";
    public const string BatteryMachinePrefabPath = "Assets/Resources/Prefabs/Map/Basic/Machines/BatteryMachine.prefab";
    public const string DroppedBatteryPrefabPath = "Assets/Resources/Prefabs/IntereableObjects/Battery+10.prefab";

    private const string GearTexturePath = "Assets/Materials and Shaders/Materials/Icons/Gears.png";
    private const string MachineBodyTexturePath = "Assets/Materials and Shaders/Materials/Icons/BatteryCharging.png";
    private static readonly string[] BatteryButtonTexturePaths = {
        "Assets/Resources/Tools/Battery10.png",
        "Assets/Resources/Tools/Battery20.png",
        "Assets/Resources/Tools/Battery30.png",
        "Assets/Resources/Tools/Battery40.png",
    };

    private const float GearWorldSize = 0.45f;
    private const float GearColliderRadius = 0.18f;
    private const float MachineBodyWidth = 3.2f;
    private const float ButtonWorldWidth = 0.6f;
    private const float ButtonSpacing = 0.75f;
    private const float ButtonHeight = 1.05f;
    private const float PriceLabelHeight = 0.45f;
    private const int MachineSortingOrder = 5;

    [MenuItem("Cowboya/Economy/Bake Economy Assets")]
    public static void BakeAll() {
        GearPickup gear = BakeGearPrefab();
        BakeLootSettings(gear);
        BakeBatteryMachinePrefab();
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

    private static void BakeBatteryMachinePrefab() {
        var root = new GameObject("BatteryMachine");
        try {
            BatteryMachine machine = root.AddComponent<BatteryMachine>();
            machine.SetOffers(BatteryMachine.DefaultOffers);

            // Placeholder body, slightly behind the buttons (bigger Z is farther from the camera).
            var bodyObject = new GameObject("Body_Placeholder");
            bodyObject.transform.SetParent(root.transform, false);
            bodyObject.transform.localPosition = new Vector3(0f, 1f, 0.05f);
            SpriteRenderer body = bodyObject.AddComponent<SpriteRenderer>();
            body.sprite = LoadSprite(MachineBodyTexturePath);
            body.color = new Color(0.75f, 0.78f, 0.8f, 1f);
            body.sortingOrder = MachineSortingOrder;
            ScaleToWidth(bodyObject.transform, body.sprite, MachineBodyWidth);

            int count = BatteryMachine.DefaultOffers.Length;
            for (int i = 0; i < count; i++) {
                BatteryOffer offer = BatteryMachine.DefaultOffers[i];
                float x = (i - (count - 1) * 0.5f) * ButtonSpacing;
                CreateButton(root.transform, machine, i, offer, x);
            }

            PrefabUtility.SaveAsPrefabAsset(root, BatteryMachinePrefabPath);
        } finally {
            Object.DestroyImmediate(root);
        }
    }

    private static void CreateButton(Transform parent, BatteryMachine machine, int index, BatteryOffer offer, float x) {
        var button = new GameObject($"BuyButton_{index}");
        button.transform.SetParent(parent, false);
        button.transform.localPosition = new Vector3(x, ButtonHeight, 0f);

        var art = new GameObject("Art");
        art.transform.SetParent(button.transform, false);
        SpriteRenderer renderer = art.AddComponent<SpriteRenderer>();
        string texturePath = index < BatteryButtonTexturePaths.Length ? BatteryButtonTexturePaths[index] : BatteryButtonTexturePaths[0];
        renderer.sprite = LoadSprite(texturePath);
        renderer.sortingOrder = MachineSortingOrder + 1;
        ScaleToWidth(art.transform, renderer.sprite, ButtonWorldWidth);

        CircleCollider2D trigger = button.AddComponent<CircleCollider2D>();
        trigger.isTrigger = true;
        trigger.radius = ButtonWorldWidth * 0.5f;

        button.AddComponent<ToggleButton>();
        BatteryMachineButton buy = button.AddComponent<BatteryMachineButton>();
        buy.Configure(machine, index, renderer);

        var label = new GameObject("PriceLabel");
        label.transform.SetParent(button.transform, false);
        label.transform.localPosition = new Vector3(0f, PriceLabelHeight - ButtonHeight, 0f);
        TextMeshPro text = label.AddComponent<TextMeshPro>();
        text.text = $"+{offer.Energy:0}\n{offer.Price} G";
        text.fontSize = 2f;
        text.alignment = TextAlignmentOptions.Center;
        text.color = Color.white;
        text.rectTransform.sizeDelta = new Vector2(ButtonSpacing, 0.6f);
        text.sortingOrder = MachineSortingOrder + 2;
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
