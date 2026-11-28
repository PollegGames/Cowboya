using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Lists every renderer of the room prefabs with its depth in front of the room wall, its sorting layer/order
/// and its material, and flags the cases of Docs/Rendering_Depth_Convention.md: opaque art coplanar with the
/// wall (z-fighting) or behind it (hidden). Rooms are authored flat (local XZ); local +Y points to the camera.
/// </summary>
public static class RoomDepthAudit {
    public const string RoomFolder = "Assets/Resources/Prefabs/Map";
    public const string ReportPath = "Logs/CI/room-depth-audit.txt";
    /// <summary>Minimap previews live on their own layer, drawn by another camera.</summary>
    public const int MiniMapLayer = 9;
    /// <summary>Opaque art closer than this to the wall plane fights with it for the depth buffer.</summary>
    public const float CoplanarTolerance = 0.0005f;

    /// <summary>One renderer of a room, measured in the room's local space.</summary>
    public readonly struct Entry {
        public readonly Renderer Renderer;
        public readonly string Path;
        /// <summary>Lowest and highest local Y of the renderer bounds (toward the camera is positive).</summary>
        public readonly float DepthMin;
        public readonly float DepthMax;
        public readonly bool WritesDepth;

        public Entry(Renderer renderer, string path, float depthMin, float depthMax, bool writesDepth) {
            Renderer = renderer;
            Path = path;
            DepthMin = depthMin;
            DepthMax = depthMax;
            WritesDepth = writesDepth;
        }

        /// <summary>A flat opaque mesh lying on the wall plane: it z-fights with the wall.</summary>
        public bool IsCoplanarWithWall => WritesDepth && DepthMax - DepthMin < CoplanarTolerance
            && Mathf.Abs(DepthMax) < CoplanarTolerance;

        /// <summary>Entirely behind the wall: hidden by the room mesh.</summary>
        public bool IsBehindWall => DepthMax < -CoplanarTolerance;
    }

    [MenuItem("Cowboya/Rendering/Audit Room Depth")]
    public static void RunFromMenu() {
        string report = BuildReport();
        Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
        File.WriteAllText(ReportPath, report);
        Debug.Log($"[{nameof(RoomDepthAudit)}] Report written to {ReportPath}.");
    }

    /// <summary>Batch mode entry point: -executeMethod RoomDepthAudit.RunBatch.</summary>
    public static void RunBatch() {
        RunFromMenu();
    }

    /// <summary>
    /// Batch mode helper: opens the scene given by -auditScene and lists, for every object named by -auditTarget,
    /// the renderers that can draw over it (overlapping on screen and closer to the camera, or sprites at the
    /// same depth with a higher sorting order).
    /// </summary>
    public static void RunOccludersBatch() {
        string[] args = System.Environment.GetCommandLineArgs();
        string scenePath = GetArgument(args, "-auditScene");
        string targetName = GetArgument(args, "-auditTarget");
        var builder = new StringBuilder();
        UnityEditor.SceneManagement.EditorSceneManager.OpenScene(scenePath);
        foreach (Transform candidate in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) {
            if (candidate.name != targetName) {
                continue;
            }

            builder.AppendLine($"== {GetPath(null, candidate)}");
            foreach (Renderer target in candidate.GetComponentsInChildren<Renderer>(false)) {
                builder.AppendLine($"  target {target.name} {target.GetType().Name} bounds={target.bounds} order={target.sortingOrder}");
                foreach (Renderer other in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) {
                    if (other == target || !other.enabled || other.gameObject.layer == MiniMapLayer
                        || other.transform.IsChildOf(candidate)) {
                        continue;
                    }

                    Bounds a = target.bounds;
                    Bounds b = other.bounds;
                    bool overlaps = a.min.x < b.max.x && b.min.x < a.max.x && a.min.y < b.max.y && b.min.y < a.max.y;
                    if (!overlaps) {
                        continue;
                    }

                    bool closer = b.min.z < a.center.z - 0.0005f;
                    bool sameDepthHigherOrder = Mathf.Abs(b.center.z - a.center.z) < 0.0005f;
                    if (closer || sameDepthHigherOrder) {
                        Material material = other.sharedMaterial;
                        builder.AppendLine($"    {(closer ? "CLOSER" : "SAME-Z")} {other.GetType().Name} order={other.sortingOrder} "
                            + $"zwrite={(WritesDepth(other) ? 1 : 0)} mat={(material != null ? material.name : "none")} "
                            + $"z=[{b.min.z:0.0000};{b.max.z:0.0000}] y=[{b.min.y:0.00};{b.max.y:0.00}] :: {GetPath(null, other.transform)}");
                    }
                }
            }
        }

        Directory.CreateDirectory("Logs/CI");
        File.WriteAllText("Logs/CI/occluders.txt", builder.ToString());
    }

