using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Builds the battery vending machine around the user's drawing (Resources/Furnitures/BatteriesVendorMachine.png,
/// 1920 x 1334 room canvas, same convention as WorkingMachineOn.png):
/// - body: copy of the WorkingDesk body (room plane, without its WarpMeshXYSkew: static like the rest machine) with a copy of its material
///   (same tiling/offset) showing the vending machine drawing;
/// - <see cref="BatteryMachine"/> with the Battery+10..+40 prefabs, four invisible button zones on the drawn
///   buttons 1-4, the four Battery+N drawings in its window (decoration only) and the hatch (bottom left) where bought batteries appear;
/// - placed once in ROOM_resting (rest room), slid right until it covers neither the rest machine nor the
///   collector spawn; removed from the rooms of earlier bakes (ROOM_Furnace).
/// Menu Cowboya/Economy/Bake Battery Machine, or batch mode: -executeMethod BatteryMachinePrefabBaker.Bake.
/// Re-running rebuilds the prefab and re-places the room instance.
/// </summary>
public static class BatteryMachinePrefabBaker {
    public const string PrefabPath = "Assets/Resources/Prefabs/Map/Basic/Machines/BatteryMachine.prefab";
    public const string BodySourcePrefabPath = "Assets/Resources/Prefabs/Map/Basic/Machines/WorkingDesk.prefab";
    public const string BodyTemplateMaterialPath = "Assets/Materials and Shaders/Materials/WorkingDeskOn.mat";
    public const string DrawingPath = "Assets/Resources/Furnitures/BatteriesVendorMachine.png";
    public const string BodyMaterialPath = "Assets/Materials and Shaders/Materials/BatteriesVendorMachine.mat";
    public const string FeedbackMaterialPath = "Assets/Materials and Shaders/Materials/BatteriesVendorButtonFeedback.mat";
    public const string OldPlaceholderFolder = "Assets/Materials and Shaders/Materials/BatteryMachine";
    /// <summary>Rest room: where robots recharge, the machine sells energy.</summary>
    public const string RoomPath = "Assets/Resources/Prefabs/Map/ROOM_resting.prefab";
    /// <summary>Rooms where an earlier bake placed the machine; it is removed from them.</summary>
    public static readonly string[] FormerRoomPaths = { "Assets/Resources/Prefabs/Map/ROOM_Furnace.prefab" };
    public const string RoomInstanceName = "BatteryMachine";

    /// <summary>A drawing already in the room, by texture name, with its horizontal extent as texture fractions.</summary>
    private readonly struct RoomArt {
        public readonly string TextureName;
        public readonly float Left;
        public readonly float Right;

        public RoomArt(string textureName, float leftPixel, float rightPixel, float textureWidth) {
            TextureName = textureName;
            Left = leftPixel / textureWidth;
            Right = rightPixel / textureWidth;
        }
    }

    /// <summary>Drawings the vending machine must not cover in the rest room (bounds measured on the PNGs).</summary>
    private static readonly RoomArt[] ArtToAvoid = {
        new RoomArt("RestingMachineOn", 920f, 1232f, 2360f),
        new RoomArt("RestingMachineOff", 920f, 1232f, 2360f),
        new RoomArt("SpawnCollectorBackground", 1340f, 1484f, 2360f),
        new RoomArt("SpawnCollectorTop", 1348f, 1480f, 2360f),
        new RoomArt("SpawnCollectorBottom", 1344f, 1480f, 2360f),
    };

    public static readonly string[] BatteryPrefabPaths = {
        "Assets/Resources/Prefabs/IntereableObjects/Battery+10.prefab",
        "Assets/Resources/Prefabs/IntereableObjects/Battery+20.prefab",
        "Assets/Resources/Prefabs/IntereableObjects/Battery+30.prefab",
        "Assets/Resources/Prefabs/IntereableObjects/Battery+40.prefab",
    };

    /// <summary>Room-local position: WorkingDesk's in ROOM_Work (same canvas), at machine depth 0.2 (actors: 0.35).</summary>
    private static readonly Vector3 RoomLocalPosition = new Vector3(1.39028f, 0.2f, -0.85f);
    /// <summary>Vending machine drawing extent in BatteriesVendorMachine.png (1920 wide).</summary>
    private const float VendorArtLeft = 1100f / 1920f;
    private const float VendorArtRight = 1244f / 1920f;
    private const float ArtMiddleY = 0.5f;
    /// <summary>Gap kept between another drawing and the vending machine drawing (world units).</summary>
    private const float GapToOtherArt = 0.5f;

