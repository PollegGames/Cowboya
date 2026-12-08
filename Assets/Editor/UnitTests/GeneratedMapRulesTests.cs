using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>
/// Generates many seeded maps through the real MapManager prefab (real GridBuilder,
/// RoomProcessor, RoomRenderer and room prefabs) and checks the spawned rooms against
/// the rules of Docs/Generated_Map_Room_Selection_Design_2026-10-08.md.
/// Each case reports every violation it finds instead of stopping at the first one.
/// </summary>
public class GeneratedMapRulesTests {
    private const string MapManagerPrefabPath = "Assets/Resources/Prefabs/Map/MapManager.prefab";
    private const int SeedsPerCase = 25;

    private static readonly POIType[] FixedSlots = {
        POIType.Resting, POIType.Reception, POIType.Security,
        POIType.Spawning, POIType.Garage, POIType.Conveyor
    };

    private static readonly HashSet<POIType> RandomPool = new HashSet<POIType> {
        POIType.Resting, POIType.Security, POIType.Spawning, POIType.Furnace,
        POIType.Junks, POIType.Deads, POIType.CubeCollector
    };

    private static readonly POIType[] UniqueTypes = { POIType.Reception, POIType.Garage, POIType.Conveyor };

    private static readonly Dictionary<POIType, string> PoiPrefabFields = new Dictionary<POIType, string> {
        { POIType.Reception, "receptionPOI_Prefab" },
        { POIType.Security, "securityPOI_Prefab" },
        { POIType.Resting, "restingPOI_Prefab" },
        { POIType.Spawning, "spawningPOI_Prefab" },
        { POIType.Garage, "garagePOI_Prefab" },
        { POIType.Conveyor, "conveyorPOI_Prefab" },
        { POIType.Furnace, "furnacePOI_Prefab" },
        { POIType.Junks, "junksPOI_Prefab" },
        { POIType.Deads, "deadsPOI_Prefab" },
        { POIType.CubeCollector, "cubeCollectorPOI_Prefab" }
    };

    private static readonly Dictionary<UsageType, string> UsagePrefabFields = new Dictionary<UsageType, string> {
        { UsageType.Start, "startPrefab" },
        { UsageType.End, "endPrefab" },
        { UsageType.PathToPOI, "pathToPOIPrefab" },
        { UsageType.Work, "workPrefab" }
    };

    private readonly List<string> loggedErrors = new List<string>();
    private bool previousIgnoreFailingMessages;

    /// <summary>Map sizes used by the run: Level 4, Level 5, then dynamic growth up to the caps.</summary>
    public static IEnumerable<TestCaseData> MapCases() {
        yield return new TestCaseData(4, 2, 3, 0f, 1).SetName("Rules_Level4Size_4x2_3POI");
        yield return new TestCaseData(3, 4, 6, 0f, 1).SetName("Rules_Level5Size_3x4_6POI");
        yield return new TestCaseData(4, 4, 9, 0f, 2).SetName("Rules_Level6Size_4x4_9POI");
        yield return new TestCaseData(3, 5, 9, 0f, 2).SetName("Rules_Level6Size_3x5_9POI");
        yield return new TestCaseData(5, 5, 12, 0f, 3).SetName("Rules_5x5_12POI");
        yield return new TestCaseData(6, 6, 15, -20f, 4).SetName("Rules_6x6_15POI_BadMorality");
        yield return new TestCaseData(6, 6, 15, 5f, 4).SetName("Rules_6x6_15POI_GoodMorality");
        yield return new TestCaseData(8, 7, 18, 0f, 5).SetName("Rules_8x7_18POI");
        yield return new TestCaseData(10, 10, 20, 0f, 6).SetName("Rules_MaxSize_10x10_20POI");
        yield return new TestCaseData(3, 2, 5, 0f, 0).SetName("Rules_TooSmall_3x2_5POI_Clamped");
    }

    [SetUp]
    public void SetUp() {
        loggedErrors.Clear();
        previousIgnoreFailingMessages = LogAssert.ignoreFailingMessages;
        LogAssert.ignoreFailingMessages = true;
        Application.logMessageReceived += OnLog;
    }

    [TearDown]
    public void TearDown() {
        Application.logMessageReceived -= OnLog;
        LogAssert.ignoreFailingMessages = previousIgnoreFailingMessages;
    }

