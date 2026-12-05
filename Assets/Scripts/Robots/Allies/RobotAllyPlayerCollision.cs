using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Lets an ally walk through the player: every solid collider of the ally ignores every solid collider of the
/// player's ragdoll. Triggers are left alone (attack and detection zones keep working), and the ally keeps its
/// collisions with the floor, walls and enemies.
/// </summary>
public class RobotAllyPlayerCollision {
    private readonly List<Collider2D> allyColliders = new List<Collider2D>();
    private readonly List<Collider2D> playerColliders = new List<Collider2D>();
    private readonly List<KeyValuePair<Collider2D, Collider2D>> ignoredPairs = new List<KeyValuePair<Collider2D, Collider2D>>();
    private GameObject ignoredPlayer;

    /// <summary>The player whose collisions are currently ignored, or null.</summary>
    public GameObject IgnoredPlayer => ignoredPlayer;

    /// <summary>Number of collider pairs currently ignored.</summary>
    public int IgnoredPairCount => ignoredPairs.Count;

    /// <summary>
    /// Ignores collisions between the solid colliders of <paramref name="ally"/> and those of
    /// <paramref name="player"/> (children included). Restores any previous player first.
    /// </summary>
    public void Ignore(GameObject ally, GameObject player) {
        Restore();
        if (ally == null || player == null || ally == player)
            return;

        CollectSolidColliders(ally, allyColliders);
        CollectSolidColliders(player, playerColliders);
        foreach (Collider2D allyCollider in allyColliders) {
            foreach (Collider2D playerCollider in playerColliders) {
                if (allyCollider == playerCollider)
                    continue;

                Physics2D.IgnoreCollision(allyCollider, playerCollider, true);
                ignoredPairs.Add(new KeyValuePair<Collider2D, Collider2D>(allyCollider, playerCollider));
            }
        }

        allyColliders.Clear();
        playerColliders.Clear();
        ignoredPlayer = player;
    }

    /// <summary>Gives back the collisions ignored by <see cref="Ignore"/>.</summary>
    public void Restore() {
        foreach (KeyValuePair<Collider2D, Collider2D> pair in ignoredPairs) {
            if (pair.Key != null && pair.Value != null)
                Physics2D.IgnoreCollision(pair.Key, pair.Value, false);
        }

        ignoredPairs.Clear();
        ignoredPlayer = null;
    }

    private static void CollectSolidColliders(GameObject root, List<Collider2D> result) {
        result.Clear();
        foreach (Collider2D collider in root.GetComponentsInChildren<Collider2D>(true)) {
            if (collider != null && !collider.isTrigger)
                result.Add(collider);
        }
    }
}
