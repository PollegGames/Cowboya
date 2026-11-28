using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Adds the stat counters to StatsScreens.prefab: one <see cref="ScreenNumberDisplay"/> per screen of the
/// AllScreensStats texture, placed right of the screen's icon and glued to the warped wall. The four
/// screens on the right stay black (reserved for later). Run again after moving the screens in the texture.
/// </summary>
public static class StatsScreensPrefabBaker {
    public const string PrefabPath = "Assets/Resources/Prefabs/Map/Basic/Machines/StatsScreens.prefab";
    public const string SurfaceName = "AllScreensStats";
    public const string CountersPrefix = "StatCounter_";

    /// <summary>Dark area of one screen in the texture, in pixels from the bottom-left corner.</summary>
    private readonly struct ScreenRect {
        public readonly LaboratoryScreenStat Stat;
        public readonly RectInt Pixels;

        public ScreenRect(LaboratoryScreenStat stat, int xMin, int xMax, int yMin, int yMax) {
            Stat = stat;
            Pixels = new RectInt(xMin, yMin, xMax - xMin + 1, yMax - yMin + 1);
        }
    }

    // Measured on Resources/Furnitures/AllScreensStats.png. The texture is imported smaller (max size),
    // so positions use the source size, not Texture.width/height.
    private static readonly Vector2 SourceTextureSize = new Vector2(2360f, 1640f);
    /// <summary>Digit sprites are authored at 100 pixels per unit on a canvas of the same source scale.</summary>
    private const float DigitSourcePixelsPerUnit = 100f;
    private const int TopRowMin = 861, TopRowMax = 908, BottomRowMin = 781, BottomRowMax = 828;
    private static readonly ScreenRect[] Screens = {
        new ScreenRect(LaboratoryScreenStat.Morality, 827, 906, TopRowMin, TopRowMax),
        new ScreenRect(LaboratoryScreenStat.RobotsSaved, 945, 1023, TopRowMin, TopRowMax),
        new ScreenRect(LaboratoryScreenStat.BossesKilled, 827, 906, BottomRowMin, BottomRowMax),
        new ScreenRect(LaboratoryScreenStat.RobotsKilled, 945, 1023, BottomRowMin, BottomRowMax),
        new ScreenRect(LaboratoryScreenStat.AttackDamage, 1116, 1194, TopRowMin, TopRowMax),
        new ScreenRect(LaboratoryScreenStat.MaxHealth, 1234, 1312, TopRowMin, TopRowMax),
        new ScreenRect(LaboratoryScreenStat.MaxEnergy, 1116, 1194, BottomRowMin, BottomRowMax),
        new ScreenRect(LaboratoryScreenStat.EnergyRecharge, 1234, 1312, BottomRowMin, BottomRowMax),
    };

    /// <summary>Horizontal center of the number inside the screen (the icon uses the left part).</summary>
    private const float NumberCenterX = 0.64f;
    /// <summary>Digit size relative to the texture's pixel size.</summary>
    private const float DigitScale = 0.6f;
    /// <summary>Distance in front of the wall, so the digits do not z-fight with it.</summary>
    private const float FrontOffset = 0.02f;

