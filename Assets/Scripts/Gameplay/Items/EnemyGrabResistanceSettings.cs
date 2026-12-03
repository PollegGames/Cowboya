using UnityEngine;

/// <summary>
/// Tunable grab resistance per enemy type, shared by every <see cref="EnemyGrabbable"/>.
/// The default asset lives in Resources at <see cref="ResourcePath"/>.
/// </summary>
[CreateAssetMenu(fileName = "EnemyGrabResistanceSettings", menuName = "Gameplay/Enemy Grab Resistance")]
public class EnemyGrabResistanceSettings : ScriptableObject
{
    public const string ResourcePath = "Gameplay/EnemyGrabResistanceSettings";

    [SerializeField, Tooltip("Easiest enemy to move.")]
    private EnemyGrabResistanceProfile securityGuard = EnemyGrabResistance.DefaultSecurityGuard;
    [SerializeField, Tooltip("Harder than the guard.")]
    private EnemyGrabResistanceProfile follower = EnemyGrabResistance.DefaultFollower;
    [SerializeField, Tooltip("Hardest: can only be moved slightly.")]
    private EnemyGrabResistanceProfile boss = EnemyGrabResistance.DefaultBoss;
    [SerializeField, Tooltip("Evil Boss (morality <= -10): at least as hard as the Boss.")]
    private EnemyGrabResistanceProfile evilBoss = EnemyGrabResistance.DefaultEvilBoss;

    private static EnemyGrabResistanceSettings cachedDefault;
    private static bool defaultLoaded;

    /// <summary>
    /// Profile for a resistance type. Auto and None return the unchanged grab.
    /// </summary>
    public EnemyGrabResistanceProfile GetProfile(EnemyGrabResistanceType type)
    {
        switch (type)
        {
            case EnemyGrabResistanceType.SecurityGuard:
                return securityGuard;
            case EnemyGrabResistanceType.Follower:
                return follower;
            case EnemyGrabResistanceType.Boss:
                return boss;
            case EnemyGrabResistanceType.EvilBoss:
                return evilBoss;
            default:
                return EnemyGrabResistance.None;
        }
    }

    /// <summary>
    /// Profile for a type from the given settings, else the Resources asset, else built-in defaults.
    /// </summary>
    public static EnemyGrabResistanceProfile Resolve(EnemyGrabResistanceSettings settings, EnemyGrabResistanceType type)
    {
        if (settings == null)
        {
            settings = LoadDefault();
        }

        return settings != null
            ? settings.GetProfile(type)
            : EnemyGrabResistance.GetDefaultProfile(type);
    }

    /// <summary>
    /// The shared settings asset from Resources, or null when it is missing.
    /// </summary>
    public static EnemyGrabResistanceSettings LoadDefault()
    {
        if (!defaultLoaded || cachedDefault == null)
        {
            cachedDefault = Resources.Load<EnemyGrabResistanceSettings>(ResourcePath);
            defaultLoaded = true;
        }

        return cachedDefault;
    }
}
