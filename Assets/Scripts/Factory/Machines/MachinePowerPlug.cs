using UnityEngine;

/// <summary>
/// The grabbable plug of a <see cref="MachinePowerCable"/>: the hand's grab hits its trigger (player grab
/// layer) and every call goes to the cable. It carries no renderer, so the grab does not move it in depth:
/// the cable places it and draws it.
/// </summary>
public sealed class MachinePowerPlug : MonoBehaviour, IGrabbable, IGrabControllerDetachReceiver, IPriorityGrabTarget {
    [SerializeField] private MachinePowerCable cable;

    public MachinePowerCable Cable => cable;

    /// <summary>Links the plug to its cable (set by the cable when it builds the plug).</summary>
    public void Bind(MachinePowerCable owner) {
        cable = owner;
    }

    public bool CanBeGrabbed(Inventory inventory) {
        _ = inventory;
        return cable != null && cable.CanGrabPlug();
    }

    public void OnGrab(Transform grabParent) {
        if (cable != null)
            cable.GrabPlug(grabParent);
    }

    public void OnAttract(Vector2 attractPoint) {
        if (cable != null)
            cable.MovePlug(attractPoint);
    }

    public void OnRelease(Vector2 throwForce) {
        _ = throwForce;
        if (cable != null)
            cable.ReleasePlug();
    }

    public void OnDetachedFromGrabController() {
        if (cable != null)
            cable.OnPlugDetached();
    }
}
