using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Bakes the colored-cube machine (ColorCubeMachine with its slots, screens, lever, head and warp
/// followers) into the UpgradeStatsMachine prefab. Runs once by itself after a compile when the prefab
/// does not have the machine yet; also available from Cowboya > Laboratory > Bake Color Cube Machine
/// (running it again resets the generated objects to their measured positions).
/// </summary>
[InitializeOnLoad]
public static class ColorCubeMachinePrefabBaker {
    public const string PrefabPath = "Assets/Resources/Prefabs/Map/Basic/Machines/UpgradeStatsMachine.prefab";

    static ColorCubeMachinePrefabBaker() {
        EditorApplication.delayCall += BakeIfMissing;
    }

    private static void BakeIfMissing() {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) {
            return;
        }

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null || prefab.GetComponent<ColorCubeMachine>() != null) {
            return;
        }

        Bake();
    }

    [MenuItem("Cowboya/Laboratory/Bake Color Cube Machine")]
    public static void Bake() {
        if (EditorApplication.isPlaying) {
            Debug.LogWarning("[Laboratory] Stop Play mode to bake the colored-cube machine into its prefab.");
            return;
        }

        GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
        try {
            EnsureProBuilderMesh(root);
            ColorCubeMachine machine = root.GetComponent<ColorCubeMachine>();
            if (machine == null) {
                machine = root.AddComponent<ColorCubeMachine>();
            }

            if (!machine.TryBuildLayout(logFailures: true)) {
                Debug.LogWarning($"[Laboratory] Colored-cube machine not baked into {PrefabPath}.");
                return;
            }

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Debug.Log($"[Laboratory] Colored-cube machine baked into {PrefabPath}.");
        }
        finally {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    /// <summary>ProBuilder meshes are rebuilt from their shape data: make sure the body mesh exists before reading it.</summary>
    private static void EnsureProBuilderMesh(GameObject root) {
        MeshFilter filter = root.GetComponent<MeshFilter>();
        if (filter == null || filter.sharedMesh != null) {
            return;
        }

        Component proBuilderMesh = root.GetComponents<Component>()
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
