using System;
using UnityEngine;

public class CubeConveyorController : MonoBehaviour
{
    [SerializeField] private Transform spawnPoint;
    [SerializeField] private Transform exitPoint;
    [SerializeField] private Transform midpointTrigger;
    [SerializeField] private float speed = 1f;
    [SerializeField] private CubeSpawner cubeSpawner;
    [Tooltip("Warped mesh showing the drawn belt (WarpMeshXYSkew). The carried cube travels on the undeformed belt "
        + "and is shown where the drawing under it has moved. Empty: no warp, the cube moves in a straight line.")]
    [SerializeField] private MeshFilter beltSurface;
    [Tooltip("Carries the cubes between the belt and the machines in front of it (SceneDepth.ConveyorCubeOffset), "
        + "so the belt and its cubes pass behind the Worker machine. Off: cubes ride at actor depth, in front.")]
    [SerializeField] private bool carryCubesBehindMachines = true;

    private CubePickup currentCube;
    private bool midpointActivated = false;
    private bool isPaused;

    // Belt points where they were authored, in this conveyor's local space. The points themselves may be moved
    // afterwards (MoveWithPlayerPosition): the cube path uses the authored (undeformed) belt only.
    private bool restPathCaptured;
    private Vector3 spawnRestLocal;
    private Vector3 exitRestLocal;
    private Vector3 midpointRestLocal;
    private bool hasMidpoint;

    // Position of the carried cube on the undeformed belt (world).
    private Vector3 cubeRestPosition;
    private WarpSurfaceSampler beltSampler;

    public event Action OnCubeProcessed;

    /// <summary>True while a cube is on the belt (moving or parked).</summary>
    public bool HasCube => currentCube != null;

    /// <summary>True while the belt is stopped: its cube stays parked where it is.</summary>
    public bool IsPaused => isPaused;

    /// <summary>Position of the carried cube on the undeformed belt (before the room warp).</summary>
    public Vector3 CubeRestPosition => cubeRestPosition;

    /// <summary>Where the cubes appear on the undeformed belt (world).</summary>
    public Vector3 SpawnRestPosition
    {
        get
        {
            CaptureRestPath();
            return transform.TransformPoint(spawnRestLocal);
        }
    }

    /// <summary>Where the cubes leave the undeformed belt (world).</summary>
    public Vector3 ExitRestPosition
    {
        get
        {
            CaptureRestPath();
            return transform.TransformPoint(exitRestLocal);
        }
    }

    private void Awake()
    {
        CaptureRestPath();
    }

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

        CaptureRestPath();
        currentCube = cubeSpawner.SpawnCube(spawnPoint);
        if (currentCube == null)
            return;

        // On the authored spawn place, behind the machines (or at the actor depth the spawner chose).
        Vector3 restPosition = SpawnRestPosition;
        restPosition.z = ResolveBeltCubeZ(currentCube.transform.position.z);
        PutOnBelt(currentCube, restPosition);
        isPaused = false;
        currentCube.OnGrabbed += HandleCubeGrabbed;

        var rb = currentCube.GetComponent<Rigidbody2D>();
        if (rb != null)
            rb.bodyType = RigidbodyType2D.Kinematic;

