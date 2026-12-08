using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Builds the robot modification machine from the user's drawings (Resources/Furnitures, all on the 2360 x 1640
/// room canvas, any resolution):
/// - MachineModification.png: machine body (copy of the MachineBuilder body: lab room plane, same canvas);
/// - MachineModificationOverlay.png: front of the slot, drawn over the plugged cartridge;
/// - Left/RightDoorLeft/RightPanel.png: the four door panels, each on a pivot at its outer edge (the machine
///   folds them on X to open the door);
/// - SampleModification.png / WheelsModification.png / BoxingModification.png: the cartridges (prefabs of the same names), sized as drawn in the slot.
/// Lights are flat disc meshes made at runtime over the three drawn lights (placeholders, no image).
/// Places the machine in ROOM_Laboratory_4 (body upgrades room) where the MachineBuilder sits in its room, and
/// one cartridge of each kind on the floor to its left.
/// Menu Cowboya/Laboratory/Bake Modification Machine, or batch mode -executeMethod ModificationMachinePrefabBaker.Bake.
/// </summary>
public static class ModificationMachinePrefabBaker {
    public const string PrefabPath = "Assets/Resources/Prefabs/Map/Basic/Machines/ModificationMachine.prefab";
    public const string CartridgePrefabPath = "Assets/Resources/Prefabs/IntereableObjects/SampleModification.prefab";
    public const string BodySourcePrefabPath = "Assets/Resources/Prefabs/Map/Basic/Machines/MachineBuilder.prefab";
    public const string TemplateMaterialPath = "Assets/Materials and Shaders/Materials/MachineBuilderOn.mat";
    public const string LightMaterialPath = "Assets/Materials and Shaders/Materials/BatteriesVendorButtonFeedback.mat";
    public const string MaterialFolder = "Assets/Materials and Shaders/Materials/ModificationMachine";
    public const string ArtFolder = "Assets/Resources/Furnitures/";
    public const string RoomPath = "Assets/Resources/Prefabs/Map/ROOM_Laboratory_4.prefab";
    public const string RoomInstanceName = "ModificationMachine";
    public const string RoomCartridgeName = "SampleModification";
    public const string WheelsCartridgePrefabPath = "Assets/Resources/Prefabs/IntereableObjects/WheelsModification.prefab";
    public const string BoxingCartridgePrefabPath = "Assets/Resources/Prefabs/IntereableObjects/BoxingModification.prefab";

    /// <summary>A cartridge baked from its drawing (same canvas and slot position for all of them).</summary>
    private struct CartridgeSpec {
        public string Drawing;
        public string PrefabPath;
        public ModificationId Modification;
        /// <summary>Distance left of the machine entry door, in unscaled machine units, where the room gets it.</summary>
        public float RoomOffset;
        /// <summary>
        /// True when ROOM_Laboratory_4 holds it. Only the Sample (Normal) cartridge does: the others are put next to
        /// it by LaboratoryTestCubeSeeder in Level_Laboratory.
        /// </summary>
        public bool InRoom;
    }

    private static readonly CartridgeSpec[] Cartridges = {
        new CartridgeSpec { Drawing = RoomCartridgeName, PrefabPath = CartridgePrefabPath, Modification = ModificationId.Normal, RoomOffset = 4.5f, InRoom = true },
        new CartridgeSpec { Drawing = "WheelsModification", PrefabPath = WheelsCartridgePrefabPath, Modification = ModificationId.Wheels, RoomOffset = 6f },
        new CartridgeSpec { Drawing = "BoxingModification", PrefabPath = BoxingCartridgePrefabPath, Modification = ModificationId.Boxing, RoomOffset = 7.5f },
    };

    /// <summary>Room-local position of the MachineBuilder in ROOM_Laboratory_1 (same lab canvas): the art lands where drawn.</summary>
    private static readonly Vector3 RoomLocalPosition = new Vector3(-1.51f, 0.02f, -0.70f);

    // Depths toward the camera (local Y of the machine plane), body at 0 (Rendering_Depth_Convention rule 2).
    private const float SlotDepth = 0.005f;
    private const float OverlayDepth = 0.01f;
    private const float PanelDepth = 0.02f;
    private const float LightDepth = 0.03f;