    private void OnLog(string condition, string stackTrace, LogType type) {
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            loggedErrors.Add(condition);
    }

    [TestCaseSource(nameof(MapCases))]
    public void SpawnedRooms_RespectGenerationRules(int width, int height, int poiCount, float morality, int enemies) {
        var report = new StringBuilder();
        int failingSeeds = 0;

        for (int i = 0; i < SeedsPerCase; i++) {
            string seed = (1000 + i * 7919).ToString();
            List<string> violations = GenerateAndCheck(width, height, poiCount, morality, enemies, seed);
            if (violations.Count == 0)
                continue;

            failingSeeds++;
            report.AppendLine($"seed {seed}:");
            foreach (string v in violations.Distinct())
                report.AppendLine("   - " + v);
        }

        if (failingSeeds > 0)
            Assert.Fail($"{failingSeeds}/{SeedsPerCase} maps break the rules ({width}x{height}, {poiCount} POI, morality {morality}):\n{report}");
    }

    [Test]
    public void SameSeedConfigAndMorality_SpawnSameRooms() {
        var report = new StringBuilder();
        foreach (var (w, h, poi) in new[] { (4, 2, 3), (3, 4, 6), (6, 6, 15), (10, 10, 20) }) {
            for (int i = 0; i < 5; i++) {
                string seed = (42 + i * 131).ToString();
                string first = Snapshot(w, h, poi, -8f, 2, seed);
                string second = Snapshot(w, h, poi, -8f, 2, seed);
                if (first != second)
                    report.AppendLine($"{w}x{h} {poi} POI seed {seed}: layouts differ\n  1: {first}\n  2: {second}");
            }
        }

        if (report.Length > 0)
            Assert.Fail(report.ToString());
    }

    [Test]
    public void ShippedSeededLevels4And5_AreStableAndValid() {
        var report = new StringBuilder();
        foreach (string path in new[] {
            "Assets/Scripts/ScriptObjects/Setup Level 4.asset",
            "Assets/Scripts/ScriptObjects/Setup Level 5.asset" }) {
            var cfg = AssetDatabase.LoadAssetAtPath<RunMapConfigSO>(path);
            Assert.IsNotNull(cfg, path);

            foreach (float morality in new[] { -20f, 0f, 5f }) {
                List<string> violations = GenerateAndCheck(cfg.gridWidth, cfg.gridHeight, cfg.poiCount, morality, cfg.enemiesCount, cfg.seed);
                foreach (string v in violations.Distinct())
                    report.AppendLine($"{path} (morality {morality}): {v}");
            }

            string neutral = Snapshot(cfg.gridWidth, cfg.gridHeight, cfg.poiCount, 0f, cfg.enemiesCount, cfg.seed);
            string bad = Snapshot(cfg.gridWidth, cfg.gridHeight, cfg.poiCount, -20f, cfg.enemiesCount, cfg.seed);
            string good = Snapshot(cfg.gridWidth, cfg.gridHeight, cfg.poiCount, 5f, cfg.enemiesCount, cfg.seed);
            if (neutral != bad || neutral != good)
                report.AppendLine($"{path}: layout changes with morality although every POI is a fixed slot.");
        }

        if (report.Length > 0)
            Assert.Fail(report.ToString());
    }

    // ------------------------------------------------------------------ generation

    private List<string> GenerateAndCheck(int width, int height, int poiCount, float morality, int enemies, string seed) {
        var violations = new List<string>();
        loggedErrors.Clear();

        MapManager manager = null;
        try {
            manager = Generate(width, height, poiCount, morality, enemies, seed, out Dictionary<Vector2, GameObject> rooms);
            foreach (string error in loggedErrors)
                violations.Add("error logged during generation: " + FirstLine(error));
            CheckRules(manager, rooms, width, height, poiCount, enemies, violations);
        } catch (System.Exception ex) {
            violations.Add($"generation threw {ex.GetType().Name}: {FirstLine(ex.Message)}");
        } finally {
            if (manager != null)
                Object.DestroyImmediate(manager.gameObject);
        }

        return violations;
    }