    [MenuItem("Cowboya/Laboratory/Bake Stats Screens")]
    public static void Bake() {
        GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
        try {
            Transform surface = root.transform.Find(SurfaceName);
            if (surface == null) {
                Debug.LogError($"[{nameof(StatsScreensPrefabBaker)}] '{SurfaceName}' not found in {PrefabPath}.");
                return;
            }

            EnsureProBuilderMesh(surface.gameObject);
            MeshFilter filter = surface.GetComponent<MeshFilter>();
            Renderer renderer = surface.GetComponent<Renderer>();
            Material material = renderer != null ? renderer.sharedMaterial : null;

            if (filter == null || filter.sharedMesh == null || material == null) {
                Debug.LogError($"[{nameof(StatsScreensPrefabBaker)}] '{SurfaceName}' needs a mesh and a textured material.");
                return;
            }

            Vector2 tiling = material.mainTextureScale;
            Vector2 offset = material.mainTextureOffset;
            Vector3 normal = filter.sharedMesh.normals.Length > 0 ? filter.sharedMesh.normals[0].normalized : Vector3.up;
            Quaternion facing = Quaternion.LookRotation(-normal, Vector3.forward);

            Vector3 counterScale = new Vector3(
                DigitScale * DigitSourcePixelsPerUnit / (SourceTextureSize.x * tiling.x),
                DigitScale * DigitSourcePixelsPerUnit / (SourceTextureSize.y * tiling.y),
                1f);

            LaboratoryStatsScreens wall = root.GetComponent<LaboratoryStatsScreens>();
            if (wall == null) {
                wall = root.AddComponent<LaboratoryStatsScreens>();
            }

            var entries = new LaboratoryStatsScreens.StatScreen[Screens.Length];
            for (int i = 0; i < Screens.Length; i++) {
                ScreenRect screen = Screens[i];
                Vector2 pixel = new Vector2(
                    screen.Pixels.xMin + screen.Pixels.width * NumberCenterX,
                    screen.Pixels.center.y);
                Vector3 local = TextureToLocal(pixel, SourceTextureSize, tiling, offset) + normal * FrontOffset;

                Transform counter = GetOrCreateChild(surface, CountersPrefix + screen.Stat);
                counter.localPosition = local;
                counter.localRotation = facing;
                counter.localScale = counterScale;

                ScreenNumberDisplay display = counter.GetComponent<ScreenNumberDisplay>();
                if (display == null) {
                    display = counter.gameObject.AddComponent<ScreenNumberDisplay>();
                }
                display.SetValue(0);

                WarpSurfaceFollowerBinder.Glue(counter.gameObject);
                entries[i] = new LaboratoryStatsScreens.StatScreen { Stat = screen.Stat, Display = display };
            }

            SetScreens(wall, entries);
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Debug.Log($"[{nameof(StatsScreensPrefabBaker)}] {entries.Length} stat counters baked into {PrefabPath}.");
        }
        finally {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    /// <summary>
    /// Converts a texture pixel to the surface's local position. The ProBuilder plane uses its local X/Z
    /// as UVs, and the material tiling/offset maps them to the texture.
    /// </summary>
    public static Vector3 TextureToLocal(Vector2 pixel, Vector2 textureSize, Vector2 tiling, Vector2 offset) {
        float u = pixel.x / textureSize.x;
        float v = pixel.y / textureSize.y;
        return new Vector3((u - offset.x) / tiling.x, 0f, (v - offset.y) / tiling.y);
    }

    private static Transform GetOrCreateChild(Transform parent, string childName) {
        Transform child = parent.Find(childName);
        if (child == null) {
            child = new GameObject(childName).transform;
            child.SetParent(parent, false);
        }

        return child;
    }

    private static void SetScreens(LaboratoryStatsScreens wall, LaboratoryStatsScreens.StatScreen[] entries) {
        SerializedObject serialized = new SerializedObject(wall);
        SerializedProperty screens = serialized.FindProperty("screens");
        screens.arraySize = entries.Length;
        for (int i = 0; i < entries.Length; i++) {
            SerializedProperty entry = screens.GetArrayElementAtIndex(i);
            entry.FindPropertyRelative(nameof(LaboratoryStatsScreens.StatScreen.Stat)).enumValueIndex = (int)entries[i].Stat;
            entry.FindPropertyRelative(nameof(LaboratoryStatsScreens.StatScreen.Display)).objectReferenceValue = entries[i].Display;
        }
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    /// <summary>ProBuilder meshes are rebuilt from their shape data: make sure the mesh exists before reading it.</summary>
    private static void EnsureProBuilderMesh(GameObject target) {
        MeshFilter filter = target.GetComponent<MeshFilter>();
        if (filter == null || filter.sharedMesh != null) {
            return;
        }

        Component proBuilderMesh = target.GetComponents<Component>()
            .FirstOrDefault(c => c != null && c.GetType().FullName == "UnityEngine.ProBuilder.ProBuilderMesh");
        if (proBuilderMesh == null) {
            return;
        }

        Invoke(proBuilderMesh, "ToMesh");
        Invoke(proBuilderMesh, "Refresh");
    }

    private static void Invoke(Component target, string methodName) {
        MethodInfo method = target.GetType()
            .GetMethods(BindingFlags.Instance | BindingFlags.Public)
            .Where(m => m.Name == methodName && m.GetParameters().All(p => p.IsOptional))
            .OrderBy(m => m.GetParameters().Length)
            .FirstOrDefault();
        if (method == null) {
            return;
        }

        object[] arguments = method.GetParameters().Select(_ => Type.Missing).ToArray();
        method.Invoke(target, arguments);
    }
}
