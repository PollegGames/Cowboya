using UnityEngine;

/// <summary>
/// Power cable of a machine, plugged into a wall socket (the user's drawings CableToSocket.png and
/// SocketForCable.png, both on the 2360 x 1640 room canvas).
/// - Plugged in: the cable shows exactly the drawing, from the bottom-right corner of the machine drawing
///   to the socket on the wall.
/// - The player grabs the plug (<see cref="MachinePowerPlug"/>) and pulls it out of the socket: the machine
///   switches OFF at once. The cable is a ribbon mesh textured with the drawn cable; it bends and stretches
///   between its anchor and the plug (up to a maximum reach).
/// - The machine only switches back ON once the plug is back on the socket AND released. A plug released
///   away from the socket stays unplugged and falls to the floor.
/// - Something else switching the machine ON (a guard reactivating it) puts the plug back in the socket;
///   while the player holds the plug out, the machine is kept OFF.
/// The drawing was made at the corner of SpawningMachineOff.png: each machine moves it to its own corner
/// (<see cref="MachineCornerPixel"/>, measured on the texture of <see cref="DrawingMaterial"/>), mapped
/// through the machine body mesh (<see cref="MachineArtCanvas"/>) and glued to it (room warp).
/// The parts are built when the game starts (the body mesh is a ProBuilder mesh, built at runtime).
/// </summary>
public sealed class MachinePowerCable : MonoBehaviour {
    /// <summary>Size of the room canvas the drawings are made on (pixels).</summary>
    public static readonly Vector2 CanvasPixels = new Vector2(2360f, 1640f);

    /// <summary>Corner of the machine drawing the cable was drawn on (SpawningMachineOff.png), pixels from the top-left.</summary>
    public static readonly Vector2 DrawingCornerPixel = new Vector2(888f, 936f);

    /// <summary>Centre of the drawn socket, where the plug sits (pixels from the top-left).</summary>
    public static readonly Vector2 SocketCenterPixel = new Vector2(933f, 877f);

    /// <summary>Drawn socket, with one pixel of margin (pixels from the top-left: x, y, width, height).</summary>
    public static readonly Rect SocketPixelRect = new Rect(925f, 869f, 16f, 16f);

    /// <summary>
    /// Middle line of the drawn cable, from its end on the machine to the tip of the plug (pixels from the
    /// top-left). Points from <see cref="NeckIndex"/> on are the rigid plug.
    /// </summary>
    public static readonly Vector2[] CenterLinePixels = {
        new Vector2(887.5f, 934.5f), new Vector2(890f, 932.5f), new Vector2(893.5f, 930f),
        new Vector2(898.5f, 926.5f), new Vector2(901.5f, 924.5f), new Vector2(905f, 922.5f),
        new Vector2(908f, 920.5f), new Vector2(910f, 918.5f), new Vector2(912f, 916.5f),
        new Vector2(915f, 914.5f), new Vector2(917.5f, 912.5f), new Vector2(919.5f, 910.5f),
        new Vector2(921.5f, 908.5f), new Vector2(923.5f, 906.5f), new Vector2(925.5f, 904.5f),
        new Vector2(926.5f, 902.5f), new Vector2(928f, 900.5f), new Vector2(929.5f, 898.5f),
        new Vector2(930.5f, 896.5f), new Vector2(931.5f, 894.5f), new Vector2(932f, 892.5f),
        new Vector2(932.5f, 890.5f), new Vector2(932.5f, 886.5f), new Vector2(932.5f, 882.5f),
        new Vector2(933f, 878.5f), new Vector2(933f, 872.5f),
    };

    /// <summary>First point of the plug (its neck); the plug does not stretch.</summary>
    public const int NeckIndex = 23;

    /// <summary>Half width of the textured band around the middle line (pixels).</summary>
    public const float BandHalfWidthPixels = 5f;

