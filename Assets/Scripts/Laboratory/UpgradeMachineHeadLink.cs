using System;
using UnityEngine;

/// <summary>
/// Connection state between the machine head and the player's head.
/// Normal mode: <see cref="UpgradeMachineHead"/> connects it when the player plugs the grabbed head on
/// their own head. Proximity mode (step 2 fallback): connects when the player's head comes close to the anchor.
/// In both modes the link breaks automatically when the player's head goes past the maximum distance.
/// </summary>
[DisallowMultipleComponent]
public sealed class UpgradeMachineHeadLink : MonoBehaviour {
    [Tooltip("Machine-side point the distance is measured from (where the tube leaves the machine).")]
    [SerializeField] private Transform anchor;
    [Tooltip("Step 2 fallback: connect by bringing the head close to the anchor, without grabbing the machine head.")]
    [SerializeField] private bool connectByProximity;
    [Tooltip("Proximity mode only: connects when the player's head is closer than this to the anchor.")]
    [SerializeField, Min(0.01f)] private float connectRadius = 0.8f;
    [Tooltip("Connected: disconnects automatically when the plug point (on the player's head) is farther than this from the anchor.")]
    [SerializeField, Min(0.01f)] private float maxDistance = 5f;

    private Transform playerHead;
    private Vector2 plugOffset;
    private RobotStateController player;
    private bool mustLeaveBeforeReconnect;
    private float nextPlayerSearchTime;

    /// <summary>Raised when the head connects (true) or disconnects (false).</summary>
    public event Action<bool> ConnectionChanged;

    public bool IsConnected { get; private set; }
    public RobotStateController ConnectedPlayer => IsConnected ? player : null;
    public Transform ConnectedHead => IsConnected ? playerHead : null;
    public Transform Anchor => anchor;

    /// <summary>Where the machine head sits on the connected player's head.</summary>
    public Vector2 PlugPoint => playerHead != null ? (Vector2)playerHead.position + plugOffset : Vector2.zero;
    public bool ConnectByProximity => connectByProximity;
    public float ConnectRadius => connectRadius;
    public float MaxDistance => maxDistance;

    /// <summary>Assigns the anchor and distances. Used by the layout builder and tests.</summary>
    public void Configure(Transform distanceAnchor, float radius, float distance, bool proximity = false) {
        anchor = distanceAnchor;
        connectRadius = Mathf.Max(0.01f, radius);
        maxDistance = Mathf.Max(connectRadius, distance);
        connectByProximity = proximity;
    }

    /// <summary>Uses this head and player instead of searching the scene. For tests and tools.</summary>
    public void SetPlayer(Transform head, RobotStateController playerController) {
        playerHead = head;
        player = playerController;
        plugOffset = Vector2.zero;
    }

    /// <summary>Finds the player's head (and stats) in the scene. Returns false when there is no player.</summary>
    public bool TryResolvePlayer(out Transform head, out RobotStateController playerController) {
        if (playerHead == null && Time.realtimeSinceStartup >= nextPlayerSearchTime) {
            nextPlayerSearchTime = Time.realtimeSinceStartup + 0.5f;
            PlayerMovementController movement = FindFirstObjectByType<PlayerMovementController>();
            if (movement != null && movement.HeadTransform != null) {
                playerHead = movement.HeadTransform;
                player = movement.GetComponent<RobotStateController>();
            }
        }

        head = playerHead;
        playerController = player;
        return playerHead != null;
    }

    private void Update() {
        if (connectByProximity) {
            TryResolvePlayer(out _, out _);
        }

        UpdateConnection();
    }

    /// <summary>Breaks the link past the max distance; in proximity mode also connects when close.</summary>
    public void UpdateConnection() {
        if (anchor == null || playerHead == null) {
            if (IsConnected) {
                SetConnected(false);
            }
            return;
        }

        float distance = Vector2.Distance(PlugPoint, anchor.position);
        if (IsConnected) {
            if (distance > maxDistance) {
                Debug.Log("[Laboratory] Machine head disconnected: the player went too far.", this);
                SetConnected(false);
            }
            return;
        }

        if (!connectByProximity) {
            return;
        }

        if (mustLeaveBeforeReconnect) {
            if (distance > connectRadius) {
                mustLeaveBeforeReconnect = false;
            }
            return;
        }

        if (distance <= connectRadius) {
            SetConnected(true);
        }
    }

    /// <summary>
    /// Connects the machine head to this player's head (the player plugged it). The plug point is the head
    /// position plus <paramref name="offset"/>; it must be within the max distance or the call is refused.
    /// </summary>
    public bool Connect(Transform head, RobotStateController playerController, Vector2 offset = default) {
        if (head == null || IsConnected) {
            return false;
        }

        if (anchor != null && Vector2.Distance((Vector2)head.position + offset, anchor.position) > maxDistance) {
            return false;
        }

        playerHead = head;
        player = playerController;
        plugOffset = offset;
        SetConnected(true);
        return true;
    }

    /// <summary>Disconnects (the player pulled the head off). No-op when not connected.</summary>
    public void Disconnect() {
        if (IsConnected) {
            SetConnected(false);
        }
    }

    /// <summary>
    /// Detaches the head at the end of the procedure. In proximity mode the player must move away
    /// before it connects again.
    /// </summary>
    public void Detach() {
        if (!IsConnected) {
            return;
        }

        mustLeaveBeforeReconnect = true;
        SetConnected(false);
    }

    private void SetConnected(bool connected) {
        IsConnected = connected;
        if (connected) {
            Debug.Log("[Laboratory] Machine head connected to the player.", this);
        }

        ConnectionChanged?.Invoke(connected);
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected() {
        if (anchor == null) {
            return;
        }

        if (connectByProximity) {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(anchor.position, connectRadius);
        }

        Gizmos.color = new Color(1f, 0.5f, 0f);
        Gizmos.DrawWireSphere(anchor.position, maxDistance);
    }
#endif
}
