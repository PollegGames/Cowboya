using System;
using UnityEngine;

/// <summary>
/// Which grab resistance a held robot uses. Auto reads the robot's role.
/// </summary>
public enum EnemyGrabResistanceType
{
    Auto = 0,
    None = 1,
    SecurityGuard = 2,
    Follower = 3,
    Boss = 4,
    EvilBoss = 5
}

/// <summary>
/// How hard a robot is to move once the player grabs it.
/// The hand pulls with a weaker force (GrabStrength) while the robot pulls back toward
/// where it was grabbed (a capped, damped spring). The robot only gives ground at
/// AnchorFollowSpeed, so a high resistance with a slow anchor means "can barely be moved".
/// </summary>
[Serializable]
public struct EnemyGrabResistanceProfile
{
    [Range(0f, 1f), Tooltip("Multiplier on the hand's grab force. 1 = normal grab (cubes, workers), lower = the hand pulls weaker.")]
    public float GrabStrength;

    [Min(0f), Tooltip("Pull-back acceleration (m/s²) per metre the robot is dragged from its anchor.")]
    public float ResistanceStiffness;

    [Min(0f), Tooltip("Largest pull-back acceleration (m/s²). Above the hand's grab acceleration the robot cannot be dragged past the balance point.")]
    public float MaxResistanceAcceleration;

    [Min(0f), Tooltip("Speed (m/s) at which the robot's anchor gives way toward where it is dragged. 0 = it always pulls back to where it was grabbed.")]
    public float AnchorFollowSpeed;

    [Min(0f), Tooltip("Linear damping on the grabbed body while held: makes it feel heavier and sluggish.")]
    public float HeldLinearDamping;

    public EnemyGrabResistanceProfile(
        float grabStrength,
        float resistanceStiffness,
        float maxResistanceAcceleration,
        float anchorFollowSpeed,
        float heldLinearDamping)
    {
        GrabStrength = grabStrength;
        ResistanceStiffness = resistanceStiffness;
        MaxResistanceAcceleration = maxResistanceAcceleration;
        AnchorFollowSpeed = anchorFollowSpeed;
        HeldLinearDamping = heldLinearDamping;
    }

    /// <summary>
    /// True when this profile pulls the robot back toward its anchor.
    /// </summary>
    public bool HasPullBack => ResistanceStiffness > 0f && MaxResistanceAcceleration > 0f;
}

/// <summary>
/// Pure grab resistance maths, kept free of scene state so it can be unit tested.
/// </summary>
public static class EnemyGrabResistance
{
    /// <summary>Unchanged grab: cubes, workers and any robot without an enemy role.</summary>
    public static readonly EnemyGrabResistanceProfile None =
        new EnemyGrabResistanceProfile(1f, 0f, 0f, 0f, 0f);

    /// <summary>Easiest enemy: the hand out-pulls it, it follows with effort.</summary>
    public static readonly EnemyGrabResistanceProfile DefaultSecurityGuard =
        new EnemyGrabResistanceProfile(0.6f, 35f, 28f, 1.2f, 1f);

    /// <summary>Hard: the hand barely out-pulls it, it gives ground slowly.</summary>
    public static readonly EnemyGrabResistanceProfile DefaultFollower =
        new EnemyGrabResistanceProfile(0.45f, 45f, 27f, 0.5f, 2f);

    /// <summary>Hardest: the robot out-pulls the hand, it only sways a little.</summary>
    public static readonly EnemyGrabResistanceProfile DefaultBoss =
        new EnemyGrabResistanceProfile(0.35f, 70f, 45f, 0f, 3f);

    /// <summary>Evil Boss: at least as hard as the Boss, the hand pulls weaker and it pulls back harder.</summary>
    public static readonly EnemyGrabResistanceProfile DefaultEvilBoss =
        new EnemyGrabResistanceProfile(0.3f, 85f, 55f, 0f, 4f);

    /// <summary>
    /// Boss-class robots (Boss, Evil Boss) stay solid when grabbed, and keep their pose as long as
    /// <see cref="BossRagdollRule"/> says so (until every factory robot is saved).
    /// </summary>
    public static bool IsBossClass(EnemyGrabResistanceType type)
    {
        return type == EnemyGrabResistanceType.Boss || type == EnemyGrabResistanceType.EvilBoss;
    }

    /// <summary>
    /// Robots the player cannot walk through while holding them: the Follower, the Boss and the Evil Boss.
    /// </summary>
    public static bool IsSolidWhenHeld(EnemyGrabResistanceType type)
    {
        return type == EnemyGrabResistanceType.Follower || IsBossClass(type);
    }