    private const string AnchorName = "CableAnchor";
    private const string SocketName = "Socket";
    private const string SocketArtName = "SocketArt";
    private const string RibbonName = "CableArt";
    private const string PlugName = "Plug";
    private const int GrabbableLayer = 13; // CubeUpgrade: the player's grab layer.

    [SerializeField] private BaseMachine machine;
    [Tooltip("Body mesh showing the machine drawing (mesh filter + renderer). Defaults to the machine's object.")]
    [SerializeField] private MeshRenderer drawingBody;
    [Tooltip("Material whose texture the corner was measured on (the machine's ON material).")]
    [SerializeField] private Material drawingMaterial;
    [Tooltip("Bottom-right corner of the machine drawing in that texture, pixels from the top-left of the 2360x1640 canvas.")]
    [SerializeField] private Vector2 machineCornerPixel = DrawingCornerPixel;
    [SerializeField] private Material cableMaterial;
    [SerializeField] private Material socketMaterial;
    [Tooltip("Distance of the socket in front of the room wall. Socket and cable lie between the wall and every "
        + "machine, so a machine is always drawn in front of them (Docs/Rendering_Depth_Convention.md).")]
    [SerializeField, Min(0f)] private float socketWallOffset = SceneDepth.SocketOffset;
    [Tooltip("Distance of the cable in front of the room wall (in front of the socket, behind the machines).")]
    [SerializeField, Min(0f)] private float cableWallOffset = SceneDepth.CableOffset;
    [Tooltip("Outside a room: distance of the cable behind the machine plane.")]
    [SerializeField, Min(0.001f)] private float behindMachineFallback = 0.01f;
    [Tooltip("Distance the plug must leave the socket by to be unplugged (world units).")]
    [SerializeField, Min(0f)] private float unplugDistance = 0.12f;
    [Tooltip("A plug released this close to the socket goes back in (world units).")]
    [SerializeField, Min(0.01f)] private float plugSnapDistance = 0.45f;
    [Tooltip("Radius of the area the hand grabs the plug in (world units).")]
    [SerializeField, Min(0.05f)] private float plugGrabRadius = 0.35f;
    [Tooltip("Maximum plug distance from the anchor, as a multiple of the drawn cable length.")]
    [SerializeField, Min(1f)] private float maxStretch = 2.5f;
    [Tooltip("The hand lets go of the plug when it gets this far from it (world units).")]
    [SerializeField, Min(0.1f)] private float breakDistance = 1.5f;
    [Tooltip("Once out of the socket, the held plug slides into the hand at this speed (world units per second). 0 = it keeps the distance it was grabbed at.")]
    [SerializeField, Min(0f)] private float plugPullInSpeed = 8f;
    [Tooltip("Floor height under the anchor (bottom of the machine drawing), where a dropped plug lands.")]
    [SerializeField] private float floorBelowAnchor = 0.05f;
    [SerializeField, Min(0f)] private float plugGravity = 25f;
    [Tooltip("Turning speed of the plug when it hangs or lies down (degrees per second).")]
    [SerializeField, Min(0f)] private float plugTurnSpeed = 540f;

    private bool built;
    private bool buildGaveUp;
    private bool isPluggedIn = true;
    private bool isHeld;
    private bool hasGrabReference;
    private Vector3 grabOffset;
    private Vector3 handTarget;
    private CowboyGrabController holder;
    private float plugAngle;
    private float fallSpeed;
    private Vector3 plugPosition;
    private BaseMachine boundMachine;

    private Transform anchorPoint;
    private Transform socketPoint;
    private Transform ribbonTransform;
    private Transform plugTransform;
    private MachinePowerPlug plug;
    private Mesh ribbonMesh;
    private Mesh socketMesh;

    private Vector3 restAnchor;
    private float socketZ;
    private Vector3 restSocket;
    private Vector3[] restPoints;
    private Vector3[] restEdgeLeft;
    private Vector3[] restEdgeRight;
    private float[] restAngles;
    private float[] arcFractions;
    private float cableRestLength;
    private float plugReach;
    private Vector3[] points;
    private Vector3[] vertices;

