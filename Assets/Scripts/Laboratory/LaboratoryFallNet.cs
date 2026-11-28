using UnityEngine;

/// <summary>
/// Safety net under the laboratory: a loose cube that falls out of the level is put back on
/// the chute that drops cubes of its type. The same cube object is moved, so it is never
/// duplicated nor lost from the laboratory counts.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider2D))]
public sealed class LaboratoryFallNet : MonoBehaviour {
    [Tooltip("Also respawn cubes found below the top of the net, in case a fast cube goes through the trigger "
        + "between two physics steps.")]
    [SerializeField] private bool sweepBelowNet = true;
    [Tooltip("Seconds between two sweeps for cubes below the net.")]
    [SerializeField, Min(0.05f)] private float sweepIntervalSeconds = 0.5f;
    [Tooltip("Logs a [Laboratory] line each time a cube is caught.")]
    [SerializeField] private bool logRespawns = true;
    [Tooltip("Gizmo color of the net in the Scene view.")]
    [SerializeField] private Color gizmoColor = new Color(1f, 0.55f, 0f, 0.35f);

    private BoxCollider2D area;
    private float nextSweepTime;
    private int respawnedCubeCount;
    private bool warnedMissingSpawner;

    /// <summary>Number of cubes this net has put back on a chute.</summary>
    public int RespawnedCubeCount => respawnedCubeCount;

    /// <summary>World Y of the top of the net: cubes below it are out of the level.</summary>
    public float TopY {
        get {
            BoxCollider2D box = GetArea();
            if (box == null) {
                return transform.position.y;
            }

            // Computed from the authored box so it does not depend on the physics shape being synced.
            float halfHeight = box.size.y * 0.5f * Mathf.Abs(transform.lossyScale.y);
            return transform.TransformPoint(box.offset).y + halfHeight;
        }
    }

    private void Reset() {
        BoxCollider2D box = GetComponent<BoxCollider2D>();
        box.isTrigger = true;
        box.size = new Vector2(500f, 20f);
    }

    private void Awake() {
        BoxCollider2D box = GetArea();
        if (box != null) {
            box.isTrigger = true;
        }
    }

    private void OnTriggerEnter2D(Collider2D other) {
        CubePickup cube = FindCube(other);
        if (cube != null) {
            TryCatch(cube);
        }
    }

    private void FixedUpdate() {
        if (!sweepBelowNet || Time.time < nextSweepTime) {
            return;
        }

        nextSweepTime = Time.time + sweepIntervalSeconds;
        CatchCubesBelowNet();
    }

    /// <summary>
    /// Respawns every loose cube lying below the top of the net. Returns how many were caught.
    /// </summary>
    public int CatchCubesBelowNet() {
        float topY = TopY;
        int caught = 0;
        CubePickup[] cubes = FindObjectsByType<CubePickup>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        foreach (CubePickup cube in cubes) {
            if (cube.transform.position.y < topY && TryCatch(cube)) {
                caught++;
            }
        }

        return caught;
    }

    /// <summary>
    /// Puts one fallen cube back on its chute. Cubes held or carried (joint on, or body not dynamic)
    /// are left alone.
    /// </summary>
    public bool TryCatch(CubePickup cube) {
        if (cube == null || !cube.gameObject.activeInHierarchy || !IsLoose(cube)) {
            return false;
        }

        if (!LaboratoryCollectedCubeSpawner.TryResolveCubeType(cube, out LaboratoryCubeType type)) {
            return false;
        }

        LaboratoryCollectedCubeSpawner spawner = LaboratoryCollectedCubeSpawner.FindRespawnSpawner(type);
        if (spawner == null) {
            if (!warnedMissingSpawner) {
                warnedMissingSpawner = true;
                Debug.LogWarning(
                    $"[Laboratory] {name} caught '{cube.name}' but no cube chute is active to respawn it.",
                    this);
            }

            return false;
        }

        if (!spawner.RespawnFallenCube(cube)) {
            return false;
        }

        respawnedCubeCount++;
        if (logRespawns) {
            Debug.Log($"[Laboratory] {type} cube '{cube.name}' fell out of the level: respawned at {spawner.name}.", this);
        }

        return true;
    }

    private static bool IsLoose(CubePickup cube) {
        TargetJoint2D joint = cube.GetComponent<TargetJoint2D>();
        if (joint != null && joint.enabled) {
            return false;
        }

        Rigidbody2D body = cube.GetComponent<Rigidbody2D>();
        return body == null || (body.simulated && body.bodyType == RigidbodyType2D.Dynamic);
    }

    private static CubePickup FindCube(Collider2D other) {
        if (other == null) {
            return null;
        }

        if (other.attachedRigidbody != null
            && other.attachedRigidbody.TryGetComponent(out CubePickup bodyCube)) {
            return bodyCube;
        }

        return other.GetComponentInParent<CubePickup>();
    }

    private BoxCollider2D GetArea() {
        if (area == null) {
            area = GetComponent<BoxCollider2D>();
        }

        return area;
    }

    private void OnDrawGizmos() {
        BoxCollider2D box = GetArea();
        if (box == null) {
            return;
        }

        Bounds bounds = box.bounds;
        Gizmos.color = gizmoColor;
        Gizmos.DrawCube(bounds.center, bounds.size);
        Gizmos.color = new Color(gizmoColor.r, gizmoColor.g, gizmoColor.b, 1f);
        Gizmos.DrawWireCube(bounds.center, bounds.size);

        // Net mesh lines so it reads as a net in the Scene view.
        const int cells = 40;
        float step = bounds.size.x / cells;
        for (int i = 1; i < cells; i++) {
            float x = bounds.min.x + step * i;
            Gizmos.DrawLine(new Vector3(x, bounds.min.y, bounds.center.z), new Vector3(x, bounds.max.y, bounds.center.z));
        }
    }
}
