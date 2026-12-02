using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Builds the gear economy assets: the gear pickup, the robot loot settings and the battery machine.
/// Run from the menu (Cowboya/Economy/Bake Economy Assets) or in batch mode with
/// -executeMethod EconomyPrefabBaker.BakeAll. Re-running overwrites the three assets.
/// The gear uses the user's gear drawing. The battery machine art is placeholder geometry only
/// (plain-colored mesh quads, no generated image): replace it by assigning the final drawing's
/// material to "Body_Placeholder" and to each "BuyButton_N/Art_Placeholder".
/// </summary>
public static class EconomyPrefabBaker {
    public const string GearPrefabPath = "Assets/Resources/Prefabs/IntereableObjects/Gear.prefab";
    public const string LootSettingsPath = "Assets/Resources/Gameplay/RobotLootSettings.asset";
    public const string BatteryMachinePrefabPath = "Assets/Resources/Prefabs/Map/Basic/Machines/BatteryMachine.prefab";
    public const string DroppedBatteryPrefabPath = "Assets/Resources/Prefabs/IntereableObjects/Battery+10.prefab";
    public const string PlaceholderMaterialFolder = "Assets/Materials and Shaders/Materials/BatteryMachine";
    public const string BodyMaterialPath = PlaceholderMaterialFolder + "/BatteryMachineBody_Placeholder.mat";
    public const string ButtonMaterialPath = PlaceholderMaterialFolder + "/BatteryMachineButton_Placeholder.mat";

    // The user's gear drawing, on a room canvas; its importer slices the gear into one sprite.
    private const string GearTexturePath = "Assets/Resources/Furnitures/GearValueCollectible.png";

    private const float GearWorldSize = 0.45f;
    private const float GearColliderRadius = 0.18f;
    private const float MachineBodyWidth = 3.2f;
    private const float MachineBodyHeight = 2f;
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
        Material bodyMaterial = EnsurePlaceholderMaterial(BodyMaterialPath, new Color(0.45f, 0.48f, 0.52f, 1f));
        Material buttonMaterial = EnsurePlaceholderMaterial(ButtonMaterialPath, new Color(0.95f, 0.75f, 0.2f, 1f));

        var root = new GameObject("BatteryMachine");
        try {
            BatteryMachine machine = root.AddComponent<BatteryMachine>();
            machine.SetOffers(BatteryMachine.DefaultOffers);

            // Body slightly behind the buttons (bigger Z is farther from the camera).
            CreateQuad(root.transform, "Body_Placeholder", new Vector3(0f, MachineBodyHeight * 0.5f, 0.05f),
                new Vector2(MachineBodyWidth, MachineBodyHeight), bodyMaterial);

            int count = BatteryMachine.DefaultOffers.Length;
            for (int i = 0; i < count; i++) {
                BatteryOffer offer = BatteryMachine.DefaultOffers[i];
                float x = (i - (count - 1) * 0.5f) * ButtonSpacing;
                CreateButton(root.transform, machine, i, offer, x, buttonMaterial);
            }

            PrefabUtility.SaveAsPrefabAsset(root, BatteryMachinePrefabPath);
        } finally {
            Object.DestroyImmediate(root);
        }
    }

    private static void CreateButton(Transform parent, BatteryMachine machine, int index, BatteryOffer offer, float x, Material material) {
        var button = new GameObject($"BuyButton_{index}");
        button.transform.SetParent(parent, false);
        button.transform.localPosition = new Vector3(x, ButtonHeight, 0f);

        // Taller for bigger batteries so the four buttons read apart before the real drawing exists.
        float height = ButtonWorldWidth * (0.8f + 0.2f * index);
        MeshRenderer art = CreateQuad(button.transform, "Art_Placeholder", Vector3.zero,
            new Vector2(ButtonWorldWidth * 0.7f, height), material);

        CircleCollider2D trigger = button.AddComponent<CircleCollider2D>();
        trigger.isTrigger = true;
        trigger.radius = ButtonWorldWidth * 0.5f;

        button.AddComponent<ToggleButton>();
        BatteryMachineButton buy = button.AddComponent<BatteryMachineButton>();
        buy.Configure(machine, index, art);

        var label = new GameObject("PriceLabel");
        label.transform.SetParent(button.transform, false);
        label.transform.localPosition = new Vector3(0f, PriceLabelHeight - ButtonHeight, -0.01f);
        TextMeshPro text = label.AddComponent<TextMeshPro>();
        text.text = $"+{offer.Energy:0}\n{offer.Price} G";
        text.fontSize = 2f;
        text.alignment = TextAlignmentOptions.Center;
        text.color = Color.white;
        text.rectTransform.sizeDelta = new Vector2(ButtonSpacing, 0.6f);
        text.sortingOrder = MachineSortingOrder + 2;
    }

    /// <summary>Plain quad mesh (Unity built-in, faces the camera) scaled to <paramref name="size"/>.</summary>
    private static MeshRenderer CreateQuad(Transform parent, string name, Vector3 localPosition, Vector2 size, Material material) {
        var quad = new GameObject(name);
        quad.transform.SetParent(parent, false);
        quad.transform.localPosition = localPosition;
        quad.transform.localScale = new Vector3(size.x, size.y, 1f);
        quad.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
        MeshRenderer renderer = quad.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return renderer;
    }

    /// <summary>Untextured opaque material (URP Lit, like the machine materials), created once and recolored on rebake.</summary>
    private static Material EnsurePlaceholderMaterial(string path, Color color) {
        if (!AssetDatabase.IsValidFolder(PlaceholderMaterialFolder))
            AssetDatabase.CreateFolder("Assets/Materials and Shaders/Materials", "BatteryMachine");

        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null) {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
                shader = Shader.Find("Standard");
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }

        if (material.HasProperty("_BaseColor"))
            material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Color"))
            material.SetColor("_Color", color);
        EditorUtility.SetDirty(material);
        return material;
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
