using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Builds the battery vending machine around the user's drawing (Resources/Furnitures/BatteriesVendorMachine.png,
/// 1920 x 1334 room canvas, same convention as WorkingMachineOn.png):
/// - body: copy of the WorkingDesk body (warped room plane, WarpMeshXYSkew) with a copy of its material
///   (same tiling/offset) showing the vending machine drawing;
/// - <see cref="BatteryMachine"/> with the Battery+10..+40 prefabs, four invisible button zones on the drawn
///   buttons 1-4 and the hatch (bottom left) where bought batteries appear;
/// - placed once in ROOM_Furnace (1920-wide room present in every level), right of the furnace.
/// Menu Cowboya/Economy/Bake Battery Machine, or batch mode: -executeMethod BatteryMachinePrefabBaker.Bake.
/// Re-running rebuilds the prefab; the room instance is only added when missing.
/// </summary>
public static class BatteryMachinePrefabBaker {
    public const string PrefabPath = "Assets/Resources/Prefabs/Map/Basic/Machines/BatteryMachine.prefab";
    public const string BodySourcePrefabPath = "Assets/Resources/Prefabs/Map/Basic/Machines/WorkingDesk.prefab";
    public const string BodyTemplateMaterialPath = "Assets/Materials and Shaders/Materials/WorkingDeskOn.mat";
    public const string DrawingPath = "Assets/Resources/Furnitures/BatteriesVendorMachine.png";
    public const string BodyMaterialPath = "Assets/Materials and Shaders/Materials/BatteriesVendorMachine.mat";
    public const string FeedbackMaterialPath = "Assets/Materials and Shaders/Materials/BatteriesVendorButtonFeedback.mat";
    public const string OldPlaceholderFolder = "Assets/Materials and Shaders/Materials/BatteryMachine";
    public const string RoomPath = "Assets/Resources/Prefabs/Map/ROOM_Furnace.prefab";
    public const string RoomInstanceName = "BatteryMachine";

    public static readonly string[] BatteryPrefabPaths = {
        "Assets/Resources/Prefabs/IntereableObjects/Battery+10.prefab",
        "Assets/Resources/Prefabs/IntereableObjects/Battery+20.prefab",
        "Assets/Resources/Prefabs/IntereableObjects/Battery+30.prefab",
        "Assets/Resources/Prefabs/IntereableObjects/Battery+40.prefab",
    };

    /// <summary>Room-local position: WorkingDesk's in ROOM_Work (same canvas), at machine depth 0.2 (actors: 0.35).</summary>
    private static readonly Vector3 RoomLocalPosition = new Vector3(1.39028f, 0.2f, -0.85f);
    /// <summary>Furnace drawing (Furnace.png, 1920 wide) and FurnaceTop drawing (2360 wide): right edges as texture fractions.</summary>
    private const float FurnaceArtRight = 1050f / 1920f;
    private const float FurnaceTopArtRight = 1324f / 2360f;
    private const float VendorArtLeft = 1100f / 1920f;
    private const float ArtMiddleY = 0.5f;
    /// <summary>Gap kept between the furnace art and the vending machine art (world units).</summary>
    private const float GapToFurnace = 0.5f;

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
            WarpMeshXYSkew warp = root.GetComponent<WarpMeshXYSkew>();
            if (warp != null)
                warp.roomManager = null;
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
        GameObject machinePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        GameObject room = PrefabUtility.LoadPrefabContents(RoomPath);
        try {
            if (room.GetComponentsInChildren<BatteryMachine>(true).Length > 0) {
                Debug.Log($"[{nameof(BatteryMachinePrefabBaker)}] {RoomPath} already has the battery machine.");
                return;
            }

            Transform furnace = FindPrefabInstance(room, "Furnace");
            Transform parent = furnace != null ? furnace.parent : room.transform;
            var vendor = (GameObject)PrefabUtility.InstantiatePrefab(machinePrefab, parent);
            vendor.name = RoomInstanceName;
            vendor.transform.localRotation = Quaternion.identity;
            vendor.transform.localPosition = RoomLocalPosition;
            vendor.transform.localScale = Vector3.one;

            WarpMeshXYSkew furnaceWarp = furnace != null ? furnace.GetComponent<WarpMeshXYSkew>() : null;
            WarpMeshXYSkew vendorWarp = vendor.GetComponent<WarpMeshXYSkew>();
            if (vendorWarp != null) {
                vendorWarp.roomManager = furnaceWarp != null && furnaceWarp.roomManager != null
                    ? furnaceWarp.roomManager
                    : room.GetComponentInChildren<RoomManager>(true);
            }

            KeepRightOfFurnace(room, furnace, vendor);
            PrefabUtility.SaveAsPrefabAsset(room, RoomPath);
            Debug.Log($"[{nameof(BatteryMachinePrefabBaker)}] Battery machine placed in {RoomPath} at {vendor.transform.localPosition}.");
        } finally {
            PrefabUtility.UnloadPrefabContents(room);
        }
    }

    /// <summary>Slides the machine right until its drawing clears the furnace drawings (measured on their textures).</summary>
    private static void KeepRightOfFurnace(GameObject room, Transform furnace, GameObject vendor) {
        float furnaceRight = float.NegativeInfinity;
        furnaceRight = Mathf.Max(furnaceRight, ArtRightEdge(furnace, FurnaceArtRight));
        furnaceRight = Mathf.Max(furnaceRight, ArtRightEdge(FindPrefabInstance(room, "FurnaceTop"), FurnaceTopArtRight));

        MeshFilter vendorFilter = vendor.GetComponent<MeshFilter>();
        bool built = RebuildProBuilderMesh(vendor);
        MachineArtCanvas canvas = MachineArtCanvas.FromBody(vendor);
        if (canvas != null && !float.IsNegativeInfinity(furnaceRight)
            && canvas.TryGetPoint(new Vector2(VendorArtLeft, ArtMiddleY), out Vector3 vendorLeft)) {
            float shift = furnaceRight + GapToFurnace - vendorLeft.x;
            if (shift > 0f)
                vendor.transform.position += Vector3.right * shift;
            Debug.Log($"[{nameof(BatteryMachinePrefabBaker)}] Furnace art right edge x={furnaceRight:0.00}, "
                + $"vending machine art left edge x={vendorLeft.x:0.00}, shift={Mathf.Max(0f, shift):0.00}.");
        } else {
            Debug.LogWarning($"[{nameof(BatteryMachinePrefabBaker)}] Could not measure the furnace overlap; check the placement by eye.");
        }

        if (built && vendorFilter != null)
            vendorFilter.sharedMesh = null;
    }

    private static float ArtRightEdge(Transform machine, float rightFraction) {
        if (machine == null)
            return float.NegativeInfinity;

        MeshFilter filter = machine.GetComponent<MeshFilter>();
        bool built = RebuildProBuilderMesh(machine.gameObject);
        MachineArtCanvas canvas = MachineArtCanvas.FromBody(machine.gameObject);
        float right = canvas != null && canvas.TryGetPoint(new Vector2(rightFraction, ArtMiddleY), out Vector3 point)
            ? point.x
            : float.NegativeInfinity;
        if (built && filter != null)
            filter.sharedMesh = null;
        return right;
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