    // Canvas fractions (from the bottom-left corner) measured on the drawings, 2360 x 1640 frame.
    private const float CanvasW = 2360f;
    private const float CanvasH = 1640f;
    private static readonly Rect EntryLeftPanelPx = Rect.MinMaxRect(941f, 734f, 998f, 846f);
    private static readonly Rect EntryRightPanelPx = Rect.MinMaxRect(998f, 734f, 1053f, 846f);
    private static readonly Rect ExitLeftPanelPx = Rect.MinMaxRect(1263f, 733f, 1318f, 845f);
    private static readonly Rect ExitRightPanelPx = Rect.MinMaxRect(1318f, 733f, 1375f, 845f);
    private static readonly Rect CartridgePx = Rect.MinMaxRect(1120f, 765f, 1194f, 815f);
    /// <summary>Green, orange and red lights, measured on MachineModification.png (1920 x 1334, same frame).</summary>
    private static readonly Vector2[] LightFractions = {
        new Vector2(750.5f / 1920f, 681f / 1334f),
        new Vector2(750.5f / 1920f, 669.5f / 1334f),
        new Vector2(750f / 1920f, 658.5f / 1334f),
    };
    private const float LightDiameterFraction = 9f / 1920f;
    /// <summary>Whole machine drawing, measured on MachineModification.png (1920 x 1334, same frame).</summary>
    private static readonly Rect MachineFractions = Rect.MinMaxRect(729f / 1920f, 595f / 1334f, 1154f / 1920f, 731f / 1334f);
    /// <summary>Room door panel the machine doors are sized on (the user wants both doors the same height).</summary>
    public const string RoomDoorPanelPath = "Doors/LeftDoor/LeftDoorLeftPanel";
    /// <summary>Gap kept between the top of the machine and the top of the room wall.</summary>
    private const float CeilingMargin = 0.1f;

    // Measured by BakePrefabs, used by PlaceInRoom.
    private static float machineScale = 1f;
    private static Vector3 machineBottomCenterLocal;

    [MenuItem("Cowboya/Laboratory/Bake Modification Machine")]
    public static void Bake() {
        if (EditorApplication.isPlaying) {
            Debug.LogWarning($"[{nameof(ModificationMachinePrefabBaker)}] Stop Play mode first.");
            return;
        }

        if (!BakePrefabs()) {
            return;
        }

        PlaceInRoom();
        AssetDatabase.SaveAssets();
        Debug.Log($"[{nameof(ModificationMachinePrefabBaker)}] Modification machine baked.");
    }

