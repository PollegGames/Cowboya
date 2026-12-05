using System;
using UnityEngine;

public class CubeConveyorController : MonoBehaviour
{
    [SerializeField] private Transform spawnPoint;
    [SerializeField] private Transform exitPoint;
    [SerializeField] private Transform midpointTrigger;
    [SerializeField] private float speed = 1f;
    [SerializeField] private CubeSpawner cubeSpawner;

    private CubePickup currentCube;
    private bool midpointActivated = false;
    private bool isPaused;

    public event Action OnCubeProcessed;

    /// <summary>True while a cube is on the belt (moving or parked).</summary>
    public bool HasCube => currentCube != null;

    /// <summary>True while the belt is stopped: its cube stays parked where it is.</summary>
    public bool IsPaused => isPaused;

    /// <summary>
    /// Stops or restarts the belt. A stopped belt keeps its cube parked on it instead of
    /// releasing it, so a stopped machine never drops loose cubes.
    /// </summary>
    public void SetPaused(bool paused)
    {
        isPaused = paused;
    }

    /// <summary>
    /// Spawns a cube and begins moving it along the conveyor.
    /// </summary>
    public void BeginConveyor()
    {
        if (currentCube != null)
            return;

        if (cubeSpawner == null || spawnPoint == null)
        {
            Debug.LogWarning("CubeConveyorController: Missing references.");
            return;
        }

        currentCube = cubeSpawner.SpawnCube(spawnPoint);
        if (currentCube == null)
            return;

        PutOnBelt(currentCube);
        isPaused = false;
        currentCube.OnGrabbed += HandleCubeGrabbed;

        var rb = currentCube.GetComponent<Rigidbody2D>();
        if (rb != null)
            rb.bodyType = RigidbodyType2D.Kinematic;

        midpointActivated = false;
    }

    private void Update()
    {
        if (currentCube == null || isPaused)
            return;

        var cubeTransform = currentCube.transform;

        // Move cube towards the exit.
        cubeTransform.position = Vector2.MoveTowards(
            cubeTransform.position,
            exitPoint.position,
            speed * Time.deltaTime);

        // Check for midpoint activation.
        if (!midpointActivated && midpointTrigger != null && cubeTransform.position.x >= midpointTrigger.position.x)
        {
            if (cubeSpawner != null)
            {
                Vector3 position = currentCube.transform.position;

                currentCube.OnGrabbed -= HandleCubeGrabbed;
                Destroy(currentCube.gameObject);

                currentCube = cubeSpawner.SpawnRandomUpgrade(spawnPoint, position);
                if (currentCube != null)
                {
                    currentCube.transform.position = position; // Same place and depth as the white cube.
                    PutOnBelt(currentCube);
                    currentCube.OnGrabbed += HandleCubeGrabbed;
                    var rbNew = currentCube.GetComponent<Rigidbody2D>();
                    if (rbNew != null)
                        rbNew.bodyType = RigidbodyType2D.Kinematic;
                }
            }
            midpointActivated = true;
        }

        // Check if cube reached the exit.
        if (Vector2.Distance(cubeTransform.position, exitPoint.position) < 0.01f)
        {
            Destroy(currentCube.gameObject);
            ClearCurrentCube();
        }
    }

    /// <summary>
    /// Detaches the current cube from the conveyor, enabling physics and
    /// stopping any guided movement.
    /// </summary>
    public void DetachCube()
    {
        if (currentCube == null)
            return;

        currentCube.OnRelease(Vector2.zero);
        var rb = currentCube.GetComponent<Rigidbody2D>();
        if (rb != null)
            rb.bodyType = RigidbodyType2D.Dynamic;

        currentCube.transform.SetParent(null);
        ClearCurrentCube();
    }

    /// <summary>
    /// The spawn point follows the player (MoveWithPlayerPosition) and jumps back to its base when the
    /// player leaves the room: a cube left under it jumped with it, out of the room. The cube is carried by
    /// the conveyor itself and only moves toward the exit.
    /// </summary>
    private void PutOnBelt(CubePickup cube)
    {
        cube.transform.SetParent(transform, true);
    }

    /// <summary>The cube on the belt (tests).</summary>
    public CubePickup CurrentCube => currentCube;

    private void HandleCubeGrabbed(CubePickup cube)
    {
        if (cube != currentCube)
            return;

        var rb = cube.GetComponent<Rigidbody2D>();
        if (rb != null)
            rb.bodyType = RigidbodyType2D.Dynamic;

        ClearCurrentCube();
    }

    private void ClearCurrentCube()
    {
        if (currentCube != null)
            currentCube.OnGrabbed -= HandleCubeGrabbed;

        currentCube = null;
        midpointActivated = false;
        OnCubeProcessed?.Invoke();
    }
}
