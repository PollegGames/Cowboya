using System.Collections;
using UnityEngine;

public class DoorController : MonoBehaviour
{
    [Header("Door Parts")]
    public Transform leftPanel;
    public Transform rightPanel;
    public Collider2D solidCollider;
    public float openDistance = 1f;
    public float openSpeed = 2f;

    [Header("Door Settings")]
    public RoomManager roomManager;
    public Vector2 moveDirection = Vector2.right; // Direction of the door movement (left/right)

    [Header("Door Security Settings")]
    public bool isWall = false;
    public bool normalRequiresBadge = false;
    public bool alarmLocksDoor = false;

    [Header("Door Display Panel (optional)")]
    public Renderer statusPanelRenderer;
    public Material normalMaterial;
    public Material lockedMaterial;
    public Material blockedMaterial;

    private bool isAlarmActive = false;
    private bool isRevolt = false;
    private bool isOpen = false;
    private bool isAnimating = false;
    private bool isExternallyLocked = false;
    private bool hasStarted = false;

    /// <summary>True while another system keeps this door shut (for example a locked laboratory room).</summary>
    public bool IsExternallyLocked => isExternallyLocked;

    /// <summary>Side of its room this door closes: -1 left, +1 right, 0 unknown.</summary>
    public int Side => moveDirection == Vector2.left ? -1 : moveDirection == Vector2.right ? 1 : 0;

    /// <summary>
    /// True when a robot without a security badge (a Worker) cannot get through this door right now:
    /// wall, locked from outside, locked victory exit, badge door, or door locked by the alarm. A revolt opens it.
    /// </summary>
    public bool BlocksRobotsWithoutBadge {
        get {
            if (isWall || isExternallyLocked || IsVictoryExitLocked())
                return true;
            if (isRevolt)
                return false;

            return (isAlarmActive && alarmLocksDoor) || (!isAlarmActive && normalRequiresBadge);
        }
    }

    private Vector3 leftClosedPos;
    private Vector3 rightClosedPos;
    private Vector3 leftOpenPos;
    private Vector3 rightOpenPos;

    private int entitiesInside = 0;
    private int securityEntitiesInside = 0;

    [Header("Door Settings")]
    public float safetyCheckInterval = 5f;

    [Header("Victory")]
    public bool isVictoryDoor = false;
    private LevelEndVictoryTrigger victoryTrigger;

    private void Start()
    {
        RefreshFromRoomProperties();
        CachePanelPositions();

        if (solidCollider != null)
            solidCollider.enabled = true;

        if (roomManager != null)
            roomManager.OnRoomAlarmChanged += OnRoomAlarmChanged;

        hasStarted = true;
        UpdateStatusPanel();
        // Start the safety check coroutine
        StartCoroutine(SafetyCheckRoutine());
    }

    /// <summary>
    /// Keeps the door closed and shown as blocked, whatever its room configuration says.
    /// Can be called before the door has started.
    /// </summary>
    public void SetExternalLock(bool locked)
    {
        isExternallyLocked = locked;
        if (hasStarted)
            EvaluateDoorState();
    }

    public void RefreshFromRoomProperties()
    {
        if (roomManager == null || roomManager.roomProperties == null)
            return;

        if (moveDirection == Vector2.left)
        {
            isWall = !roomManager.roomProperties.HasLeftDoor;
            normalRequiresBadge = roomManager.roomProperties.HasLeftDoorLocked;
            isVictoryDoor = roomManager.roomProperties.IsVictoryDoorLeft;
        }
        else if (moveDirection == Vector2.right)
        {
            isWall = !roomManager.roomProperties.HasRightDoor;
            normalRequiresBadge = roomManager.roomProperties.HasRightDoorLocked;
            isVictoryDoor = roomManager.roomProperties.IsVictoryDoorRight;
        }

        UpdateStatusPanel();
    }

    /// <summary>
    /// Associates this victory door with the trigger that controls its exit.
    /// </summary>
    public void SetVictoryTrigger(LevelEndVictoryTrigger trigger)
    {
        victoryTrigger = trigger;
    }

    private IEnumerator SafetyCheckRoutine()
    {
        while (true)
        {
            yield return new WaitForSeconds(safetyCheckInterval);

            if (isWall || isExternallyLocked)
            {
                CloseDoor(forceClose: true);
                continue;
            }

            // Re-use your centralized logic
            EvaluateDoorState();
        }
    }
    private void OnDestroy()
    {
        if (roomManager != null)
            roomManager.OnRoomAlarmChanged -= OnRoomAlarmChanged;
    }

    private void CachePanelPositions()
    {
        leftClosedPos = leftPanel.localPosition;
        rightClosedPos = rightPanel.localPosition;
        leftOpenPos = leftClosedPos + Vector3.left * openDistance;
        rightOpenPos = rightClosedPos + Vector3.right * openDistance;
    }