    private string Snapshot(int width, int height, int poiCount, float morality, int enemies, string seed) {
        MapManager manager = null;
        try {
            manager = Generate(width, height, poiCount, morality, enemies, seed, out Dictionary<Vector2, GameObject> rooms);
            return string.Join(" ", rooms
                .OrderBy(r => r.Key.y).ThenBy(r => r.Key.x)
                .Select(r => {
                    var p = r.Value.GetComponent<RoomProperties>();
                    return $"({r.Key.x},{r.Key.y}){p.usageType}/{p.poiType}/{p.POISlot}";
                }));
        } finally {
            if (manager != null)
                Object.DestroyImmediate(manager.gameObject);
        }
    }

    private static MapManager Generate(int width, int height, int poiCount, float morality, int enemies, string seed,
        out Dictionary<Vector2, GameObject> rooms) {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(MapManagerPrefabPath);
        Assert.IsNotNull(prefab, MapManagerPrefabPath);

        GameObject instance = Object.Instantiate(prefab);
        var manager = instance.GetComponent<MapManager>();
        manager.Construct(
            instance.AddComponent<GridBuilder>(),
            instance.AddComponent<RoomRenderer>(),
            instance.AddComponent<RoomProcessor>());

        var cfg = ScriptableObject.CreateInstance<RunMapConfigSO>();
        cfg.gridWidth = width;
        cfg.gridHeight = height;
        cfg.poiCount = poiCount;
        cfg.enemiesCount = enemies;
        cfg.seed = seed;

        manager.BuildFromConfig(cfg);
        SetPrivate(manager, "morality", morality);
        manager.InitializeGrid();

        rooms = GetPrivate<Dictionary<Vector2, GameObject>>(manager, "roomInstances")
            ?? new Dictionary<Vector2, GameObject>();
        return manager;
    }

    // ------------------------------------------------------------------ rules