    [MenuItem("Cowboya/Economy/Bake Battery Machine")]
    public static void Bake() {
        if (EditorApplication.isPlaying) {
            Debug.LogWarning($"[{nameof(BatteryMachinePrefabBaker)}] Stop Play mode first.");
            return;
        }

        if (!BakePrefab())
            return;

        PlaceInRoom();
        DeleteOldPlaceholders();
        AssetDatabase.SaveAssets();
        Debug.Log($"[{nameof(BatteryMachinePrefabBaker)}] Battery machine baked.");
    }

    /// <summary>
    /// Rebuilds only the prefab, without re-placing it in ROOM_resting (the room instance follows the prefab).
    /// Batch mode: -executeMethod BatteryMachinePrefabBaker.BakePrefabOnly.
    /// </summary>
    [MenuItem("Cowboya/Economy/Bake Battery Machine (Prefab Only)")]
    public static void BakePrefabOnly() {
        if (EditorApplication.isPlaying) {
            Debug.LogWarning($"[{nameof(BatteryMachinePrefabBaker)}] Stop Play mode first.");
            return;
        }

        if (!BakePrefab())
            return;

        AssetDatabase.SaveAssets();
        Debug.Log($"[{nameof(BatteryMachinePrefabBaker)}] Battery machine prefab baked.");
    }

    private static bool BakePrefab() {
        GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(BodySourcePrefabPath);
        Texture2D drawing = AssetDatabase.LoadAssetAtPath<Texture2D>(DrawingPath);
        Material template = AssetDatabase.LoadAssetAtPath<Material>(BodyTemplateMaterialPath);
        if (source == null || drawing == null || template == null) {
            Debug.LogError($"[{nameof(BatteryMachinePrefabBaker)}] Missing body source, drawing or template material.");
            return false;
        }

        Material bodyMaterial = EnsureBodyMaterial(template, drawing);
        Material feedbackMaterial = EnsureFeedbackMaterial();

        GameObject root = Object.Instantiate(source);
        try {
            root.name = "BatteryMachine";
            for (int i = root.transform.childCount - 1; i >= 0; i--)
                Object.DestroyImmediate(root.transform.GetChild(i).gameObject);
            foreach (Component component in root.GetComponents<Component>()) {
                if (component != null && component.GetType().Name == "FactoryMachine")
                    Object.DestroyImmediate(component);
            }

            root.GetComponent<MeshRenderer>().sharedMaterial = bodyMaterial;
            // Static like the rest machine next to it: a warped body would slide behind the rest arch in game.
            WarpMeshXYSkew warp = root.GetComponent<WarpMeshXYSkew>();
            if (warp != null)
                Object.DestroyImmediate(warp);
            RebuildProBuilderMesh(root);

            BatteryMachine machine = root.AddComponent<BatteryMachine>();
            machine.SetOffers(LoadOffers());
            machine.Configure(null, feedbackMaterial);
            if (!machine.TryBuildLayout(logFailures: true)) {
                Debug.LogError($"[{nameof(BatteryMachinePrefabBaker)}] Could not place the buttons on the drawing.");
                return false;
            }

            // ProBuilder rebuilds the body mesh when the prefab loads; do not save the generated one.
            root.GetComponent<MeshFilter>().sharedMesh = null;
            MeshCollider meshCollider = root.GetComponent<MeshCollider>();
            if (meshCollider != null)
                meshCollider.sharedMesh = null;

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            return true;
        } finally {
            Object.DestroyImmediate(root);
        }
    }

    /// <summary>The default offers with the user's Battery+N prefabs.</summary>
    public static BatteryOffer[] LoadOffers() {
        var offers = (BatteryOffer[])BatteryMachine.DefaultOffers.Clone();
        for (int i = 0; i < offers.Length && i < BatteryPrefabPaths.Length; i++)
            offers[i].Prefab = AssetDatabase.LoadAssetAtPath<BatteryPickup>(BatteryPrefabPaths[i]);
        return offers;
    }