    private static bool BakePrefabs() {
        GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(BodySourcePrefabPath);
        Material template = AssetDatabase.LoadAssetAtPath<Material>(TemplateMaterialPath);
        Material lightMaterial = AssetDatabase.LoadAssetAtPath<Material>(LightMaterialPath);
        Sprite[] cartridgeSprites = Cartridges.Select(c => LoadSprite(c.Drawing)).ToArray();
        if (source == null || template == null || lightMaterial == null || cartridgeSprites.Any(s => s == null)) {
            Debug.LogError($"[{nameof(ModificationMachinePrefabBaker)}] Missing body source, template material, light material or cartridge sprite.");
            return false;
        }

        if (!AssetDatabase.IsValidFolder(MaterialFolder)) {
            AssetDatabase.CreateFolder("Assets/Materials and Shaders/Materials", "ModificationMachine");
        }

        GameObject plane = Object.Instantiate(source);
        GameObject root = null;
        try {
            StripToPlane(plane);
            root = Object.Instantiate(plane);
            root.name = "ModificationMachine";
            root.GetComponent<MeshRenderer>().sharedMaterial = EnsureMaterial(template, "MachineModification");
            BatteryMachinePrefabBaker.RebuildProBuilderMesh(root);
            MachineArtCanvas canvas = MachineArtCanvas.FromBody(root);
            if (canvas == null) {
                Debug.LogError($"[{nameof(ModificationMachinePrefabBaker)}] Could not read the machine body mesh.");
                return false;
            }

            AddLayer(plane, root.transform, "Overlay", EnsureMaterial(template, "MachineModificationOverlay"), OverlayDepth);
            Transform entryLeft = AddPanel(plane, root.transform, canvas, "LeftDoorLeftPanel", EntryLeftPanelPx, outerEdgeIsLeft: true, template);
            Transform entryRight = AddPanel(plane, root.transform, canvas, "LeftDoorRightPanel", EntryRightPanelPx, outerEdgeIsLeft: false, template);
            Transform exitLeft = AddPanel(plane, root.transform, canvas, "RightDoorLeftPanel", ExitLeftPanelPx, outerEdgeIsLeft: true, template);
            Transform exitRight = AddPanel(plane, root.transform, canvas, "RightDoorRightPanel", ExitRightPanelPx, outerEdgeIsLeft: false, template);

            Transform slot = AddAnchor(root.transform, canvas, "SlotPoint", Center(CartridgePx), SlotDepth);
            // Catch zone on the slot opening (overlay arrow), a bit lower and left of the plugged cartridge.
            Transform catchCenter = AddAnchor(root.transform, canvas, "CatchPoint", new Vector2(1150f / CanvasW, 770f / CanvasH), SlotDepth);
            Rect entryDoor = Rect.MinMaxRect(EntryLeftPanelPx.xMin, EntryLeftPanelPx.yMin, EntryRightPanelPx.xMax, EntryLeftPanelPx.yMax);
            Rect exitDoor = Rect.MinMaxRect(ExitLeftPanelPx.xMin, ExitLeftPanelPx.yMin, ExitRightPanelPx.xMax, ExitLeftPanelPx.yMax);
            Transform entry = AddAnchor(root.transform, canvas, "EntryPoint", Center(entryDoor), LightDepth);
            Transform exit = AddAnchor(root.transform, canvas, "ExitPoint", Center(exitDoor), LightDepth);
            Vector2 doorSize = PlaneSize(root.transform, canvas, Center(entryDoor), entryDoor.width / CanvasW, entryDoor.height / CanvasH);
            Vector2 cartridgeSize = PlaneSize(root.transform, canvas, Center(CartridgePx), CartridgePx.width / CanvasW, CartridgePx.height / CanvasH);

            var lights = new Transform[LightFractions.Length];
            string[] lightNames = { "LightGreen", "LightOrange", "LightRed" };
            for (int i = 0; i < lights.Length; i++) {
                lights[i] = AddAnchor(root.transform, canvas, lightNames[i], LightFractions[i], LightDepth);
            }

            float lightRadius = PlaneSize(root.transform, canvas, LightFractions[0], LightDiameterFraction, LightDiameterFraction).x * 0.5f;

            ModificationMachine machine = root.AddComponent<ModificationMachine>();
            machine.Configure(entryLeft, entryRight, exitLeft, exitRight, slot, cartridgeSize * 1.5f, entry, exit, doorSize,
                lights, lightRadius, lightMaterial, catchCenter);

            // ProBuilder rebuilds every plane mesh when the prefab loads; do not save the generated ones.
            foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true)) {
                filter.sharedMesh = null;
            }

