using System;
using UnityEngine;

public class AttackHitbox : MonoBehaviour
{
    [SerializeField] public int damage = 10;
    [SerializeField] private Vector2 pushForce = new Vector2(5f, 2f);
    [SerializeField] private SpriteRenderer hitboxIndicator;
    [SerializeField] private Color activeColor = Color.red;
    [SerializeField] private Color inactiveColor = new Color(1f, 1f, 1f, 0f);
    [SerializeField, Tooltip("Shows the coloured debug rectangle while attacking. The player uses its forearm glow instead.")]
    private bool showIndicator = true;

    public int DamageCost = 5;
    private bool isActive = false;
    private RobotStateController attacker;

    public event Action<AttackHitbox> Hit;

    private void Awake()
    {
        attacker = GetComponentInParent<RobotStateController>();
        if (hitboxIndicator == null)
            hitboxIndicator = GetComponent<SpriteRenderer>();
        if (hitboxIndicator == null)
            hitboxIndicator = GetComponentInChildren<SpriteRenderer>(true);
        UpdateIndicator(false);
    }

    public void Activate()
    {
        isActive = true;
        UpdateIndicator(true);
    }

    public void Deactivate()
    {
        isActive = false;
        UpdateIndicator(false);
    }

    /// <summary>
    /// Indicates whether the hitbox is currently active.
    /// </summary>
    public bool IsActive => isActive;

    /// <summary>Impulse given to what the hitbox strikes (x away from the attacker, y upward).</summary>
    public Vector2 PushForce
    {
        get => pushForce;
        set => pushForce = value;
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (!isActive) return;

        RobotStateController target = other.GetComponentInParent<RobotStateController>();
        if (!CanDamage(attacker, target))
            return; // Ignore self, objects without RobotStateController and friendly robots


        // Apply damage
        Vector3 attackerPosition = attacker != null ? attacker.transform.position : transform.position;
        target.Health.TakeDamage(damage, attackerPosition);

        // Apply physical push
        Rigidbody2D rb = other.attachedRigidbody;
        if (rb != null)
        {
            // Use the direction from attacker to target (horizontal only if needed)
            Vector2 attackerPos = attacker.transform.position;
            Vector2 targetPos = rb.position;
            Vector2 direction = (targetPos - attackerPos).normalized;
            // Option: Only push horizontally (ignorer Y si tu veux)
            direction.y = 0f;

            Vector2 forceToApply = new Vector2(direction.x * pushForce.x, pushForce.y);
            rb.AddForce(forceToApply, ForceMode2D.Impulse);
        }

        isActive = false;
        UpdateIndicator(false);
        Hit?.Invoke(this);
    }

    /// <summary>
    /// Whether a hit from <paramref name="attacker"/> may damage <paramref name="target"/>: never itself, and never
    /// between the player and its allies (see <see cref="RobotAllegiance.AreFriendly"/>). An ally only hurts what it
    /// fights (hostile robots and the boss), never a Worker that happens to stand in the swing.
    /// </summary>
    public static bool CanDamage(RobotStateController attacker, RobotStateController target)
    {
        if (target == null || target == attacker)
            return false;
        if (RobotAllegiance.AreFriendly(attacker, target))
            return false;

        if (attacker != null && RobotAllegiance.IsAlly(attacker))
        {
            RobotAllyController ally = attacker.GetComponent<RobotAllyController>();
            RobotAllySettings settings = ally != null ? ally.Settings : null;
            return RobotAllegiance.IsHostileTarget(target, settings) || RobotAllyController.IsLivingBoss(target);
        }

        return true;
    }

    private void UpdateIndicator(bool active)
    {
        if (hitboxIndicator != null)
        {
            hitboxIndicator.enabled = showIndicator;
            hitboxIndicator.color = active ? activeColor : inactiveColor;
        }
    }
}