    private static void PlaceInRoom() {
        foreach (string formerRoom in FormerRoomPaths)
            RemoveFromRoom(formerRoom);

        GameObject machinePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        GameObject room = PrefabUtility.LoadPrefabContents(RoomPath);
        try {
            // Re-placed on every bake: drops the overrides of earlier layouts (warp component).
            foreach (BatteryMachine existing in room.GetComponentsInChildren<BatteryMachine>(true)) {
                GameObject instance = PrefabUtility.GetOutermostPrefabInstanceRoot(existing.gameObject);
                Object.DestroyImmediate(instance != null ? instance : existing.gameObject);
            }

            Transform restMachine = FindPrefabInstance(room, "RestingDesk");
            Transform parent = restMachine != null ? restMachine.parent : room.transform;
            var vendor = (GameObject)PrefabUtility.InstantiatePrefab(machinePrefab, parent);
            vendor.name = RoomInstanceName;
            vendor.transform.localRotation = Quaternion.identity;
            vendor.transform.localPosition = RoomLocalPosition;
            vendor.transform.localScale = Vector3.one;

            KeepClearOfOtherArt(room, vendor);
            PrefabUtility.SaveAsPrefabAsset(room, RoomPath);
            Debug.Log($"[{nameof(BatteryMachinePrefabBaker)}] Battery machine placed in {RoomPath} at {vendor.transform.localPosition}.");
        } finally {
            PrefabUtility.UnloadPrefabContents(room);
        }
    }

    private static void RemoveFromRoom(string roomPath) {
        GameObject room = PrefabUtility.LoadPrefabContents(roomPath);
        try {
            BatteryMachine[] machines = room.GetComponentsInChildren<BatteryMachine>(true);
            if (machines.Length == 0)
                return;

            foreach (BatteryMachine machine in machines) {
                GameObject instance = PrefabUtility.GetOutermostPrefabInstanceRoot(machine.gameObject);
                Object.DestroyImmediate(instance != null ? instance : machine.gameObject);
            }

            PrefabUtility.SaveAsPrefabAsset(room, roomPath);
            Debug.Log($"[{nameof(BatteryMachinePrefabBaker)}] Battery machine removed from {roomPath}.");
        } finally {
            PrefabUtility.UnloadPrefabContents(room);
        }
    }

    /// <summary>
    /// Slides the machine right until its drawing clears every other drawing of <see cref="ArtToAvoid"/> in the room
    /// (each found by its texture and mapped through its own mesh and material).
    /// </summary>
    private static void KeepClearOfOtherArt(GameObject room, GameObject vendor) {
        var occupied = new System.Collections.Generic.List<Vector2>();
        foreach (MeshRenderer renderer in room.GetComponentsInChildren<MeshRenderer>(true)) {
            if (renderer.gameObject == vendor || renderer.transform.IsChildOf(vendor.transform))
                continue;

            Texture texture = MainTexture(renderer.sharedMaterial);
            if (texture == null)
                continue;

            foreach (RoomArt art in ArtToAvoid) {
                if (texture.name != art.TextureName)
                    continue;
                if (TryArtExtent(renderer.gameObject, art.Left, art.Right, out Vector2 extent)) {
                    occupied.Add(extent);
                    Debug.Log($"[{nameof(BatteryMachinePrefabBaker)}] '{art.TextureName}' on '{renderer.name}' covers x {extent.x:0.00}..{extent.y:0.00}.");
                }
            }
        }

        if (!TryArtExtent(vendor, VendorArtLeft, VendorArtRight, out Vector2 vendorExtent)) {
            Debug.LogWarning($"[{nameof(BatteryMachinePrefabBaker)}] Could not measure the vending machine drawing; check the placement by eye.");
            return;
        }

        float shift = 0f;
        for (int pass = 0; pass < occupied.Count + 1; pass++) {
            bool moved = false;
            foreach (Vector2 extent in occupied) {
                float left = vendorExtent.x + shift;
                float right = vendorExtent.y + shift;
                if (right + GapToOtherArt > extent.x && left - GapToOtherArt < extent.y) {
                    shift = extent.y + GapToOtherArt - vendorExtent.x;
                    moved = true;
                }
            }

            if (!moved)
                break;
        }

        vendor.transform.position += Vector3.right * shift;
        Debug.Log($"[{nameof(BatteryMachinePrefabBaker)}] Vending machine drawing x {vendorExtent.x + shift:0.00}..{vendorExtent.y + shift:0.00} (shift {shift:0.00}).");
    }

    /// <summary>World x range of a drawing's horizontal extent on a machine body (left, right).</summary>
    private static bool TryArtExtent(GameObject body, float leftFraction, float rightFraction, out Vector2 extent) {
        extent = Vector2.zero;
        MeshFilter filter = body.GetComponent<MeshFilter>();
        bool built = RebuildProBuilderMesh(body);
        MachineArtCanvas canvas = MachineArtCanvas.FromBody(body);
        bool found = false;
        if (canvas != null
            && canvas.TryGetPoint(new Vector2(leftFraction, ArtMiddleY), out Vector3 left)
            && canvas.TryGetPoint(new Vector2(rightFraction, ArtMiddleY), out Vector3 right)) {
            extent = new Vector2(Mathf.Min(left.x, right.x), Mathf.Max(left.x, right.x));
            found = true;
        }

        if (built && filter != null)
            filter.sharedMesh = null;
        return found;
    }

