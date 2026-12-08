using System;
using UnityEngine;

/// <summary>
/// Lever of the colored-cube machine. The player grabs it and pulls the aim (cursor / stick) down: the
/// lever art flips vertically around a fixed pivot (up = +1 scale, down = -1). When released it springs
/// back up. Driven by the aim, a short downward movement is enough: no need to bend down so the hand
/// reaches low. Holders without an aim (AI) still pull it with the hand.
/// Put it on a world-aligned object with a trigger Collider2D on a layer the player can grab.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public sealed class UpgradeMachineLever : MonoBehaviour, IGrabbable, IAimDrivenGrab {
    [Tooltip("Lever art that flips (the Handle mesh).")]
    [SerializeField] private Transform handleVisual;
    [Tooltip("Fixed point the lever flips around.")]
    [SerializeField] private Transform pivot;
    [Tooltip("How far down (world units) the hand moves for a full pull.")]
    [SerializeField, Min(0.01f)] private float pullDistance = 1f;
    [Tooltip("Aim-driven pull: pull per unit of downward aim, relative to the hand pull. Above 1, a short aim movement pulls the whole lever.")]
    [SerializeField, Min(0.1f)] private float aimPullGain = 2f;
    [Tooltip("Pull amount (0..1) that triggers the machine.")]
    [SerializeField, Range(0.5f, 1f)] private float triggerThreshold = 0.9f;
    [Tooltip("Pull amount under which the lever can trigger again.")]
    [SerializeField, Range(0f, 0.5f)] private float rearmThreshold = 0.2f;
    [Tooltip("Pull lost per second once released.")]
    [SerializeField, Min(0f)] private float returnSpeed = 3f;

    private bool isHeld;
    private bool hasGrabReference;
    private float grabStartHandY;
    private float grabStartPull;
    private bool aimDriven;
    private bool hasAimReference;
    private float grabStartAimY;
    private bool armed = true;
    private bool hasBaseVisual;
    private Vector3 baseLocalPosition;
    private Vector3 baseLocalScale;
    private Vector3 pivotRestWorld;
    private float pull;

    /// <summary>Raised once when the lever reaches the bottom; it must come back up before the next time.</summary>
    public event Action PulledDown;

    /// <summary>0 = up, 1 = fully down.</summary>
    public float Pull => pull;
    public bool IsHeld => isHeld;
    public Transform HandleVisual => handleVisual;
    public Transform Pivot => pivot;

    /// <summary>Assigns the lever parts. Used by the layout builder and tests.</summary>
    public void Configure(Transform visual, Transform pivotPoint, float distance) {
        handleVisual = visual;
        pivot = pivotPoint;
        pullDistance = Mathf.Max(0.01f, distance);
        hasBaseVisual = false;
        CaptureBaseVisual(); // Now, before any warp moves the pivot.
    }

    private void Awake() {
        GetComponent<Collider2D>().isTrigger = true;
        CaptureBaseVisual();
    }

    private void Start() {
        // Flipping the Handle art changes its own warp: it follows the machine body warp through the pivot instead.
        WarpMeshXYSkew warp = handleVisual != null ? handleVisual.GetComponent<WarpMeshXYSkew>() : null;
        if (warp != null) {
            warp.enabled = false;
        }
    }

    private void LateUpdate() {
        if (!isHeld && pull > 0f) {
            SetPull(Mathf.MoveTowards(pull, 0f, returnSpeed * Time.deltaTime));
        }
        else {
            ApplyVisual(); // Follow the machine warp every frame.
        }
    }

    // ---- IGrabbable ----

    public bool CanBeGrabbed(Inventory inventory) {
        return isActiveAndEnabled;
    }

    public void OnGrab(Transform grabParent) {
        isHeld = true;
        grabStartPull = pull;
        // The grab controller reports the hand through OnAttract (grab anchor), which can differ
        // from grabParent (hold parent): take the reference on the first report to avoid a jump.
        hasGrabReference = false;
        aimDriven = false;
        hasAimReference = false;
    }

    public void OnAttract(Vector2 attractPoint) {
        // A player arm drives the lever through DriveFromAim: the hand reports are then ignored.
        if (!isHeld || aimDriven) {
            return;
        }

        if (!hasGrabReference) {
            hasGrabReference = true;
            grabStartHandY = attractPoint.y;
            return;
        }

        SetPull(grabStartPull + (grabStartHandY - attractPoint.y) / pullDistance);
    }

    public void OnRelease(Vector2 throwForce) {
        isHeld = false;
        hasGrabReference = false;
        aimDriven = false;
        hasAimReference = false;
    }

    // ---- IAimDrivenGrab ----

    /// <summary>
    /// Pulls the lever by the downward aim movement since the grab (no jump at the grab), scaled by
    /// <c>aimPullGain</c>.
    /// </summary>
    public void DriveFromAim(Vector2 aimPoint) {
        if (!isHeld) {
            return;
        }

        aimDriven = true;
        if (!hasAimReference) {
            hasAimReference = true;
            grabStartAimY = aimPoint.y;
            grabStartPull = pull;
            return;
        }

        SetPull(grabStartPull + (grabStartAimY - aimPoint.y) * aimPullGain / pullDistance);
    }

    // ---- Pull and visual ----

    /// <summary>Sets the pull (clamped to 0..1), updates the art and raises PulledDown when it reaches the bottom.</summary>
    public void SetPull(float value) {
        pull = Mathf.Clamp01(value);
        ApplyVisual();

        if (pull <= rearmThreshold) {
            armed = true;
        }
        else if (armed && pull >= triggerThreshold) {
            armed = false;
            PulledDown?.Invoke();
        }
    }

    private void CaptureBaseVisual() {
        if (hasBaseVisual || handleVisual == null) {
            return;
        }

        baseLocalPosition = handleVisual.localPosition;
        baseLocalScale = handleVisual.localScale;
        if (pivot != null) {
            WarpSurfaceFollower follower = pivot.GetComponent<WarpSurfaceFollower>();
            pivotRestWorld = follower != null ? follower.RestPosition : pivot.position;
        }

        hasBaseVisual = true;
    }

    private void ApplyVisual() {
        CaptureBaseVisual();
        if (!hasBaseVisual) {
            return;
        }

        // Local axis of the art that points up on screen (the Handle mesh is rotated).
        Vector3 localUp = handleVisual.InverseTransformDirection(Vector3.up);
        int axis = DominantAxis(localUp);
        float flip = 1f - 2f * pull; // +1 up, -1 down.

        Vector3 scale = baseLocalScale;
        scale[axis] = baseLocalScale[axis] * flip;

        Vector3 position = baseLocalPosition;
        Transform parent = handleVisual.parent;
        if (pivot != null) {
            // Keep the pivot fixed: offset along that axis, expressed in the parent space. The art is the
            // undeformed mesh, so flip around the undeformed pivot, then move it by the machine warp
            // (current pivot - undeformed pivot).
            Vector3 axisInParent = handleVisual.localRotation * AxisVector(axis);
            Vector3 pivotRestInParent = parent != null ? parent.InverseTransformPoint(pivotRestWorld) : pivotRestWorld;
            Vector3 warpWorld = pivot.position - pivotRestWorld;
            warpWorld.z = 0f;
            Vector3 warpInParent = parent != null ? parent.InverseTransformVector(warpWorld) : warpWorld;
            float pivotAlongAxis = Vector3.Dot(pivotRestInParent - baseLocalPosition, axisInParent);
            position = baseLocalPosition + warpInParent + axisInParent * (pivotAlongAxis * (1f - flip));
        }

        handleVisual.localScale = scale;
        handleVisual.localPosition = position;
    }

    private static int DominantAxis(Vector3 v) {
        float x = Mathf.Abs(v.x);
        float y = Mathf.Abs(v.y);
        float z = Mathf.Abs(v.z);
        if (x >= y && x >= z) {
            return 0;
        }

        return y >= z ? 1 : 2;
    }

    private static Vector3 AxisVector(int axis) {
        Vector3 v = Vector3.zero;
        v[axis] = 1f;
        return v;
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected() {
        if (pivot != null) {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(pivot.position, 0.03f);
        }
    }
#endif
}