    /// <summary>True while the plug is in the socket.</summary>
    public bool IsPluggedIn => isPluggedIn;

    public bool IsHeld => isHeld;
    public bool IsBuilt => built;
    public BaseMachine Machine => machine;
    public MeshRenderer DrawingBody => drawingBody;
    public Material DrawingMaterial => drawingMaterial;
    public Vector2 MachineCornerPixel => machineCornerPixel;
    public Material CableMaterial => cableMaterial;
    public Material SocketMaterial => socketMaterial;
    public MachinePowerPlug Plug => plug;

    /// <summary>World position of the plug (centre of its head).</summary>
    public Vector3 PlugPosition => plugPosition;

    /// <summary>World position of the socket centre (where the plug sits when plugged in).</summary>
    public Vector3 SocketPosition => socketPoint != null ? socketPoint.position : restSocket;

    /// <summary>World position where the cable leaves the machine.</summary>
    public Vector3 AnchorPosition => anchorPoint != null ? anchorPoint.position : restAnchor;

    /// <summary>Furthest the plug can be from the anchor (world units).</summary>
    public float MaxReach => plugReach * maxStretch;

    /// <summary>Assigns the parts (tests and builders). Call <see cref="TryBuild"/> afterwards.</summary>
    public void Configure(BaseMachine targetMachine, MeshRenderer body, Material bodyMaterial, Vector2 cornerPixel,
        Material cable = null, Material socket = null) {
        machine = targetMachine;
        drawingBody = body;
        drawingMaterial = bodyMaterial;
        machineCornerPixel = cornerPixel;
        cableMaterial = cable;
        socketMaterial = socket;
        BindMachine();
    }

    /// <summary>Texture fraction (from the bottom-left corner) of a canvas pixel given from the top-left.</summary>
    public static Vector2 PixelToFraction(Vector2 pixel) {
        return new Vector2(pixel.x / CanvasPixels.x, 1f - pixel.y / CanvasPixels.y);
    }

    private void OnEnable() {
        BindMachine();
    }

    private void OnDisable() {
        UnbindMachine();
    }

    private void Start() {
        TryBuild();
    }

    private void OnDestroy() {
        DestroyMesh(ribbonMesh);
        DestroyMesh(socketMesh);
    }

    private void Update() {
        if (!built) {
            if (buildGaveUp || !TryBuild())
                return;
        }

        if (isPluggedIn) {
            plugPosition = SocketPosition;
        } else if (!isHeld) {
            Fall(Time.deltaTime);
        } else if (holder != null) {
            CheckHandTooFar();
        }

        EnforcePower();
        TurnPlug(Time.deltaTime);
    }

    private void LateUpdate() {
        if (!built)
            return;

        if (isPluggedIn)
            plugPosition = SocketPosition; // Followers moved with the warp.
        RefreshVisual();
    }

    // ---------- Building ----------