    /// <summary>
    /// Whether a held robot keeps its puppet pose instead of going ragdoll. The Follower always does;
    /// bosses do until every factory robot is saved (see <see cref="BossRagdollRule"/>).
    /// </summary>
    public static bool KeepsPoseWhenHeld(EnemyGrabResistanceType type, bool allFactoryRobotsSaved)
    {
        if (type == EnemyGrabResistanceType.Follower)
        {
            return true;
        }

        return IsBossClass(type) && BossRagdollRule.KeepsPose(true, allFactoryRobotsSaved);
    }

    /// <summary>
    /// Maps a robot role to the resistance type it uses when grabbed.
    /// </summary>
    public static EnemyGrabResistanceType FromRole(RobotRole role)
    {
        switch (role)
        {
            case RobotRole.SecurityGuard:
            case RobotRole.SecurityReception:
                return EnemyGrabResistanceType.SecurityGuard;
            case RobotRole.Follower:
                return EnemyGrabResistanceType.Follower;
            case RobotRole.Boss:
                return EnemyGrabResistanceType.Boss;
            default:
                return EnemyGrabResistanceType.None;
        }
    }

    /// <summary>
    /// Built-in profile for a resistance type (Auto and None give the unchanged grab).
    /// </summary>
    public static EnemyGrabResistanceProfile GetDefaultProfile(EnemyGrabResistanceType type)
    {
        switch (type)
        {
            case EnemyGrabResistanceType.SecurityGuard:
                return DefaultSecurityGuard;
            case EnemyGrabResistanceType.Follower:
                return DefaultFollower;
            case EnemyGrabResistanceType.Boss:
                return DefaultBoss;
            case EnemyGrabResistanceType.EvilBoss:
                return DefaultEvilBoss;
            default:
                return None;
        }
    }

    /// <summary>
    /// Scales the hand's maximum grab force by the profile's grab strength.
    /// </summary>
    public static float ScaleGrabForce(float baseForce, EnemyGrabResistanceProfile profile)
    {
        return Mathf.Max(0f, baseForce) * Mathf.Clamp01(profile.GrabStrength);
    }

    /// <summary>
    /// Pull-back acceleration toward the anchor for a body at bodyPosition.
    /// Grows with distance (stiffness) up to MaxResistanceAcceleration.
    /// </summary>
    public static Vector2 ComputePullBackAcceleration(
        Vector2 bodyPosition,
        Vector2 anchor,
        EnemyGrabResistanceProfile profile)
    {
        if (!profile.HasPullBack)
        {
            return Vector2.zero;
        }

        Vector2 offset = anchor - bodyPosition;
        float distance = offset.magnitude;
        if (distance <= Mathf.Epsilon)
        {
            return Vector2.zero;
        }

        float magnitude = Mathf.Min(profile.ResistanceStiffness * distance, profile.MaxResistanceAcceleration);
        return offset / distance * magnitude;
    }

    /// <summary>
    /// Moves the anchor toward the body at AnchorFollowSpeed: the robot slowly gives ground.
    /// </summary>
    public static Vector2 StepAnchor(
        Vector2 anchor,
        Vector2 bodyPosition,
        EnemyGrabResistanceProfile profile,
        float deltaTime)
    {
        if (profile.AnchorFollowSpeed <= 0f || deltaTime <= 0f)
        {
            return anchor;
        }

        return Vector2.MoveTowards(anchor, bodyPosition, profile.AnchorFollowSpeed * deltaTime);
    }

    /// <summary>
    /// Net acceleration the hand keeps once the pull-back is fully stretched
    /// (grab acceleration minus the largest pull-back). Negative means the hand cannot drag it.
    /// </summary>
    public static float NetDragAcceleration(float baseGrabAcceleration, EnemyGrabResistanceProfile profile)
    {
        float grab = ScaleGrabForce(baseGrabAcceleration, profile);
        return grab - (profile.HasPullBack ? profile.MaxResistanceAcceleration : 0f);
    }

    /// <summary>
    /// Distance from the anchor at which the pull-back balances the hand's grab
    /// (ignoring gravity and the anchor giving way). Infinity when the hand out-pulls it.
    /// </summary>
    public static float BalanceDistance(float baseGrabAcceleration, EnemyGrabResistanceProfile profile)
    {
        if (!profile.HasPullBack)
        {
            return float.PositiveInfinity;
        }

        float grab = ScaleGrabForce(baseGrabAcceleration, profile);
        if (grab >= profile.MaxResistanceAcceleration)
        {
            return float.PositiveInfinity;
        }

        return grab / profile.ResistanceStiffness;
    }
}
