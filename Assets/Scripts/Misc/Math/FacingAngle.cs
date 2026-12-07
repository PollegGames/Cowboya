using UnityEngine;

/// <summary>
/// Angles seen from a body facing left or right: 0 is forward, 90 straight up, above 90 behind the head,
/// negative below. Lets one swing or strike be written once and mirrored for both facings.
/// </summary>
public static class FacingAngle {
    /// <summary>Angle in degrees of <paramref name="direction"/> seen from a body facing <paramref name="facing"/> (sign of x).</summary>
    public static float FromDirection(Vector2 direction, float facing) {
        float sign = facing < 0f ? -1f : 1f;
        return Mathf.Atan2(direction.y, direction.x * sign) * Mathf.Rad2Deg;
    }

    /// <summary>Unit world direction of a facing-space angle (inverse of <see cref="FromDirection"/>).</summary>
    public static Vector2 ToDirection(float angle, float facing) {
        float sign = facing < 0f ? -1f : 1f;
        float radians = angle * Mathf.Deg2Rad;
        return new Vector2(Mathf.Cos(radians) * sign, Mathf.Sin(radians));
    }
}
