using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Upward lift force that ignores mass: every dynamic body inside the trigger gets its gravity
/// cancelled plus the same upward acceleration, so light and heavy robots rise the same way.
/// Put it on the lift shaft trigger in place of an AreaEffector2D.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class LiftUpdraft2D : MonoBehaviour {
    [Tooltip("Net upward acceleration (m/s²) once gravity is cancelled. Same for every robot.")]
    [SerializeField] private float upAcceleration = 25f;
    [Tooltip("Above this upward speed only gravity is cancelled. 0 = no limit.")]
    [SerializeField] private float maxUpSpeed = 0f;
    [Tooltip("Layers affected (Player and Enemy by default).")]
    [SerializeField] private LayerMask affectedLayers = 192;

    private readonly Dictionary<Rigidbody2D, int> bodies = new Dictionary<Rigidbody2D, int>();
    private readonly List<Rigidbody2D> buffer = new List<Rigidbody2D>();

    private void OnDisable() {
        bodies.Clear();
    }

    private void OnTriggerEnter2D(Collider2D other) {
        Rigidbody2D body = GetBody(other);
        if (body == null) return;
        bodies.TryGetValue(body, out int count);
        bodies[body] = count + 1;
    }

    private void OnTriggerExit2D(Collider2D other) {
        Rigidbody2D body = GetBody(other);
        if (body == null || !bodies.TryGetValue(body, out int count)) return;
        if (count <= 1) bodies.Remove(body);
        else bodies[body] = count - 1;
    }

    private void FixedUpdate() {
        if (bodies.Count == 0) return;

        buffer.Clear();
        buffer.AddRange(bodies.Keys);
        float gravity = -Physics2D.gravity.y;

        foreach (Rigidbody2D body in buffer) {
            if (body == null || !body.gameObject.activeInHierarchy) {
                bodies.Remove(body);
                continue;
            }
            if (body.bodyType != RigidbodyType2D.Dynamic || !body.simulated) continue;

            float acceleration = gravity * body.gravityScale;
            if (maxUpSpeed <= 0f || body.linearVelocity.y < maxUpSpeed) {
                acceleration += upAcceleration;
            }
            body.AddForce(Vector2.up * (acceleration * body.mass), ForceMode2D.Force);
        }
    }

    private Rigidbody2D GetBody(Collider2D other) {
        if (other == null || (affectedLayers.value & (1 << other.gameObject.layer)) == 0) return null;
        return other.attachedRigidbody;
    }
}