            // Scale of the room instance: machine doors as tall as the room door, without going through the ceiling.
            machineBottomCenterLocal = root.transform.InverseTransformPoint(canvas.Point(MachineFractions.center.x, MachineFractions.yMin, 0f));
            Vector3 machineTop = root.transform.InverseTransformPoint(canvas.Point(MachineFractions.center.x, MachineFractions.yMax, 0f));
            float machineHeight = machineTop.z - machineBottomCenterLocal.z;
            machineScale = ComputeRoomScale(doorSize.y, machineHeight);

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            // The loose cartridges have the size they show plugged in the scaled machine.
            for (int i = 0; i < Cartridges.Length; i++) {
                BakeCartridge(Cartridges[i], cartridgeSprites[i], cartridgeSize * machineScale);
            }
            Debug.Log($"[{nameof(ModificationMachinePrefabBaker)}] Door {doorSize}, cartridge {cartridgeSize}, light radius {lightRadius:0.000}, room scale {machineScale:0.000}.");
            return true;
        } finally {
            Object.DestroyImmediate(plane);
            if (root != null) {
                Object.DestroyImmediate(root);
            }
        }
    }

    /// <summary>
    /// Scale making the machine door (<paramref name="machineDoorHeight"/>, unscaled) as tall as the room's door
    /// panel, reduced if the machine (<paramref name="machineHeight"/>, unscaled), standing where it is, would pass the
    /// top of the room wall.
    /// </summary>
    private static float ComputeRoomScale(float machineDoorHeight, float machineHeight) {
        GameObject room = PrefabUtility.LoadPrefabContents(RoomPath);
        try {
            Transform panel = room.transform.Find(RoomDoorPanelPath);
            MeshRenderer panelRenderer = panel != null ? panel.GetComponent<MeshRenderer>() : null;
            MachineArtCanvas panelCanvas = panel != null ? MachineArtCanvas.FromBody(panel.gameObject) : null;
            Texture panelTexture = panelRenderer != null && panelRenderer.sharedMaterial != null ? panelRenderer.sharedMaterial.mainTexture : null;
            if (panelCanvas == null || panelTexture == null || machineDoorHeight <= 0f || machineHeight <= 0f
                || !TryGetOpaqueBounds(AssetDatabase.GetAssetPath(panelTexture), out Rect panelFractions)) {
                Debug.LogWarning($"[{nameof(ModificationMachinePrefabBaker)}] Could not measure the room door: machine kept at scale 1.");
                return 1f;
            }

            float bottom = room.transform.InverseTransformPoint(panelCanvas.Point(panelFractions.center.x, panelFractions.yMin, 0f)).z;
            float top = room.transform.InverseTransformPoint(panelCanvas.Point(panelFractions.center.x, panelFractions.yMax, 0f)).z;
            float scale = (top - bottom) / machineDoorHeight;

            MeshFilter wall = room.GetComponent<MeshFilter>();
            if (wall != null && wall.sharedMesh != null) {
                // The wall mesh is on the room root: its bounds are already room-local (the root itself is turned).
                float wallTop = wall.sharedMesh.bounds.max.z;
                float machineBottom = RoomLocalPosition.z + machineBottomCenterLocal.z;
                float maxScale = (wallTop - CeilingMargin - machineBottom) / machineHeight;
                if (scale > maxScale) {
                    Debug.LogWarning($"[{nameof(ModificationMachinePrefabBaker)}] Door-sized machine ({scale:0.00}) would pass the ceiling: scale limited to {maxScale:0.00}.");
                    scale = maxScale;
                }
            }

            return Mathf.Max(0.1f, scale);
        } finally {
            PrefabUtility.UnloadPrefabContents(room);
        }
    }

    /// <summary>Bounds of the opaque pixels of a full-canvas drawing, as texture fractions from the bottom-left corner.</summary>
    private static bool TryGetOpaqueBounds(string pngPath, out Rect fractions) {
        fractions = default;
        var texture = new Texture2D(2, 2);
        try {
            if (string.IsNullOrEmpty(pngPath) || !texture.LoadImage(System.IO.File.ReadAllBytes(pngPath))) {
                return false;
            }

            Color32[] pixels = texture.GetPixels32();
            int width = texture.width;
            int height = texture.height;
            int minX = width, minY = height, maxX = -1, maxY = -1;
            for (int y = 0; y < height; y++) {
                for (int x = 0; x < width; x++) {
                    if (pixels[y * width + x].a <= 20) {
                        continue;
                    }

                    minX = Mathf.Min(minX, x);
                    maxX = Mathf.Max(maxX, x);
                    minY = Mathf.Min(minY, y);
                    maxY = Mathf.Max(maxY, y);
                }
            }

            if (maxX < 0) {
                return false;
            }

            fractions = Rect.MinMaxRect(minX / (float)width, minY / (float)height, (maxX + 1) / (float)width, (maxY + 1) / (float)height);
            return true;
        } finally {
            Object.DestroyImmediate(texture);
        }
    }

    /// <summary>Keeps only the textured plane of the MachineBuilder body (no children, collider, warp or machine logic).</summary>
    private static void StripToPlane(GameObject plane) {
        plane.name = "Plane";
        plane.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        plane.transform.localScale = Vector3.one;
        for (int i = plane.transform.childCount - 1; i >= 0; i--) {
            Object.DestroyImmediate(plane.transform.GetChild(i).gameObject);
        }

        // Static like the battery machine: the layers and anchors must stay exactly over each other.
        foreach (Component component in plane.GetComponents<Component>()) {
            if (component == null || component is Transform || component is MeshFilter || component is MeshRenderer) {
                continue;
            }

            string typeName = component.GetType().FullName;
            if (typeName == "UnityEngine.ProBuilder.ProBuilderMesh" || typeName == "UnityEngine.ProBuilder.ProBuilderShape") {
                continue;
            }

            Object.DestroyImmediate(component);
        }
    }

    private static GameObject AddLayer(GameObject plane, Transform parent, string name, Material material, float depth) {
        GameObject layer = Object.Instantiate(plane, parent, false);
        layer.name = name;
        layer.transform.localPosition = new Vector3(0f, depth, 0f);
        layer.transform.localRotation = Quaternion.identity;
        layer.GetComponent<MeshRenderer>().sharedMaterial = material;
        return layer;
    }

    /// <summary>
    /// A door panel: its plane under a pivot set on the panel's outer edge, so scaling the pivot on X folds the
    /// panel against the door frame.
    /// </summary>
    private static Transform AddPanel(GameObject plane, Transform root, MachineArtCanvas canvas, string drawing, Rect px,
        bool outerEdgeIsLeft, Material template) {
        float edgeX = (outerEdgeIsLeft ? px.xMin : px.xMax) / CanvasW;
        Vector3 edge = root.InverseTransformPoint(canvas.Point(edgeX, px.center.y / CanvasH, 0f));
        var pivot = new GameObject(drawing + "Pivot").transform;
        pivot.SetParent(root, false);
        pivot.localPosition = new Vector3(edge.x, PanelDepth, 0f);
        GameObject layer = AddLayer(plane, pivot, drawing, EnsureMaterial(template, drawing), 0f);
        layer.transform.localPosition = new Vector3(-edge.x, 0f, 0f);
        return pivot;
    }

    private static Transform AddAnchor(Transform root, MachineArtCanvas canvas, string name, Vector2 fraction, float depth) {
        var anchor = new GameObject(name).transform;
        anchor.SetParent(root, false);
        Vector3 local = root.InverseTransformPoint(canvas.Point(fraction.x, fraction.y, 0f));
        anchor.localPosition = new Vector3(local.x, depth, local.z);
        anchor.localRotation = Quaternion.identity;
        return anchor;
    }

    private static Vector2 Center(Rect px) {
        return new Vector2(px.center.x / CanvasW, px.center.y / CanvasH);
    }

    /// <summary>
    /// Size of a canvas rectangle on the machine plane: width along local X, height along local Z (the plane is
    /// flat in the prefab, upright once the room is turned in the level). Machine and room are not scaled, so this
    /// is also its size in the game world.
    /// </summary>
    private static Vector2 PlaneSize(Transform root, MachineArtCanvas canvas, Vector2 center, float width, float height) {
        Vector3 a = root.InverseTransformPoint(canvas.Point(center.x - width * 0.5f, center.y - height * 0.5f, 0f));
        Vector3 b = root.InverseTransformPoint(canvas.Point(center.x + width * 0.5f, center.y + height * 0.5f, 0f));
        return new Vector2(Mathf.Abs(b.x - a.x), Mathf.Abs(b.z - a.z));
    }

    /// <summary>Copy of the MachineBuilder material (same tiling/offset: same canvas) showing one drawing.</summary>
    private static Material EnsureMaterial(Material template, string drawing) {
        string path = $"{MaterialFolder}/{drawing}.mat";
        Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(ArtFolder + drawing + ".png");
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null) {
            material = new Material(template);
            AssetDatabase.CreateAsset(material, path);
        } else {
            material.shader = template.shader;
            material.CopyPropertiesFromMaterial(template);
        }

        foreach (string property in new[] { "_BaseMap", "_MainTex" }) {
            if (material.HasProperty(property)) {
                material.SetTexture(property, texture);
            }
        }

        material.name = drawing;
        EditorUtility.SetDirty(material);
        return material;
    }

    private static Sprite LoadSprite(string drawing) {
        return AssetDatabase.LoadAllAssetsAtPath(ArtFolder + drawing + ".png").OfType<Sprite>().FirstOrDefault();
    }

    /// <summary>Cartridge: grabbable like a junk, drawn at the size it has in the machine slot.</summary>
    private static void BakeCartridge(CartridgeSpec spec, Sprite sprite, Vector2 worldSize) {
        var root = new GameObject(spec.Drawing);
        try {
            root.layer = LayerMask.NameToLayer("Junk");
            var art = new GameObject("Art");
            art.layer = root.layer;
            art.transform.SetParent(root.transform, false);
            art.transform.localPosition = -sprite.bounds.center;
            SpriteRenderer renderer = art.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;

            float scale = sprite.bounds.size.x > 0f ? worldSize.x / sprite.bounds.size.x : 1f;
            root.transform.localScale = new Vector3(scale, scale, 1f);

            Rigidbody2D body = root.AddComponent<Rigidbody2D>();
            // Heavy enough not to fly off when let go (a junk is 0.2: the hand toss would launch it).
            body.mass = 1.5f;
            body.linearDamping = 0.3f;
            body.angularDamping = 1f;
            body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            root.AddComponent<TargetJoint2D>().enabled = false;
            BoxCollider2D box = root.AddComponent<BoxCollider2D>();
            box.size = sprite.bounds.size;
            box.offset = Vector2.zero;
            root.AddComponent<ModificationCartridge>().Configure(spec.Modification);

            PrefabUtility.SaveAsPrefabAsset(root, spec.PrefabPath);
        } finally {
            Object.DestroyImmediate(root);
        }
    }

    private static void PlaceInRoom() {
        GameObject machinePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        GameObject room = PrefabUtility.LoadPrefabContents(RoomPath);
        try {
            // Instances already in the room are kept as they are: the prefab update reaches them, and their
            // position, rotation and scale (often adjusted by hand) stay untouched. Only missing ones are placed.
            bool changed = false;
            ModificationMachine existingMachine = room.GetComponentInChildren<ModificationMachine>(true);
            Transform machine = existingMachine != null ? existingMachine.transform : null;
            if (machine == null) {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(machinePrefab, room.transform);
                instance.name = RoomInstanceName;
                // Scaled on the plane axes (X, Z) around the bottom middle of the drawing, so it keeps standing on the
                // floor where it is drawn; depth (Y) is not scaled, the layer gaps stay as baked.
                float s = machineScale;
                instance.transform.localPosition = RoomLocalPosition
                    + new Vector3(machineBottomCenterLocal.x * (1f - s), 0f, machineBottomCenterLocal.z * (1f - s));
                instance.transform.localRotation = Quaternion.identity;
                instance.transform.localScale = new Vector3(s, 1f, s);
                machine = instance.transform;
                changed = true;
            }

            ModificationCartridge[] existing = room.GetComponentsInChildren<ModificationCartridge>(true);
            foreach (ModificationCartridge cartridge in existing) {
                if (!Cartridges.Any(spec => spec.InRoom && spec.Modification == cartridge.Modification)) {
                    Object.DestroyImmediate(cartridge.gameObject);
                    changed = true;
                }
            }

            existing = room.GetComponentsInChildren<ModificationCartridge>(true);
            foreach (CartridgeSpec spec in Cartridges) {
                if (!spec.InRoom || existing.Any(c => c.Modification == spec.Modification)) {
                    continue;
                }

                PlaceCartridge(room, machine, spec);
                changed = true;
            }

            if (!changed) {
                Debug.Log($"[{nameof(ModificationMachinePrefabBaker)}] Machine and cartridges already in {RoomPath}: placement kept.");
                return;
            }

            PrefabUtility.SaveAsPrefabAsset(room, RoomPath);
            Debug.Log($"[{nameof(ModificationMachinePrefabBaker)}] Missing machine or cartridges placed in {RoomPath}.");
        } finally {
            PrefabUtility.UnloadPrefabContents(room);
        }
    }

    private static void PlaceCartridge(GameObject room, Transform machine, CartridgeSpec spec) {
        // Cartridge on the floor left of the machine, at the left door height: it falls on the floor in game.
        Transform entry = machine.Find("EntryPoint");
        GameObject cartridgePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(spec.PrefabPath);
        var cartridge = (GameObject)PrefabUtility.InstantiatePrefab(cartridgePrefab, room.transform);
        cartridge.name = spec.Drawing;
        Vector3 entryLocal = room.transform.InverseTransformPoint(entry.position);
        cartridge.transform.localPosition = new Vector3(entryLocal.x - spec.RoomOffset * Mathf.Abs(machine.localScale.x), SceneDepth.ActorOffsetFromWall, entryLocal.z);
        // Rooms are flat (local XZ) and turned -90 degrees on X in the levels: +90 here faces the camera,
        // like the stats screens and the alarm.
        cartridge.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
    }
}
