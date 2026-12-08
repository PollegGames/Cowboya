using UnityEngine;

public interface IGrabbable
{
    bool CanBeGrabbed(Inventory inventory);
    void OnGrab(Transform grabParent);
    void OnRelease(Vector2 throwForce);
    void OnAttract(Vector2 attractPoint);
}

public interface IGrabContextReceiver
{
    void SetGrabContext(Collider2D sourceCollider, Vector2 grabOrigin);
}

/// <summary>
/// Optional transfer hook used when a grab controller gives up ownership without
/// invoking the normal release behaviour.
/// </summary>
public interface IGrabControllerDetachReceiver
{
    void OnDetachedFromGrabController();
}

/// <summary>
/// Marks a machine control (power lever, power plug) that the hand picks before any loose object
/// (cube, junk...) as long as it is within the controller's switch priority radius, so a cube left
/// next to a machine is never grabbed by mistake when the player reaches for the switch.
/// </summary>
public interface IPriorityGrabTarget
{
}

/// <summary>
/// A control fixed on a machine (power lever) that locks the hand onto it while held: the hand stays on
/// the control's grip, only moves along the control's travel, and the holder cannot walk away from it.
/// The control stays on the machine (no held-depth change).
/// </summary>
public interface IHandLock
{
    /// <summary>World point the hand is locked on (the grip of the control).</summary>
    Vector2 HandLockPoint { get; }

    /// <summary>
    /// Moves the control from the aim point of the holding arm and returns the world point the hand
    /// must stay on.
    /// </summary>
    Vector2 DriveHandLock(Vector2 aimPoint);
}

/// <summary>
/// A held control moved by the arm's aim point (cursor / stick) rather than by the hand itself, so the
/// player does not have to bend down for the hand to reach low enough. The hand still follows the aim.
/// </summary>
public interface IAimDrivenGrab
{
    /// <summary>Moves the control from the aim point of the holding arm.</summary>
    void DriveFromAim(Vector2 aimPoint);
}

/// <summary>
/// An object the player's hand holds rigidly: parented at the hand point, kinematic, with no spring
/// pulling it, so it stays exactly in the hand instead of lagging behind it.
/// </summary>
public interface IHandHeld
{
    /// <summary>Grabs the object and secures it at <paramref name="hand"/>.</summary>
    void AttachToHand(Transform hand);
}