        midpointActivated = false;
    }

    private void Update()
    {
        StepMovement(Time.deltaTime);
    }

    private void LateUpdate()
    {
        // The warp has moved the belt drawing this frame (Update): put the cube back on it, moving or parked.
        ShowCubeOnBelt();
    }

    /// <summary>
    /// Advances the cube on the undeformed belt, swaps it for an upgrade cube at the midpoint and removes it at
    /// the exit. Does nothing while the belt is paused.
    /// </summary>
    public void StepMovement(float deltaTime)
    {
        if (currentCube == null || isPaused || exitPoint == null || deltaTime <= 0f)
            return;

        CaptureRestPath();
        Vector3 exitRest = transform.TransformPoint(exitRestLocal);

        // Move cube towards the exit (the depth stays where the cube was put on the belt).
        Vector2 next = Vector2.MoveTowards(cubeRestPosition, exitRest, speed * deltaTime);
        cubeRestPosition.x = next.x;
        cubeRestPosition.y = next.y;
        ShowCubeOnBelt();

        // Check for midpoint activation.
        if (!midpointActivated && hasMidpoint
            && cubeRestPosition.x >= transform.TransformPoint(midpointRestLocal).x)
        {
            if (cubeSpawner != null)
            {
                Vector3 restPosition = cubeRestPosition;
                Vector3 shownPosition = currentCube.transform.position;

                currentCube.OnGrabbed -= HandleCubeGrabbed;
                DestroyCube(currentCube);

                currentCube = cubeSpawner.SpawnRandomUpgrade(spawnPoint, shownPosition);
                if (currentCube != null)
                {
                    // Same place and depth as the white cube.
                    PutOnBelt(currentCube, restPosition);
                    currentCube.OnGrabbed += HandleCubeGrabbed;
                    var rbNew = currentCube.GetComponent<Rigidbody2D>();
                    if (rbNew != null)
                        rbNew.bodyType = RigidbodyType2D.Kinematic;
                }
            }
            midpointActivated = true;
        }

        // Check if cube reached the exit.
        if (currentCube != null && Vector2.Distance(cubeRestPosition, exitRest) < 0.01f)
        {
            DestroyCube(currentCube);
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
        BringToActorDepth(currentCube);
        ClearCurrentCube();
    }

    /// <summary>
    /// The spawn point follows the player (MoveWithPlayerPosition) and jumps back to its base when the
    /// player leaves the room: a cube left under it jumped with it, out of the room. The cube is carried by
    /// the conveyor itself, travels on the undeformed belt and is shown on the warped drawing.
    /// </summary>
    private void PutOnBelt(CubePickup cube, Vector3 restPosition)
    {
        cube.transform.SetParent(transform, true);
        cubeRestPosition = restPosition;
        ShowCubeOnBelt();
    }

    private void ShowCubeOnBelt()
    {
        if (currentCube == null)
            return;

        if (beltSampler == null && beltSurface != null)
            beltSampler = new WarpSurfaceSampler(beltSurface);

        Vector3 shown = beltSampler != null ? beltSampler.Deform(cubeRestPosition) : cubeRestPosition;
        shown.z = cubeRestPosition.z;
        currentCube.transform.position = shown;
    }

    /// <summary>
    /// Depth of a cube riding the belt: <see cref="SceneDepth.ConveyorCubeOffset"/> in front of the room wall,
    /// behind the machines. Outside a room (or with the option off) the spawner's depth is kept.
    /// </summary>
    private float ResolveBeltCubeZ(float spawnedZ)
    {
        if (!carryCubesBehindMachines || !SceneDepth.TryGetRoomWallZ(transform, out float wallZ))
            return spawnedZ;

        return SceneDepth.InFrontOf(wallZ, SceneDepth.ConveyorCubeOffset);
    }

    /// <summary>A cube leaving the belt loose goes back in front of the machines (actor depth).</summary>
    private void BringToActorDepth(CubePickup cube)
    {
        if (!carryCubesBehindMachines || !SceneDepth.TryGetRoomWallZ(transform, out float wallZ))
            return;

        Vector3 position = cube.transform.position;
        cube.transform.position = new Vector3(position.x, position.y,
            SceneDepth.InFrontOf(wallZ, SceneDepth.ActorOffsetFromWall));
    }

    private static void DestroyCube(CubePickup cube)
    {
        if (Application.isPlaying)
            Destroy(cube.gameObject);
        else
            DestroyImmediate(cube.gameObject);
    }

    /// <summary>Remembers where the belt points were authored, before anything moves them.</summary>
    private void CaptureRestPath()
    {
        if (restPathCaptured || spawnPoint == null || exitPoint == null)
            return;

        restPathCaptured = true;
        spawnRestLocal = transform.InverseTransformPoint(spawnPoint.position);
        exitRestLocal = transform.InverseTransformPoint(exitPoint.position);
        hasMidpoint = midpointTrigger != null;
        if (hasMidpoint)
            midpointRestLocal = transform.InverseTransformPoint(midpointTrigger.position);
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
