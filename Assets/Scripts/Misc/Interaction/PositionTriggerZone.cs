using UnityEngine;
using UnityEngine.Events;

[System.Serializable]
public class ColliderEvent : UnityEvent<Collider2D> { }

public class PositionTriggerZone : MonoBehaviour
{
    [Header("Zone Settings")]
    public Vector2 zoneSize = new Vector2(2, 2);  // Width and height of the detection zone
    public Vector2 offset = Vector2.zero;         // Optional offset from the zone’s position
    public LayerMask detectionLayer;              // Layers to detect

    [Header("Events")]
    public ColliderEvent onEnter = new ColliderEvent(); // Event to pass the detected collider
    public UnityEvent onExit = new UnityEvent();

    private bool hasEntered = false;

    /// <summary>
    /// Returns every collider currently inside the configured zone and detection layer.
    /// </summary>
    public Collider2D[] GetOverlappingColliders() {
        return Physics2D.OverlapBoxAll(WorldCenter, WorldSize, 0f, detectionLayer);
    }

    /// <summary>
    /// Zone size in world units: follows the scale of the room (a room stretched in the scene gets a
    /// zone as wide as its doors).
    /// </summary>
    public Vector2 WorldSize {
        get {
            Vector3 scale = transform.lossyScale;
            return new Vector2(zoneSize.x * Mathf.Abs(scale.x), zoneSize.y * Mathf.Abs(scale.y));
        }
    }

    /// <summary>Zone centre in world units (offset scaled like the size).</summary>
    public Vector2 WorldCenter {
        get {
            Vector3 scale = transform.lossyScale;
            return (Vector2)transform.position + new Vector2(offset.x * scale.x, offset.y * scale.y);
        }
    }

    private void Update()
    {
        // Check if any collider on the target layers is inside the zone
        Collider2D hit = Physics2D.OverlapBox(WorldCenter, WorldSize, 0f, detectionLayer);

        bool isInside = hit != null;

        if (isInside && !hasEntered)
        {
            hasEntered = true;
            OnEnterZone(hit);
        }
        else if (!isInside && hasEntered)
        {
            hasEntered = false;
            OnExitZone();
        }
    }

    protected virtual void OnEnterZone(Collider2D collider)
    {
        onEnter?.Invoke(collider); // Pass the detected collider
    }

    protected virtual void OnExitZone()
    {
        onExit?.Invoke();
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = new Color(1, 1, 0, 0.3f); // Light yellow
        Vector3 size = new Vector3(WorldSize.x, WorldSize.y, 1f);
        Gizmos.DrawCube(new Vector3(WorldCenter.x, WorldCenter.y, transform.position.z), size);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1, 0.9f, 0.2f, 0.6f); // Brighter yellow
        Vector3 size = new Vector3(WorldSize.x, WorldSize.y, 1f);
        Gizmos.DrawCube(new Vector3(WorldCenter.x, WorldCenter.y, transform.position.z), size);
    }
}