    private void OnRoomAlarmChanged(AlarmState state)
    {
        isAlarmActive = (state == AlarmState.Wanted || state == AlarmState.Lockdown);
        isRevolt = state == AlarmState.Revolt;
        EvaluateDoorState();
    }

    // These two methods are called from UnityEvent setup in Inspector
    public void OnEntityEnterZone()
    {
        entitiesInside++;
        EvaluateDoorState();
    }

    public void OnEntityExitZone()
    {
        entitiesInside = Mathf.Max(0, entitiesInside - 1); // Ensure it never goes negative
        EvaluateDoorState();
    }

    public void OnSecurityEntityEnterZone()
    {
        securityEntitiesInside++;
        EvaluateDoorState();
    }

    public void OnSecurityEntityExitZone()
    {
        securityEntitiesInside = Mathf.Max(0, securityEntitiesInside - 1); // Ensure it never goes negative
        EvaluateDoorState();
    }
    public void EvaluateDoorState()
    {
        if (isExternallyLocked)
        {
            CloseDoor(forceClose: true);
            UpdateStatusPanel();
            return;
        }

        if (IsVictoryExitLocked())
        {
            CloseDoor(forceClose: true);
            UpdateStatusPanel();
            return;
        }

        if (isRevolt)
        {
            OpenDoor();
            UpdateStatusPanel();
            return;
        }
        if (isWall)
        {
            CloseDoor(forceClose: true);
            UpdateStatusPanel();
            return;
        }

        if (securityEntitiesInside > 0)
        {
            OpenDoor();
            UpdateStatusPanel();
            return;
        }

        bool shouldLock = (isAlarmActive && alarmLocksDoor)
            || (!isAlarmActive && normalRequiresBadge);

        if (shouldLock)
        {
            CloseDoor();
        }
        else
        {
            if (entitiesInside > 0)
                OpenDoor();
            else
                CloseDoor();
        }

        UpdateStatusPanel();
    }

    private Coroutine slidingCoroutine;
    // Where the panels are heading (or rest). A request in the other direction turns them around at once:
    // a robot arriving while the door closes no longer waits for the next safety check to get it open.
    private bool targetOpen;

    private void OpenDoor()
    {
        if (targetOpen && (isOpen || isAnimating)) return;

        targetOpen = true;
        isOpen = true;
        if (solidCollider != null)
            solidCollider.enabled = false;

        if (slidingCoroutine != null)
            StopCoroutine(slidingCoroutine);
        slidingCoroutine = StartCoroutine(SlidePanels(leftOpenPos, rightOpenPos));
    }

    private void CloseDoor(bool forceClose = false)
    {
        // Already closed or closing: only a forced close at rest runs again (it re-enables the solid collider).
        if (!targetOpen && (!forceClose || isAnimating)) return;

        targetOpen = false;
        isOpen = false;
        if (solidCollider != null)
            solidCollider.enabled = true;

        if (slidingCoroutine != null)
            StopCoroutine(slidingCoroutine);
        slidingCoroutine = StartCoroutine(SlidePanels(leftClosedPos, rightClosedPos));
    }

    private IEnumerator SlidePanels(Vector3 leftTarget, Vector3 rightTarget)
    {
        isAnimating = true;

        bool opening = (leftTarget == leftOpenPos); // Detect if we're opening or closing

        while (Vector3.Distance(leftPanel.localPosition, leftTarget) > 0.01f ||
               Vector3.Distance(rightPanel.localPosition, rightTarget) > 0.01f)
        {
            leftPanel.localPosition = Vector3.MoveTowards(leftPanel.localPosition, leftTarget, openSpeed * Time.deltaTime);
            rightPanel.localPosition = Vector3.MoveTowards(rightPanel.localPosition, rightTarget, openSpeed * Time.deltaTime);
            yield return null;
        }

        leftPanel.localPosition = leftTarget;
        rightPanel.localPosition = rightTarget;

        isAnimating = false;

        // ? Only now set isOpen depending on final position
        isOpen = opening;
    }


    private void UpdateStatusPanel()
    {
        if (statusPanelRenderer == null) return;

        if (isWall || isExternallyLocked)
        {
            statusPanelRenderer.material = blockedMaterial;
        }
        else if (IsVictoryExitLocked()
            || (isAlarmActive && alarmLocksDoor)
            || (!isAlarmActive && normalRequiresBadge))
        {
            statusPanelRenderer.material = lockedMaterial;
        }
        else
        {
            statusPanelRenderer.material = normalMaterial;
        }
    }

    private bool IsVictoryExitLocked()
    {
        if (!isVictoryDoor)
            return false;

        if (victoryTrigger == null && roomManager != null)
        {
            foreach (LevelEndVictoryTrigger trigger in roomManager.GetComponentsInChildren<LevelEndVictoryTrigger>(true))
            {
                if (trigger.ControlsDoor(this))
                {
                    victoryTrigger = trigger;
                    break;
                }
            }
        }

        return victoryTrigger == null || !victoryTrigger.IsExitUnlocked();
    }
}