    private static string GetArgument(string[] args, string name) {
        for (int i = 0; i < args.Length - 1; i++) {
            if (args[i] == name) {
                return args[i + 1];
            }
        }

        return null;
    }

    /// <summary>Paths of the room prefabs (ROOM_*.prefab).</summary>
    public static List<string> FindRoomPrefabPaths() {
        var paths = new List<string>();
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab ROOM_", new[] { RoomFolder })) {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (Path.GetFileName(path).StartsWith("ROOM_") && Path.GetDirectoryName(path).Replace('\\', '/') == RoomFolder) {
                paths.Add(path);
            }
        }

        paths.Sort();
        return paths;
    }

    /// <summary>
    /// Measures the renderers of a room instance: everything active except the room's own wall, its far
    /// background and the minimap preview.
    /// </summary>
    public static List<Entry> Measure(GameObject room) {
        var entries = new List<Entry>();
        Transform root = room.transform;
        foreach (Renderer renderer in room.GetComponentsInChildren<Renderer>(false)) {
            if (renderer.transform == root || !renderer.enabled || renderer.gameObject.layer == MiniMapLayer
                || renderer.name == "RoomBackground") {
                continue;
            }

            GetLocalDepthRange(root, renderer, out float min, out float max);
            entries.Add(new Entry(renderer, GetPath(root, renderer.transform), min, max, WritesDepth(renderer)));
        }

        return entries;
    }

    /// <summary>
    /// Pairs of flat opaque meshes lying on the same plane and overlapping on screen (room X/Z): the depth
    /// buffer cannot order them, so one hides part of the other depending on the draw order.
    /// </summary>
    public static List<(Entry First, Entry Second)> FindCoplanarPairs(GameObject room, List<Entry> entries) {
        var pairs = new List<(Entry, Entry)>();
        Transform root = room.transform;
        for (int i = 0; i < entries.Count; i++) {
            Entry a = entries[i];
            if (!a.WritesDepth || a.DepthMax - a.DepthMin > CoplanarTolerance) {
                continue;
            }

            for (int j = i + 1; j < entries.Count; j++) {
                Entry b = entries[j];
                if (!b.WritesDepth || b.DepthMax - b.DepthMin > CoplanarTolerance
                    || Mathf.Abs(a.DepthMin - b.DepthMin) > CoplanarTolerance) {
                    continue;
                }

                if (OverlapOnScreen(root, a.Renderer, b.Renderer)) {
                    pairs.Add((a, b));
                }
            }
        }

        return pairs;
    }

    private static bool OverlapOnScreen(Transform root, Renderer a, Renderer b) {
        GetLocalFootprint(root, a, out Vector2 minA, out Vector2 maxA);
        GetLocalFootprint(root, b, out Vector2 minB, out Vector2 maxB);
        const float margin = 0.01f;
        return minA.x + margin < maxB.x && minB.x + margin < maxA.x
            && minA.y + margin < maxB.y && minB.y + margin < maxA.y;
    }

    private static void GetLocalFootprint(Transform root, Renderer renderer, out Vector2 min, out Vector2 max) {
        Bounds bounds = renderer.bounds;
        min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
        max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
        for (int i = 0; i < 8; i++) {
            Vector3 corner = new Vector3(
                (i & 1) == 0 ? bounds.min.x : bounds.max.x,
                (i & 2) == 0 ? bounds.min.y : bounds.max.y,
                (i & 4) == 0 ? bounds.min.z : bounds.max.z);
            Vector3 local = root.InverseTransformPoint(corner);
            min = Vector2.Min(min, new Vector2(local.x, local.z));
            max = Vector2.Max(max, new Vector2(local.x, local.z));
        }
    }

    /// <summary>Whether the renderer's first material is opaque and writes depth.</summary>
    public static bool WritesDepth(Renderer renderer) {
        if (renderer is SpriteRenderer) {
            return false;
        }

        Material material = renderer.sharedMaterial;
        if (material == null) {
            return false;
        }

        if (material.HasProperty("_ZWrite")) {
            return material.GetFloat("_ZWrite") > 0.5f;
        }

        return material.renderQueue < 3000;
    }

    private static void GetLocalDepthRange(Transform root, Renderer renderer, out float min, out float max) {
        Bounds bounds = renderer.bounds;
        min = float.PositiveInfinity;
        max = float.NegativeInfinity;
        for (int i = 0; i < 8; i++) {
            Vector3 corner = new Vector3(
                (i & 1) == 0 ? bounds.min.x : bounds.max.x,
                (i & 2) == 0 ? bounds.min.y : bounds.max.y,
                (i & 4) == 0 ? bounds.min.z : bounds.max.z);
            float depth = root.InverseTransformPoint(corner).y;
            min = Mathf.Min(min, depth);
            max = Mathf.Max(max, depth);
        }
    }

    private static string BuildReport() {
        var builder = new StringBuilder();
        builder.AppendLine("Room depth audit: depth = room-local Y (toward the camera), wall at 0.");
        builder.AppendLine("Flags: COPLANAR = opaque art on the wall plane (z-fighting), BEHIND = hidden by the wall.");
        foreach (string path in FindRoomPrefabPaths()) {
            GameObject room = PrefabUtility.LoadPrefabContents(path);
            try {
                builder.AppendLine();
                builder.AppendLine($"== {path} (root renderer: {DescribeRootRenderer(room)})");
                List<Entry> entries = Measure(room);
                foreach ((Entry first, Entry second) in FindCoplanarPairs(room, entries)) {
                    builder.AppendLine($"PAIR     depth {first.DepthMin:0.0000} :: {first.Path} <-> {second.Path}");
                }

                foreach (Entry entry in entries) {
                    string flag = entry.IsCoplanarWithWall ? "COPLANAR " : entry.IsBehindWall ? "BEHIND   " : "         ";
                    Renderer renderer = entry.Renderer;
                    Material material = renderer.sharedMaterial;
                    builder.AppendLine(
                        $"{flag}depth [{entry.DepthMin,8:0.0000} ; {entry.DepthMax,8:0.0000}] "
                        + $"{renderer.GetType().Name,-14} layer={renderer.sortingLayerName} order={renderer.sortingOrder,4} "
                        + $"zwrite={(entry.WritesDepth ? 1 : 0)} queue={(material != null ? material.renderQueue : -1),5} "
                        + $"mat={(material != null ? material.name : "none")} :: {entry.Path}");
                }
            }
            finally {
                PrefabUtility.UnloadPrefabContents(room);
            }
        }

        return builder.ToString();
    }

    private static string DescribeRootRenderer(GameObject room) {
        Renderer renderer = room.GetComponent<Renderer>();
        if (renderer == null) {
            return "none";
        }

        GetLocalDepthRange(room.transform, renderer, out float min, out float max);
        return $"{renderer.sharedMaterial?.name} depth [{min:0.000} ; {max:0.000}]";
    }

    private static string GetPath(Transform root, Transform target) {
        var names = new List<string>();
        for (Transform current = target; current != null && current != root; current = current.parent) {
            names.Add(current.name);
        }

        names.Reverse();
        return string.Join("/", names);
    }
}
