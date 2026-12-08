using System;
using UnityEngine;

/// <summary>
/// Boxing glove kit of the player (Boxing cartridge of the modification machine): a glove drawn over each
/// forearm (BoxingHand.png), its cuff on the middle of the drawn forearm, which stays visible above it. While the gloves are on, each hand punch hitbox takes the
/// shape of its glove and hits much harder. Built by PlayerBoxingGlovesBuilder, off by default.
/// </summary>
[DisallowMultipleComponent]
public sealed class RobotBoxingGloves : MonoBehaviour {
    /// <summary>One glove: its drawing, the hand it covers and the punch hitbox it becomes.</summary>
    [Serializable]
    public struct Glove {
        /// <summary>Glove drawing, child of the hand bone.</summary>
        public GameObject Art;
        /// <summary>Drawn forearm the glove is put on (stays visible; the glove is drawn in front of it).</summary>
        public SpriteRenderer Hand;
        /// <summary>Punch hitbox of that hand (sibling of the glove under the hand bone).</summary>
        public AttackHitbox Hitbox;
        /// <summary>Hitbox box while gloved, in the glove's frame (hitbox placed on the glove, unit scale).</summary>
        public Vector2 BoxOffset;
        public Vector2 BoxSize;
    }

    [SerializeField] private Glove[] gloves = Array.Empty<Glove>();
    [SerializeField] private bool glovesOn;

    [Header("Punch with gloves")]
    [SerializeField, Min(0), Tooltip("Damage of a gloved punch (a bare punch does 5).")]
    private int gloveDamage = 20;
    [SerializeField, Tooltip("Impulse of a gloved punch (a bare punch pushes 150, 200).")]
    private Vector2 glovePushForce = new Vector2(400f, 350f);
    [SerializeField, Min(0f), Tooltip("Energy spent by a gloved punch (replaces the bare punch cost, 5). High on purpose: "
        + "the gloves make the player need energy upgrades.")]
    private float gloveAttackEnergyCost = 15f;

    private struct BareHitbox {
        public bool Saved;
        public int Damage;
        public Vector2 Push;
        public Vector3 LocalPosition;
        public Quaternion LocalRotation;
        public Vector3 LocalScale;
        public Vector2 BoxOffset;
        public Vector2 BoxSize;
    }

    private BareHitbox[] bare;

    public bool GlovesOn => glovesOn;
    public Glove[] Gloves => gloves;
    public int GloveDamage => gloveDamage;
    public Vector2 GlovePushForce => glovePushForce;

    /// <summary>Energy spent by a gloved punch (used by <see cref="EnergyBot"/> instead of the bare punch cost).</summary>
    public float GloveAttackEnergyCost => gloveAttackEnergyCost;

    private void Awake() {
        SaveBareHitboxes();
        Apply(glovesOn);
    }

    /// <summary>Puts the gloves on (gloved hitboxes) or takes them off (bare hands).</summary>
    public void SetGlovesOn(bool on) {
        SaveBareHitboxes();
        glovesOn = on;
        Apply(on);
    }

    private void SaveBareHitboxes() {
        if (bare != null && bare.Length == gloves.Length) {
            return;
        }

        bare = new BareHitbox[gloves.Length];
        for (int i = 0; i < gloves.Length; i++) {
            AttackHitbox hitbox = gloves[i].Hitbox;
            if (hitbox == null) {
                continue;
            }

            Transform t = hitbox.transform;
            BoxCollider2D box = hitbox.GetComponent<BoxCollider2D>();
            bare[i] = new BareHitbox {
                Saved = true,
                Damage = hitbox.damage,
                Push = hitbox.PushForce,
                LocalPosition = t.localPosition,
                LocalRotation = t.localRotation,
                LocalScale = t.localScale,
                BoxOffset = box != null ? box.offset : Vector2.zero,
                BoxSize = box != null ? box.size : Vector2.one,
            };
        }
    }

    private void Apply(bool on) {
        for (int i = 0; i < gloves.Length; i++) {
            Glove glove = gloves[i];
            if (glove.Art != null) {
                glove.Art.SetActive(on);
            }

            AttackHitbox hitbox = glove.Hitbox;
            if (hitbox == null || !bare[i].Saved) {
                continue;
            }

            Transform t = hitbox.transform;
            BoxCollider2D box = hitbox.GetComponent<BoxCollider2D>();
            if (on && glove.Art != null) {
                Transform art = glove.Art.transform;
                t.localPosition = art.localPosition;
                t.localRotation = art.localRotation;
                t.localScale = Vector3.one;
                if (box != null) {
                    box.offset = glove.BoxOffset;
                    box.size = glove.BoxSize;
                }

                hitbox.damage = gloveDamage;
                hitbox.PushForce = glovePushForce;
            } else {
                t.localPosition = bare[i].LocalPosition;
                t.localRotation = bare[i].LocalRotation;
                t.localScale = bare[i].LocalScale;
                if (box != null) {
                    box.offset = bare[i].BoxOffset;
                    box.size = bare[i].BoxSize;
                }

                hitbox.damage = bare[i].Damage;
                hitbox.PushForce = bare[i].Push;
            }
        }
    }
}