    /// <summary>
    /// Builds the anchor, the socket, the cable ribbon and the plug on the machine drawing. Returns false
    /// when the body mesh (or its UVs/material) is not ready or does not cover the cable and the socket.
    /// </summary>
    public bool TryBuild() {
        if (built)
            return true;

        if (drawingBody == null && machine != null)
            drawingBody = machine.GetComponent<MeshRenderer>();
        if (drawingBody == null)
            return false;

        MeshFilter filter = drawingBody.GetComponent<MeshFilter>();
        Material material = drawingMaterial != null ? drawingMaterial : drawingBody.sharedMaterial;
        if (filter == null || filter.sharedMesh == null || material == null)
            return false;

        var canvas = new MachineArtCanvas(filter, material);
        Vector2 delta = machineCornerPixel - DrawingCornerPixel;
        ResolveDepths(drawingBody.transform.position.z, out float cableZ, out socketZ);
        int count = CenterLinePixels.Length;
        restPoints = new Vector3[count];
        restEdgeLeft = new Vector3[count];
        restEdgeRight = new Vector3[count];
        var uvs = new Vector2[count * 2];

        for (int i = 0; i < count; i++) {
            Vector2 pixel = CenterLinePixels[i];
            Vector2 normal = PixelNormal(i) * BandHalfWidthPixels;
            if (!TryMap(canvas, pixel + delta, cableZ, out restPoints[i])
                || !TryMap(canvas, pixel + normal + delta, cableZ, out Vector3 left)
                || !TryMap(canvas, pixel - normal + delta, cableZ, out Vector3 right)) {
                buildGaveUp = true; // Wrong measurements: retrying would only repeat the warning.
                Debug.LogWarning($"[{nameof(MachinePowerCable)}] The cable is outside the body mesh of {drawingBody.name}.", this);
                return false;
            }

            restEdgeLeft[i] = left - restPoints[i];
            restEdgeRight[i] = right - restPoints[i];
            uvs[i * 2] = PixelToFraction(pixel + normal);
            uvs[i * 2 + 1] = PixelToFraction(pixel - normal);
        }

        if (!TryMap(canvas, SocketCenterPixel + delta, cableZ, out restSocket)) {
            buildGaveUp = true; // Wrong measurements: retrying would only repeat the warning.
            Debug.LogWarning($"[{nameof(MachinePowerCable)}] The socket is outside the body mesh of {drawingBody.name}.", this);
            return false;
        }

        restAnchor = restPoints[0];
        ComputeRestShape();

        anchorPoint = CreateChild(transform, AnchorName);
        anchorPoint.position = restAnchor;
        canvas.Glue(anchorPoint, PixelToFraction(CenterLinePixels[0] + delta));

        socketPoint = CreateChild(transform, SocketName);
        socketPoint.position = restSocket;
        GlueSocketToWall(canvas, PixelToFraction(SocketCenterPixel + delta));

        if (!BuildSocketArt(canvas, delta))
            return false;

        BuildRibbon(uvs);
        BuildPlug();

        plugPosition = restSocket;
        plugAngle = 0f;
        isPluggedIn = true;
        built = true;
        RefreshVisual();
        return true;
    }

    /// <summary>
    /// The socket is on the wall: it follows the warp of the room the machine stands in. The machine body is
    /// usually not warped itself, so gluing the socket to it left the socket in place while the wall moved.
    /// Falls back to the machine drawing when the machine is not in a warped room.
    /// </summary>
    private void GlueSocketToWall(MachineArtCanvas canvas, Vector2 socketFraction) {
        MeshFilter wall = WarpSurfaceBinding.FindOwnerSurface(transform);
        if (wall != null && wall != canvas.Surface) {
            WarpSurfaceFollower follower = socketPoint.gameObject.AddComponent<WarpSurfaceFollower>();
            if (WarpSurfaceBinding.TryBindToRest(follower, wall))
                return;
        }

        canvas.Glue(socketPoint, socketFraction); // Reuses the follower added above, if any.
    }

    /// <summary>Surface the socket follows (the room wall, or the machine drawing outside a warped room).</summary>
    public MeshFilter SocketSurface {
        get {
            WarpSurfaceFollower follower = socketPoint != null ? socketPoint.GetComponent<WarpSurfaceFollower>() : null;
            return follower != null ? follower.Surface : null;
        }
    }

    /// <summary>
    /// World Z of the cable and of the socket: just in front of the room wall, so every machine (this one, the
    /// battery vending machine next to the rest machine...) is drawn in front of them. Never in front of the
    /// machine body itself. Outside a room, slightly behind the machine body.
    /// </summary>
    private void ResolveDepths(float bodyZ, out float cableZ, out float socketZ) {
        float behindBody = bodyZ + behindMachineFallback * 0.5f;
        if (SceneDepth.TryGetRoomWallZ(transform, out float wallZ) && wallZ > bodyZ) {
            cableZ = Mathf.Max(SceneDepth.InFrontOf(wallZ, cableWallOffset), behindBody);
            socketZ = Mathf.Max(SceneDepth.InFrontOf(wallZ, socketWallOffset), cableZ + 0.0005f);
            return;
        }

        cableZ = bodyZ + behindMachineFallback * 0.5f;
        socketZ = bodyZ + behindMachineFallback;
    }

