using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Kinds of objects a <see cref="NoGrabZone"/> keeps out of the player's hands.</summary>
[Flags]
public enum NoGrabTargets {
    None = 0,
    /// <summary>White and colored cubes (<see cref="CubePickup"/>).</summary>
    Cubes = 1 << 0,
    /// <summary>Junk panels (<see cref="JunkPickup"/>).</summary>
    Junk = 1 << 1,
    /// <summary>Batteries (<see cref="BatteryPickup"/>).</summary>
    Batteries = 1 << 2,
    /// <summary>Robots (<see cref="EnemyGrabbable"/>).</summary>
    Robots = 1 << 3,
}

/// <summary>
/// Screen area in which the player cannot grab some kinds of objects (by default the cubes), so the objects
/// that matter there stay easy to take: on the Worker machine, the worker and the power lever, not the cubes
/// riding the belt behind it. Reusable: drop the NoGrabZone prefab under any machine and size the yellow box.
/// The box is in world X/Y (screen plane), centred on this object plus <see cref="Offset"/>; rotation and scale
/// are ignored, so it works under the rooms, which are rotated -90° around X. No collider: no physics side effect.
/// </summary>
[DisallowMultipleComponent]
public sealed class NoGrabZone : MonoBehaviour {
    private static readonly List<NoGrabZone> ActiveZones = new List<NoGrabZone>();

    [SerializeField, Tooltip("Width and height of the zone on screen (world units).")]
    private Vector2 size = new Vector2(4f, 3f);
    [SerializeField, Tooltip("Centre of the zone relative to this object, on screen (world X/Y).")]
    private Vector2 offset = Vector2.zero;
    [SerializeField, Tooltip("Objects that cannot be grabbed while they are inside the zone.")]
    private NoGrabTargets blockedTargets = NoGrabTargets.Cubes;

    /// <summary>Width and height of the zone on screen (world units).</summary>
    public Vector2 Size {
        get => size;
        set => size = new Vector2(Mathf.Abs(value.x), Mathf.Abs(value.y));
    }

    /// <summary>Centre of the zone relative to this object (world X/Y).</summary>
    public Vector2 Offset {
        get => offset;
        set => offset = value;
    }

    /// <summary>Objects that cannot be grabbed inside the zone.</summary>
    public NoGrabTargets BlockedTargets {
        get => blockedTargets;
        set => blockedTargets = value;
    }

    /// <summary>The zone on screen (world X/Y).</summary>
    public Rect WorldRect {
        get {
            Vector2 centre = (Vector2)transform.position + offset;
            Vector2 absSize = new Vector2(Mathf.Abs(size.x), Mathf.Abs(size.y));
            return new Rect(centre - absSize * 0.5f, absSize);
        }
    }

    private void OnEnable() {
        if (!ActiveZones.Contains(this)) {
            ActiveZones.Add(this);
        }
    }

    private void OnDisable() {
        ActiveZones.Remove(this);
    }

    /// <summary>True when <paramref name="worldPoint"/> (X/Y) is inside the zone.</summary>
    public bool Contains(Vector2 worldPoint) {
        return WorldRect.Contains(worldPoint);
    }

    /// <summary>True when this zone forbids grabbing <paramref name="grabbable"/> at <paramref name="worldPoint"/>.</summary>
    public bool Blocks(IGrabbable grabbable, Vector2 worldPoint) {
        NoGrabTargets kind = Classify(grabbable);
        return kind != NoGrabTargets.None && (blockedTargets & kind) != 0 && Contains(worldPoint);
    }

    /// <summary>
    /// True when an active zone forbids grabbing <paramref name="grabbable"/>, judged from where the object
    /// is (its transform position).
    /// </summary>
    public static bool IsGrabBlocked(IGrabbable grabbable) {
        if (!(grabbable is Component component) || component == null) {
            return false;
        }

        return IsGrabBlocked(grabbable, component.transform.position);
    }

    /// <summary>True when an active zone forbids grabbing <paramref name="grabbable"/> at <paramref name="worldPoint"/>.</summary>
    public static bool IsGrabBlocked(IGrabbable grabbable, Vector2 worldPoint) {
        if (grabbable == null) {
            return false;
        }

        for (int i = ActiveZones.Count - 1; i >= 0; i--) {
            NoGrabZone zone = ActiveZones[i];
            if (zone == null) {
                ActiveZones.RemoveAt(i);
                continue;
            }

            if (zone.Blocks(grabbable, worldPoint)) {
                return true;
            }
        }

        return false;
    }

    /// <summary>Kind of <paramref name="grabbable"/> for <see cref="BlockedTargets"/>.</summary>
    public static NoGrabTargets Classify(IGrabbable grabbable) {
        switch (grabbable) {
            case CubePickup _:
                return NoGrabTargets.Cubes;
            case JunkPickup _:
                return NoGrabTargets.Junk;
            case BatteryPickup _:
                return NoGrabTargets.Batteries;
            case EnemyGrabbable _:
                return NoGrabTargets.Robots;
            default:
                return NoGrabTargets.None;
        }
    }

    private void OnDrawGizmos() {
        DrawZone(new Color(1f, 0.85f, 0f, 0.08f), new Color(1f, 0.85f, 0f, 0.6f));
    }

    private void OnDrawGizmosSelected() {
        DrawZone(new Color(1f, 0.85f, 0f, 0.2f), new Color(1f, 0.85f, 0f, 1f));
    }

    private void DrawZone(Color fill, Color outline) {
        Rect rect = WorldRect;
        Vector3 centre = new Vector3(rect.center.x, rect.center.y, transform.position.z);
        Vector3 extent = new Vector3(rect.width, rect.height, 0f);
        Gizmos.color = fill;
        Gizmos.DrawCube(centre, extent);
        Gizmos.color = outline;
        Gizmos.DrawWireCube(centre, extent);
    }
}
