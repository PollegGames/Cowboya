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
