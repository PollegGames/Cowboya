using UnityEditor;
using UnityEngine;

/// <summary>
/// Editor commands that glue objects to the warped room/machine art at the place they already occupy,
/// by adding (or rebinding) a <see cref="WarpSurfaceFollower"/>. Works on scene objects and in Prefab Mode.
/// </summary>
public static class WarpSurfaceFollowerBinder {
    private const string GlueMenu = "GameObject/Cowboya/Glue To Warped Surface";
    private const string BindContextMenu = "CONTEXT/WarpSurfaceFollower/Bind At Current Position";

    [MenuItem(GlueMenu, false, 20)]
    private static void GlueSelection(MenuCommand command) {
        // Hierarchy context menus call this once per selected object: only handle the selection once.
        if (command.context != null && command.context != Selection.activeGameObject) {
            return;
        }

        int glued = 0;
        foreach (GameObject target in Selection.gameObjects) {
            if (Glue(target)) {
                glued++;
            }
        }

        Debug.Log($"[{nameof(WarpSurfaceFollowerBinder)}] Glued {glued}/{Selection.gameObjects.Length} object(s) to their warped surface.");
    }

    [MenuItem(GlueMenu, true)]
    private static bool CanGlueSelection() {
        return !Application.isPlaying && Selection.gameObjects.Length > 0;
    }

    [MenuItem(BindContextMenu)]
    private static void BindFromContext(MenuCommand command) {
        if (command.context is WarpSurfaceFollower follower) {
            Glue(follower.gameObject);
        }
    }

    [MenuItem(BindContextMenu, true)]
    private static bool CanBindFromContext() {
        return !Application.isPlaying;
    }

    /// <summary>
    /// Adds a follower to the target if needed and binds it at its current position, keeping the surface
    /// already assigned on the follower or finding the closest warped surface under it.
    /// </summary>
    public static bool Glue(GameObject target) {
        if (target == null || Application.isPlaying) {
            return false;
        }

        WarpSurfaceFollower follower = target.GetComponent<WarpSurfaceFollower>();
        MeshFilter surface = follower != null ? GetAssignedSurface(follower) : null;
        if (surface == null) {
            surface = WarpSurfaceBinding.FindSurface(target.transform);
        }

        if (surface == null) {
            Debug.LogWarning($"[{nameof(WarpSurfaceFollowerBinder)}] No warped surface (WarpMeshXYSkew) covers '{target.name}' in its parents' hierarchy.", target);
            return false;
        }

        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Glue To Warped Surface");
        bool added = false;
        if (follower == null) {
            follower = Undo.AddComponent<WarpSurfaceFollower>(target);
            added = true;
        }
        else {
            Undo.RecordObject(follower, "Glue To Warped Surface");
        }

        if (!WarpSurfaceBinding.TryBind(follower, surface, out string error)) {
            if (added) {
                Undo.DestroyObjectImmediate(follower);
            }

            Undo.CollapseUndoOperations(undoGroup);
            Debug.LogWarning($"[{nameof(WarpSurfaceFollowerBinder)}] {error}", target);
            return false;
        }

        PrefabUtility.RecordPrefabInstancePropertyModifications(follower);
        EditorUtility.SetDirty(follower);
        Undo.CollapseUndoOperations(undoGroup);
        WarnAboutConflicts(target);
        Debug.Log($"[{nameof(WarpSurfaceFollowerBinder)}] '{target.name}' glued to '{surface.name}'.", target);
        return true;
    }

    private static MeshFilter GetAssignedSurface(WarpSurfaceFollower follower) {
        SerializedProperty property = new SerializedObject(follower).FindProperty("surface");
        return property != null ? property.objectReferenceValue as MeshFilter : null;
    }

    private static void WarnAboutConflicts(GameObject target) {
        MoveWithPlayerPosition mover = target.GetComponent<MoveWithPlayerPosition>();
        if (mover != null && mover.enabled) {
            Debug.LogWarning($"[{nameof(WarpSurfaceFollowerBinder)}] '{target.name}' still has an enabled MoveWithPlayerPosition: "
                + "both move the object in LateUpdate and MoveWithPlayerPosition wins. Remove or disable it.", target);
        }

        if (target.GetComponent<Rigidbody2D>() != null) {
            Debug.LogWarning($"[{nameof(WarpSurfaceFollowerBinder)}] '{target.name}' has a Rigidbody2D: the follower overwrites its position every frame.", target);
        }
    }
}