    /// <summary>World Z of the cable ribbon (and plug), once built.</summary>
    public float CableZ => restAnchor.z;

    /// <summary>World Z of the socket drawing, once built.</summary>
    public float SocketZ => socketZ;

    private static bool TryMap(MachineArtCanvas canvas, Vector2 pixel, float z, out Vector3 world) {
        bool found = canvas.TryGetPoint(PixelToFraction(pixel), out world);
        world.z = z;
        return found;
    }

    /// <summary>Unit normal of the drawn middle line at a point, in pixels (top-left origin).</summary>
    private static Vector2 PixelNormal(int index) {
        int last = CenterLinePixels.Length - 1;
        Vector2 tangent = CenterLinePixels[Mathf.Min(index + 1, last)] - CenterLinePixels[Mathf.Max(index - 1, 0)];
        tangent.Normalize();
        return new Vector2(-tangent.y, tangent.x);
    }

    private void ComputeRestShape() {
        int count = restPoints.Length;
        restAngles = new float[count];
        arcFractions = new float[count];
        points = new Vector3[count];
        vertices = new Vector3[count * 2];

        cableRestLength = 0f;
        for (int i = 1; i <= NeckIndex; i++)
            cableRestLength += Vector2.Distance(restPoints[i - 1], restPoints[i]);

        float run = 0f;
        for (int i = 0; i < count; i++) {
            if (i > 0 && i <= NeckIndex)
                run += Vector2.Distance(restPoints[i - 1], restPoints[i]);
            arcFractions[i] = i <= NeckIndex && cableRestLength > 0f ? run / cableRestLength : 1f;
        }

        for (int i = 0; i < count; i++)
            restAngles[i] = TangentAngle(restPoints, i);

        plugReach = cableRestLength + Vector2.Distance(restPoints[NeckIndex], restSocket);
    }

    private bool BuildSocketArt(MachineArtCanvas canvas, Vector2 delta) {
        Transform art = CreateChild(socketPoint, SocketArtName);
        art.localPosition = Vector3.zero;
        art.rotation = Quaternion.identity;

        Rect rect = SocketPixelRect;
        Vector2[] corners = {
            new Vector2(rect.xMin, rect.yMax), new Vector2(rect.xMax, rect.yMax),
            new Vector2(rect.xMin, rect.yMin), new Vector2(rect.xMax, rect.yMin),
        };
        var socketVertices = new Vector3[4];
        var socketUvs = new Vector2[4];
        for (int i = 0; i < corners.Length; i++) {
            if (!TryMap(canvas, corners[i] + delta, socketZ, out Vector3 world)) {
                buildGaveUp = true; // Wrong measurements: retrying would only repeat the warning.
                Debug.LogWarning($"[{nameof(MachinePowerCable)}] The socket is outside the body mesh of {drawingBody.name}.", this);
                return false;
            }

            socketVertices[i] = art.InverseTransformPoint(world);
            socketUvs[i] = PixelToFraction(corners[i]);
        }

        socketMesh = new Mesh { name = "PowerSocket" };
        socketMesh.vertices = socketVertices;
        socketMesh.uv = socketUvs;
        socketMesh.triangles = new[] { 0, 1, 2, 1, 3, 2 };
        socketMesh.RecalculateNormals();
        socketMesh.RecalculateBounds();
        AddRenderer(art.gameObject, socketMesh, socketMaterial);
        return true;
    }