    private static void CheckRules(MapManager manager, Dictionary<Vector2, GameObject> rooms,
        int width, int height, int poiCount, int enemies, List<string> violations) {
        // 1. One spawned room per cell, each carrying RoomProperties at its grid position.
        if (rooms.Count != width * height)
            violations.Add($"spawned {rooms.Count} rooms for a {width}x{height} grid ({width * height} cells).");

        var props = new Dictionary<Vector2Int, RoomProperties>();
        foreach (var kvp in rooms) {
            if (kvp.Value == null) {
                violations.Add($"room at {kvp.Key} is null.");
                continue;
            }
            var p = kvp.Value.GetComponent<RoomProperties>();
            if (p == null) {
                violations.Add($"room {kvp.Value.name} at {kvp.Key} has no RoomProperties.");
                continue;
            }
            var pos = new Vector2Int((int)kvp.Key.x, (int)kvp.Key.y);
            if (p.GridPosition != pos)
                violations.Add($"room at {pos} reports GridPosition {p.GridPosition}.");
            props[pos] = p;
        }

        // 2. Exactly one Start and one End, on distinct corners. No Blocked cell.
        var starts = props.Where(p => p.Value.usageType == UsageType.Start).Select(p => p.Key).ToList();
        var ends = props.Where(p => p.Value.usageType == UsageType.End).Select(p => p.Key).ToList();
        if (starts.Count != 1) violations.Add($"{starts.Count} Start rooms (expected 1).");
        if (ends.Count != 1) violations.Add($"{ends.Count} End rooms (expected 1).");
        foreach (var s in starts.Concat(ends))
            if (!IsCorner(s, width, height))
                violations.Add($"Start/End at {s} is not a corner.");
        int blocked = props.Count(p => p.Value.usageType == UsageType.Blocked);
        if (blocked > 0) violations.Add($"{blocked} Blocked rooms (generation must never create any).");

        // 3. POI count: configured count clamped to the cells left after Start, End and the
        //    lift column (one lift cell per floor; lifts can never be Start, End or a POI).
        var pois = props.Where(p => p.Value.usageType == UsageType.POI)
            .OrderBy(p => p.Value.POISlot).ToList();
        int liftCells = width >= 3 && height >= 2 ? height : 0;
        int expectedPois = Mathf.Clamp(poiCount, 0, width * height - 2 - liftCells);
        if (pois.Count != expectedPois)
            violations.Add($"{pois.Count} POI rooms spawned, expected {expectedPois}. Missing slots: [{MissingSlots(pois.Select(p => p.Value.POISlot), expectedPois)}].");

        // 4. Slots are 1..N, unique; fixed slots 1-6; slot 7+ from the random pool.
        var slots = pois.Select(p => p.Value.POISlot).ToList();
        if (slots.Distinct().Count() != slots.Count)
            violations.Add($"duplicate POI slots: [{string.Join(",", slots)}].");
        foreach (var poi in pois) {
            int slot = poi.Value.POISlot;
            POIType type = poi.Value.poiType;
            if (slot < 1 || slot > expectedPois)
                violations.Add($"POI at {poi.Key} has slot {slot} outside 1..{expectedPois}.");
            else if (slot <= FixedSlots.Length && type != FixedSlots[slot - 1])
                violations.Add($"slot {slot} at {poi.Key} is {type}, expected {FixedSlots[slot - 1]}.");
            else if (slot > FixedSlots.Length && !RandomPool.Contains(type))
                violations.Add($"slot {slot} at {poi.Key} is {type}, not in the slot-7+ random pool.");
        }

        // 5. Reception, Garage and Conveyor appear at most once.
        foreach (POIType unique in UniqueTypes) {
            int count = pois.Count(p => p.Value.poiType == unique);
            if (count > 1) violations.Add($"{unique} appears {count} times (must be unique).");
        }

        // 6. Non-POI rooms carry no POI type / slot.
        foreach (var p in props.Where(p => p.Value.usageType != UsageType.POI))
            if (p.Value.poiType != POIType.None || p.Value.POISlot != 0)
                violations.Add($"{p.Value.usageType} room at {p.Key} still carries POI {p.Value.poiType} slot {p.Value.POISlot} (a POI was overwritten).");

        // 7. The spawned prefab matches the cell's role.
        foreach (var kvp in rooms) {
            var p = kvp.Value != null ? kvp.Value.GetComponent<RoomProperties>() : null;
            if (p == null) continue;
            string field = p.usageType == UsageType.POI
                ? (PoiPrefabFields.TryGetValue(p.poiType, out string f) ? f : null)
                : (UsagePrefabFields.TryGetValue(p.usageType, out string u) ? u : null);
            if (field == null) {
                violations.Add($"no expected prefab for {p.usageType}/{p.poiType} at {kvp.Key}.");
                continue;
            }
            var expected = GetPrivate<GameObject>(manager, field);
            string actual = kvp.Value.name.Replace("(Clone)", "").Trim();
            if (expected == null || actual != expected.name)
                violations.Add($"{p.usageType}/{p.poiType} at {kvp.Key} spawned '{actual}', expected '{(expected != null ? expected.name : "null")}'.");
        }

        // 8. Outer edges: no door out of the map except the End victory door; no lift out of the map.
        foreach (var p in props) {
            var r = p.Value;
            bool isEnd = r.usageType == UsageType.End;
            if (p.Key.x == 0 && r.HasLeftDoor && !(isEnd && r.IsVictoryDoorLeft))
                violations.Add($"{r.usageType} at {p.Key} has a left door leading out of the map.");
            if (p.Key.x == width - 1 && r.HasRightDoor && !(isEnd && r.IsVictoryDoorRight))
                violations.Add($"{r.usageType} at {p.Key} has a right door leading out of the map.");
            if (p.Key.y == 0 && r.HasLiftDown)
                violations.Add($"{r.usageType} at {p.Key} has a lift going below the map.");
            if (p.Key.y == height - 1 && r.HasLiftUp)
                violations.Add($"{r.usageType} at {p.Key} has a lift going above the map.");
            if (!isEnd && (r.IsVictoryDoorLeft || r.IsVictoryDoorRight))
                violations.Add($"{r.usageType} at {p.Key} has a victory door.");
        }

        // 9. Lifts only in lift rooms, and always paired with the room above/below.
        foreach (var p in props) {
            var r = p.Value;
            if ((r.HasLiftUp || r.HasLiftDown) && r.usageType != UsageType.PathToPOI)
                violations.Add($"{r.usageType} at {p.Key} has a lift but is not a lift room.");
            if (r.HasLiftUp && (!props.TryGetValue(p.Key + Vector2Int.up, out var above) || !above.HasLiftDown))
                violations.Add($"lift up at {p.Key} has no matching lift down above it.");
            if (r.HasLiftDown && (!props.TryGetValue(p.Key + Vector2Int.down, out var below) || !below.HasLiftUp))
                violations.Add($"lift down at {p.Key} has no matching lift up below it.");
        }

        // 10. Doors between neighbours agree on both sides.
        foreach (var p in props) {
            if (!props.TryGetValue(p.Key + Vector2Int.right, out var right)) continue;
            if (p.Value.HasRightDoor != right.HasLeftDoor)
                violations.Add($"door between {p.Key} and {p.Key + Vector2Int.right} exists on one side only.");
        }

        // 11. End room: victory door on its map edge; badge-locked when there are enemies.
        foreach (var e in ends) {
            var r = props[e];
            bool onLeft = e.x == 0, onRight = e.x == width - 1;
            if (onLeft && !r.IsVictoryDoorLeft && !(onRight && r.IsVictoryDoorRight))
                violations.Add($"End at {e} has no victory door on the left edge.");
            if (onRight && !onLeft && !r.IsVictoryDoorRight)
                violations.Add($"End at {e} has no victory door on the right edge.");
            bool locked = r.HasLeftDoorLocked || r.HasRightDoorLocked;
            if (enemies > 0 && !locked)
                violations.Add($"End at {e} is not badge-locked although the map has {enemies} enemies.");
            if (enemies <= 0 && locked)
                violations.Add($"End at {e} is badge-locked although the map has no enemies.");
        }

        // 12. Every room (especially every POI and the End) is reachable from Start.
        if (starts.Count == 1) {
            HashSet<Vector2Int> reached = Reachable(props, starts[0]);
            foreach (var p in props.Where(p => !reached.Contains(p.Key)))
                violations.Add($"{p.Value.usageType}{(p.Value.usageType == UsageType.POI ? "/" + p.Value.poiType : "")} at {p.Key} is unreachable from Start.");
        }

        // 13. Every floor is linked to the next one by at least one lift.
        for (int y = 0; y < height - 1; y++) {
            bool linked = false;
            for (int x = 0; x < width && !linked; x++)
                linked = props.TryGetValue(new Vector2Int(x, y), out var a) && a.HasLiftUp;
            if (!linked)
                violations.Add($"no lift between floor {y} and floor {y + 1}.");
        }
    }

