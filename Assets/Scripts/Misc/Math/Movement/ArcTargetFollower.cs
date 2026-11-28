using UnityEngine;

/// <summary>
/// Converts the player's abstract aim into a world target for the arms.
/// In <see cref="ReachMode.Free"/> the target follows the cursor (or the stick tilt) anywhere
/// between <c>minReach</c> and <c>radius</c>, so the hands can come close to the body.
/// In <see cref="ReachMode.FixedRadius"/> it stays on a circle of <c>radius</c> (legacy behaviour).
/// </summary>
public class ArcTargetFollower : MonoBehaviour
{
    public enum ReachMode
    {
        FixedRadius,
        Free
    }

    public Transform circleCenter;
    [Tooltip("Free mode: maximum reach. FixedRadius mode: circle radius.")]
    public float radius = 2f;
    [SerializeField] private MonoBehaviour inputSource;
    [SerializeField, Range(0f, 1f)] private float aimDeadzone = 0.2f;

    [Header("Free Reach")]
    [SerializeField] private ReachMode reachMode = ReachMode.Free;
    [Tooltip("Optional origin of the reach (e.g. a shoulder). Defaults to circleCenter.")]
    [SerializeField] private Transform reachOrigin;
    [Tooltip("Closest distance the target may get to the origin, so the hands never collapse into the body.")]
    [SerializeField, Min(0f)] private float minReach = 0.3f;

    private Camera mainCamera;
    private IPlayerInput input;
    private Vector2 lastAimDirection = Vector2.right;
    private float lastAimDistance;
    private bool hasAimDirection;
    private bool isFacingRight = true;

    public bool IsFacingRight => isFacingRight;

    private Transform Origin => reachOrigin != null ? reachOrigin : circleCenter;

    private void Awake()
    {
        mainCamera = Camera.main;
        lastAimDistance = radius;
        CacheInput();
    }

    private void Update()
    {
        Transform origin = Origin;
        if (origin == null)
            return;

        CacheInput();
        if (input == null)
            return;

        if (reachMode == ReachMode.Free)
            UpdateFreeAim(origin);
        else
            UpdateFixedRadiusAim(origin);

        if (!hasAimDirection)
            return;

        transform.position = origin.position + (Vector3)(lastAimDirection * lastAimDistance);
        float angle = Mathf.Atan2(lastAimDirection.y, lastAimDirection.x) * Mathf.Rad2Deg;
        transform.rotation = Quaternion.Euler(0f, 0f, angle);
        isFacingRight = lastAimDirection.x >= 0f;
    }

    private void UpdateFixedRadiusAim(Transform origin)
    {
        Vector2 direction = ResolveAimOffset(origin);
        if (direction.sqrMagnitude >= aimDeadzone * aimDeadzone)
        {
            lastAimDirection = direction.normalized;
            hasAimDirection = true;
        }

        lastAimDistance = radius;
    }

    private void UpdateFreeAim(Transform origin)
    {
        Vector2 aimOffset = ResolveAimOffset(origin);

        if (input.AimIsScreenPosition)
        {
            // Mouse: the target sits under the cursor, clamped to the arm's reach.
            ApplyFreeOffset(ClampReach(aimOffset, minReach, radius, lastAimDirection));
            return;
        }

        // Stick: tilt magnitude drives the distance; releasing keeps the last pose.
        float tilt = aimOffset.magnitude;
        if (tilt < aimDeadzone)
            return;

        float t = Mathf.InverseLerp(aimDeadzone, 1f, Mathf.Min(tilt, 1f));
        Vector2 offset = aimOffset / tilt * Mathf.Lerp(minReach, radius, t);
        ApplyFreeOffset(offset);
    }

    private void ApplyFreeOffset(Vector2 offset)
    {
        float distance = offset.magnitude;
        if (distance <= 0.0001f)
            return;

        lastAimDirection = offset / distance;
        lastAimDistance = distance;
        hasAimDirection = true;
    }

    /// <summary>
    /// Clamps an aim offset between <paramref name="minReach"/> and <paramref name="maxReach"/>.
    /// A near-zero offset keeps <paramref name="fallbackDirection"/> at the minimum reach instead of
    /// snapping to an arbitrary direction.
    /// </summary>
    public static Vector2 ClampReach(Vector2 offset, float minReach, float maxReach, Vector2 fallbackDirection)
    {
        float max = Mathf.Max(0f, maxReach);
        float min = Mathf.Clamp(minReach, 0f, max);
        float distance = offset.magnitude;

        if (distance <= 0.0001f)
        {
            Vector2 fallback = fallbackDirection.sqrMagnitude > 0.0001f ? fallbackDirection.normalized : Vector2.right;
            return fallback * min;
        }

        return offset / distance * Mathf.Clamp(distance, min, max);
    }

    private Vector2 ResolveAimOffset(Transform origin)
    {
        Vector2 aim = input.Aim;
        if (!input.AimIsScreenPosition)
            return aim;

        if (mainCamera == null)
            mainCamera = Camera.main;

        if (mainCamera == null)
            return Vector2.zero;

        Vector3 aimWorld = mainCamera.ScreenToWorldPoint(aim);
        return (Vector2)(aimWorld - origin.position);
    }

    private void CacheInput()
    {
        if (input != null)
            return;

        input = inputSource as IPlayerInput;
        if (input == null)
            input = GetComponentInParent<IPlayerInput>();
    }
}