    private void BuildRibbon(Vector2[] uvs) {
        ribbonTransform = CreateChild(transform, RibbonName);
        ribbonTransform.position = Vector3.zero;
        ribbonTransform.rotation = Quaternion.identity;

        int count = restPoints.Length;
        var triangles = new int[(count - 1) * 6];
        for (int i = 0; i < count - 1; i++) {
            int v = i * 2;
            int t = i * 6;
            triangles[t] = v;
            triangles[t + 1] = v + 2;
            triangles[t + 2] = v + 1;
            triangles[t + 3] = v + 1;
            triangles[t + 4] = v + 2;
            triangles[t + 5] = v + 3;
        }

        ribbonMesh = new Mesh { name = "PowerCable" };
        ribbonMesh.MarkDynamic();
        ribbonMesh.vertices = new Vector3[count * 2];
        ribbonMesh.uv = uvs;
        ribbonMesh.triangles = triangles;
        AddRenderer(ribbonTransform.gameObject, ribbonMesh, cableMaterial);
    }

    private void BuildPlug() {
        plugTransform = CreateChild(transform, PlugName);
        plugTransform.gameObject.layer = GrabbableLayer;
        plugTransform.SetPositionAndRotation(restSocket, Quaternion.identity);
        CircleCollider2D area = plugTransform.gameObject.AddComponent<CircleCollider2D>();
        area.isTrigger = true;
        Vector3 scale = plugTransform.lossyScale;
        area.radius = plugGrabRadius / Mathf.Max(0.0001f, Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y)));
        plug = plugTransform.gameObject.AddComponent<MachinePowerPlug>();
        plug.Bind(this);
    }

    private static Transform CreateChild(Transform parent, string childName) {
        Transform existing = parent.Find(childName);
        if (existing != null)
            DestroyObject(existing.gameObject); // Left by an earlier build (should not happen in play).

        var child = new GameObject(childName).transform;
        child.SetParent(parent, false);
        return child;
    }

    private static void AddRenderer(GameObject target, Mesh mesh, Material material) {
        target.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer renderer = target.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    private static void DestroyObject(Object target) {
        if (target == null)
            return;
        if (Application.isPlaying)
            Destroy(target);
        else
            DestroyImmediate(target);
    }

    private static void DestroyMesh(Mesh mesh) {
        DestroyObject(mesh);
    }

    // ---------- Plug (called by MachinePowerPlug) ----------

    /// <summary>True when the hand can take the plug.</summary>
    public bool CanGrabPlug() {
        return built && isActiveAndEnabled;
    }

    /// <summary>The hand takes the plug (or the other hand keeps it). Nothing changes until it is pulled out.</summary>
    public void GrabPlug(Transform grabParent) {
        isHeld = true;
        hasGrabReference = false; // Taken on the next hand position: no jump.
        fallSpeed = 0f;
        CowboyGrabController controller = grabParent != null ? grabParent.GetComponentInParent<CowboyGrabController>() : null;
        if (controller != null)
            holder = controller;
    }

    /// <summary>
    /// The hand moves: the plug follows it (within the cable reach). Leaving the socket by more than the
    /// unplug distance unplugs it: the machine goes OFF at once. While plugged in, the plug keeps the
    /// offset it was grabbed at (the hand pulls it from where it is); once out, it slides into the hand.
    /// </summary>
    public void MovePlug(Vector2 handPoint) {
        MovePlug(handPoint, Time.deltaTime);
    }

    /// <summary>
    /// <see cref="MovePlug(Vector2)"/> with an explicit time step for the slide into the hand.
    /// </summary>
    public void MovePlug(Vector2 handPoint, float deltaTime) {
        if (!isHeld || !built)
            return;

        Vector3 hand = new Vector3(handPoint.x, handPoint.y, AnchorPosition.z);
        if (!hasGrabReference) {
            hasGrabReference = true;
            grabOffset = plugPosition - hand;
            grabOffset.z = 0f;
            return;
        }

        if (!isPluggedIn)
            grabOffset = Vector3.MoveTowards(grabOffset, Vector3.zero, plugPullInSpeed * Mathf.Max(0f, deltaTime));

        handTarget = hand + grabOffset;
        Vector3 target = ClampToReach(handTarget);
        if (isPluggedIn) {
            if (Vector2.Distance(target, SocketPosition) <= unplugDistance)
                return;

            Unplug();
        }

        plugPosition = target;
    }

    /// <summary>
    /// The hand lets go. On the socket (within the snap distance) the plug goes back in and the machine
    /// switches ON; anywhere else it stays unplugged and falls.
    /// </summary>
    public void ReleasePlug() {
        if (!isHeld)
            return;

        isHeld = false;
        hasGrabReference = false;
        holder = null;
        fallSpeed = 0f;

        if (!isPluggedIn && Vector2.Distance(plugPosition, SocketPosition) <= plugSnapDistance)
            SeatPlug();

        if (isPluggedIn && machine != null && !machine.IsOn)
            machine.SetState(true);
    }

    private void Unplug() {
        isPluggedIn = false;
        if (machine != null && machine.IsOn)
            machine.SetState(false);
    }

    private void SeatPlug() {
        isPluggedIn = true;
        plugPosition = SocketPosition;
        fallSpeed = 0f;
    }

    private Vector3 ClampToReach(Vector3 target) {
        Vector3 anchor = AnchorPosition;
        target.z = anchor.z;
        Vector3 offset = target - anchor;
        float reach = MaxReach;
        if (reach > 0f && offset.magnitude > reach)
            target = anchor + offset.normalized * reach;
        return target;
    }

    /// <summary>The cable is taut and the hand keeps going: the hand lets go of the plug.</summary>
    private void CheckHandTooFar() {
        if (!hasGrabReference || Vector2.Distance(handTarget, plugPosition) <= breakDistance)
            return;

        CowboyGrabController controller = holder;
        if (controller.TryDetachHeldObject(plug))
            ReleasePlug();
        else
            holder = null;
    }

    /// <summary>The player's hand gave up the plug without a normal release (detached).</summary>
    public void OnPlugDetached() {
        ReleasePlug();
    }

    // ---------- Machine ----------

    /// <summary>Unplugged means OFF: a held plug keeps the machine off, a free one is put back in by whoever switched it on.</summary>
    private void EnforcePower() {
        if (machine == null || isPluggedIn || !machine.IsOn)
            return;

        if (isHeld)
            machine.SetState(false);
        else
            SeatPlug();
    }

    private void HandleMachinePowerChanged(MachinePowerChangedEvent evt) {
        // Switched ON by something else (guard reactivation): the plug goes back in, unless the player holds it.
        if (evt.IsOn && built && !isPluggedIn && !isHeld)
            SeatPlug();
    }

    private void BindMachine() {
        if (boundMachine == machine)
            return;

        UnbindMachine();
        if (machine == null)
            return;

        machine.OnMachinePowerChanged += HandleMachinePowerChanged;
        boundMachine = machine;
    }

    private void UnbindMachine() {
        if (boundMachine != null)
            boundMachine.OnMachinePowerChanged -= HandleMachinePowerChanged;
        boundMachine = null;
    }

    // ---------- Motion and visual ----------

    private float FloorY => AnchorPosition.y - floorBelowAnchor;

    private void Fall(float deltaTime) {
        float floor = FloorY;
        if (plugPosition.y <= floor) {
            plugPosition.y = floor;
            fallSpeed = 0f;
            return;
        }

        fallSpeed += plugGravity * deltaTime;
        plugPosition.y = Mathf.Max(floor, plugPosition.y - fallSpeed * deltaTime);
        plugPosition = ClampToReach(plugPosition);
    }

    private void TurnPlug(float deltaTime) {
        float target = 0f;
        if (!isPluggedIn) {
            Vector2 restNeck = restPoints[NeckIndex] - restSocket;
            Vector2 towardAnchor = ((Vector2)(AnchorPosition - plugPosition)).normalized;
            bool lying = !isHeld && plugPosition.y <= FloorY + 0.001f;
            Vector2 neck = lying ? new Vector2(towardAnchor.x, 0f) : towardAnchor * 0.6f + Vector2.down;
            if (neck.sqrMagnitude < 0.0001f)
                neck = Vector2.down;
            target = Vector2.SignedAngle(restNeck, neck);
        }

        plugAngle = deltaTime > 0f ? Mathf.MoveTowardsAngle(plugAngle, target, plugTurnSpeed * deltaTime) : target;
    }

    /// <summary>Updates the plug collider and the cable ribbon from the plug position.</summary>
    public void RefreshVisual() {
        if (!built)
            return;

        if (plugTransform != null)
            plugTransform.SetPositionAndRotation(plugPosition, Quaternion.identity);

        ComputeCablePoints();
        for (int i = 0; i < points.Length; i++) {
            float turn = TangentAngle(points, i) - restAngles[i];
            Quaternion rotation = Quaternion.Euler(0f, 0f, turn);
            vertices[i * 2] = ribbonTransform.InverseTransformPoint(points[i] + rotation * restEdgeLeft[i]);
            vertices[i * 2 + 1] = ribbonTransform.InverseTransformPoint(points[i] + rotation * restEdgeRight[i]);
        }

        ribbonMesh.vertices = vertices;
        ribbonMesh.RecalculateBounds();
    }

    /// <summary>
    /// Middle line of the cable now: the drawing (moved with the warp) when plugged in; otherwise the drawn
    /// shape turned and stretched toward the plug, blending into a hanging curve as the plug goes away.
    /// </summary>
    private void ComputeCablePoints() {
        Vector3 anchor = AnchorPosition;
        Vector3 socket = SocketPosition;
        Vector3 anchorWarp = anchor - restAnchor;
        Vector3 socketWarp = socket - restSocket;
        int count = restPoints.Length;

        // Rigid plug, turned around its head.
        Quaternion plugTurn = Quaternion.Euler(0f, 0f, plugAngle);
        for (int i = NeckIndex; i < count; i++)
            points[i] = plugPosition + plugTurn * (restPoints[i] - restSocket);

        Vector3 neck = points[NeckIndex];
        Vector2 restChord = (restPoints[NeckIndex] + socketWarp) - anchor;
        Vector2 chord = neck - anchor;
        float scale = restChord.sqrMagnitude > 0f ? chord.magnitude / restChord.magnitude : 1f;
        Quaternion turn = Quaternion.Euler(0f, 0f, Vector2.SignedAngle(restChord, chord));
        float away = Vector2.Distance(plugPosition, socket);
        float blend = Mathf.SmoothStep(0f, 1f, away / Mathf.Max(0.01f, restChord.magnitude * 0.5f));
        float sag = 0.5f * Mathf.Sqrt(Mathf.Max(0f, cableRestLength * cableRestLength - chord.sqrMagnitude));
        float floor = FloorY;

        for (int i = 0; i < NeckIndex; i++) {
            float u = arcFractions[i];
            Vector3 rest = restPoints[i] + Vector3.Lerp(anchorWarp, socketWarp, u);
            Vector3 drawn = anchor + turn * ((rest - anchor) * scale);
            Vector3 hanging = Vector3.Lerp(anchor, neck, u) + Vector3.down * (sag * Mathf.Sin(Mathf.PI * u));
            Vector3 point = Vector3.Lerp(drawn, hanging, blend);
            if (blend > 0f && i > 0)
                point.y = Mathf.Max(point.y, floor);
            point.z = anchor.z;
            points[i] = point;
        }
    }

    private static float TangentAngle(Vector3[] line, int index) {
        int last = line.Length - 1;
        Vector2 tangent = line[Mathf.Min(index + 1, last)] - line[Mathf.Max(index - 1, 0)];
        return Mathf.Atan2(tangent.y, tangent.x) * Mathf.Rad2Deg;
    }
}
