using UnityEngine;

public sealed class GarageCubeConveyorController : MonoBehaviour {
    [SerializeField] private Transform spawnPoint;
    [SerializeField] private Transform exitPoint;
    [Min(0f)]
    [SerializeField] private float speed = 2f;
    [SerializeField] private CubePickup cubePrefab;
    [SerializeField] private Vector3 cubeLocalEulerAngles = new Vector3(90f, 0f, 0f);
    [Min(0f)]
    [SerializeField] private float spawnDelay = 1f;
    [Tooltip("Warped mesh showing the drawn belt. The carried cube moves with the drawing under it. "
        + "Empty: the surface the spawn point is glued to (WarpSurfaceFollower), else the one on this object.")]
    [SerializeField] private MeshFilter beltSurface;

    private CubePickup currentCube;
    // The cube travels on the undeformed belt (rest position) and is shown where the warp moves that spot.
    private CubePickup trackedCube;
    private Vector3 cubeRestPosition;
    private WarpSurfaceSampler beltSampler;
    private bool samplerResolved;

    /// <summary>Position of the carried cube on the undeformed belt (before the room warp).</summary>
    public Vector3 CubeRestPosition => cubeRestPosition;

    private void OnEnable() {
        ScheduleNextCube();
    }

    private void OnDisable() {
        CancelInvoke(nameof(SpawnCube));

        if (currentCube != null) {
            currentCube.OnGrabbed -= HandleCubeGrabbed;
            Destroy(currentCube.gameObject);
            currentCube = null;
        }

        trackedCube = null;
    }

    private void Update() {
        StepMovement(Time.deltaTime);
    }

    private void LateUpdate() {
        // The warp has moved the belt drawing this frame (Update): put the cube back on it.
        ShowCubeOnBelt();
    }

    /// <summary>
    /// Advances the conveyor without stopping for a worker's temporary ownership claim.
    /// </summary>
    public void StepMovement(float deltaTime) {
        if (currentCube == null || exitPoint == null || deltaTime <= 0f)
            return;

        TrackCurrentCube();

        // A claim reserves ownership but does not stop the conveyor. The worker must
        // physically reach the cube before it leaves the collection area.
        Vector3 exitRest = RestPositionOf(exitPoint);
        Vector2 nextPosition = Vector2.MoveTowards(cubeRestPosition, exitRest, speed * deltaTime);
        cubeRestPosition.x = nextPosition.x;
        cubeRestPosition.y = nextPosition.y;
        ShowCubeOnBelt();

        if (Vector2.Distance(cubeRestPosition, exitRest) < 0.01f)
            FinishCurrentCube(true);
    }

    private void SpawnCube() {
        if (currentCube != null)
            return;

        if (cubePrefab == null || spawnPoint == null || exitPoint == null) {
            Debug.LogWarning("GarageCubeConveyorController: Missing references.", this);
            return;
        }

        Vector3 spawnPosition = RestPositionOf(spawnPoint);
        spawnPosition.z = -0.01f;
        currentCube = Instantiate(cubePrefab, spawnPosition, spawnPoint.rotation, transform);
        currentCube.transform.localRotation = Quaternion.Euler(cubeLocalEulerAngles);
        trackedCube = currentCube;
        cubeRestPosition = spawnPosition;
        ShowCubeOnBelt();

        currentCube.OnGrabbed += HandleCubeGrabbed;

        Rigidbody2D rigidbody = currentCube.GetComponent<Rigidbody2D>();
        if (rigidbody != null)
            rigidbody.bodyType = RigidbodyType2D.Kinematic;
    }

    private void TrackCurrentCube() {
        if (trackedCube == currentCube)
            return;

        // A cube handed over by other code: its current position is its place on the belt.
        trackedCube = currentCube;
        cubeRestPosition = currentCube.transform.position;
    }

    private void ShowCubeOnBelt() {
        if (currentCube == null || trackedCube != currentCube)
            return;

        WarpSurfaceSampler sampler = ResolveSampler();
        Vector3 shown = sampler != null ? sampler.Deform(cubeRestPosition) : cubeRestPosition;
        shown.z = cubeRestPosition.z;
        currentCube.transform.position = shown;
    }

    private WarpSurfaceSampler ResolveSampler() {
        if (samplerResolved)
            return beltSampler;

        samplerResolved = true;
        MeshFilter surface = beltSurface;
        if (surface == null && spawnPoint != null) {
            WarpSurfaceFollower follower = spawnPoint.GetComponent<WarpSurfaceFollower>();
            surface = follower != null ? follower.Surface : null;
        }

        if (surface == null)
            surface = GetComponent<MeshFilter>();
        if (surface == null || surface.GetComponent<WarpMeshXYSkew>() == null)
            return null;

        beltSampler = new WarpSurfaceSampler(surface);
        return beltSampler;
    }

    /// <summary>Where a belt point sits on the undeformed drawing (its glued rest place, else where it is).</summary>
    private static Vector3 RestPositionOf(Transform point) {
        WarpSurfaceFollower follower = point.GetComponent<WarpSurfaceFollower>();
        return follower != null && follower.Surface != null ? follower.RestPosition : point.position;
    }

    private void HandleCubeGrabbed(CubePickup cube) {
        if (cube != currentCube)
            return;

        Rigidbody2D rigidbody = cube.GetComponent<Rigidbody2D>();
        if (rigidbody != null)
            rigidbody.bodyType = RigidbodyType2D.Dynamic;

        FinishCurrentCube(false);
    }

    private void FinishCurrentCube(bool destroyCube) {
        CubePickup finishedCube = currentCube;
        currentCube = null;
        trackedCube = null;

        if (finishedCube != null) {
            finishedCube.OnGrabbed -= HandleCubeGrabbed;
            if (destroyCube)
                Destroy(finishedCube.gameObject);
        }

        ScheduleNextCube();
    }

    private void ScheduleNextCube() {
        if (!isActiveAndEnabled)
            return;

        CancelInvoke(nameof(SpawnCube));
        Invoke(nameof(SpawnCube), spawnDelay);
    }
}