    private static HashSet<Vector2Int> Reachable(Dictionary<Vector2Int, RoomProperties> props, Vector2Int start) {
        var seen = new HashSet<Vector2Int> { start };
        var queue = new Queue<Vector2Int>();
        queue.Enqueue(start);
        while (queue.Count > 0) {
            var pos = queue.Dequeue();
            var r = props[pos];
            TryVisit(r.HasRightDoor, pos + Vector2Int.right, n => n.HasLeftDoor);
            TryVisit(r.HasLeftDoor, pos + Vector2Int.left, n => n.HasRightDoor);
            TryVisit(r.HasLiftUp, pos + Vector2Int.up, n => n.HasLiftDown);
            TryVisit(r.HasLiftDown, pos + Vector2Int.down, n => n.HasLiftUp);

            void TryVisit(bool open, Vector2Int next, System.Func<RoomProperties, bool> openBack) {
                if (!open || seen.Contains(next) || !props.TryGetValue(next, out var n) || !openBack(n))
                    return;
                seen.Add(next);
                queue.Enqueue(next);
            }
        }
        return seen;
    }

    // ------------------------------------------------------------------ helpers

    private static bool IsCorner(Vector2Int p, int w, int h) {
        return (p.x == 0 || p.x == w - 1) && (p.y == 0 || p.y == h - 1);
    }

    private static string MissingSlots(IEnumerable<int> present, int expected) {
        var set = new HashSet<int>(present);
        return string.Join(",", Enumerable.Range(1, Mathf.Max(0, expected)).Where(s => !set.Contains(s))
            .Select(s => s <= FixedSlots.Length ? $"{s}:{FixedSlots[s - 1]}" : s.ToString()));
    }

    private static string FirstLine(string s) {
        if (string.IsNullOrEmpty(s)) return s;
        int i = s.IndexOf('\n');
        return i < 0 ? s : s.Substring(0, i);
    }

    private static T GetPrivate<T>(object target, string field) where T : class {
        return typeof(MapManager).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(target) as T;
    }

    private static void SetPrivate(object target, string field, object value) {
        var info = typeof(MapManager).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.IsNotNull(info, $"MapManager.{field} not found");
        info.SetValue(target, value);
    }
}