    private static Texture MainTexture(Material material) {
        if (material == null)
            return null;
        if (material.HasProperty("_BaseMap") && material.GetTexture("_BaseMap") != null)
            return material.GetTexture("_BaseMap");
        return material.HasProperty("_MainTex") ? material.GetTexture("_MainTex") : null;
    }

    private static Transform FindPrefabInstance(GameObject room, string prefabName) {
        return room.GetComponentsInChildren<Transform>(true).FirstOrDefault(t =>
            PrefabUtility.IsAnyPrefabInstanceRoot(t.gameObject)
            && PrefabUtility.GetCorrespondingObjectFromSource(t.gameObject) != null
            && PrefabUtility.GetCorrespondingObjectFromSource(t.gameObject).name == prefabName);
    }

    private static Material EnsureBodyMaterial(Material template, Texture2D drawing) {
        Material material = AssetDatabase.LoadAssetAtPath<Material>(BodyMaterialPath);
        if (material == null) {
            material = new Material(template);
            AssetDatabase.CreateAsset(material, BodyMaterialPath);
        } else {
            material.shader = template.shader;
            material.CopyPropertiesFromMaterial(template);
        }

        // Same tiling/offset as WorkingDeskOn: the drawing uses the same room canvas.
        foreach (string property in new[] { "_BaseMap", "_MainTex" }) {
            if (material.HasProperty(property))
                material.SetTexture(property, drawing);
        }

        material.name = "BatteriesVendorMachine";
        EditorUtility.SetDirty(material);
        return material;
    }

    /// <summary>Transparent unlit material for the button flashes (tinted per renderer, no texture).</summary>
    private static Material EnsureFeedbackMaterial() {
        Material material = AssetDatabase.LoadAssetAtPath<Material>(FeedbackMaterialPath);
        if (material == null) {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
                shader = Shader.Find("Sprites/Default");
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, FeedbackMaterialPath);
        }

        SetFloat(material, "_Surface", 1f);
        SetFloat(material, "_Blend", 0f);
        SetFloat(material, "_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        SetFloat(material, "_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        SetFloat(material, "_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
        SetFloat(material, "_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        SetFloat(material, "_ZWrite", 0f);
        material.SetOverrideTag("RenderType", "Transparent");
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        if (material.HasProperty("_BaseColor"))
            material.SetColor("_BaseColor", new Color(1f, 1f, 1f, 0.45f));
        EditorUtility.SetDirty(material);
        return material;
    }

    private static void SetFloat(Material material, string property, float value) {
        if (material.HasProperty(property))
            material.SetFloat(property, value);
    }

    /// <summary>Removes lot F's plain-color placeholder materials, replaced by the drawing.</summary>
    private static void DeleteOldPlaceholders() {
        if (AssetDatabase.IsValidFolder(OldPlaceholderFolder))
            AssetDatabase.DeleteAsset(OldPlaceholderFolder);
    }

    /// <summary>
    /// ProBuilder meshes are rebuilt from their shape data and are not saved in prefabs: builds the mesh (with
    /// its UVs) so it can be read. Returns true when a mesh was built here.
    /// </summary>
    public static bool RebuildProBuilderMesh(GameObject target) {
        MeshFilter filter = target.GetComponent<MeshFilter>();
        if (filter == null)
            return false;

        Component proBuilderMesh = target.GetComponents<Component>()
            .FirstOrDefault(c => c != null && c.GetType().FullName == "UnityEngine.ProBuilder.ProBuilderMesh");
        if (proBuilderMesh == null)
            return false;

        Invoke(proBuilderMesh, "ToMesh");
        Invoke(proBuilderMesh, "Refresh");
        return filter.sharedMesh != null;
    }

    private static void Invoke(Component target, string methodName) {
        MethodInfo method = target.GetType()
            .GetMethods(BindingFlags.Instance | BindingFlags.Public)
            .Where(m => m.Name == methodName && m.GetParameters().All(p => p.IsOptional))
            .OrderBy(m => m.GetParameters().Length)
            .FirstOrDefault();
        if (method == null)
            return;

        object[] arguments = method.GetParameters().Select(_ => Type.Missing).ToArray();
        method.Invoke(target, arguments);
    }
}
